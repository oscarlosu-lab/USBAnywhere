using System.Diagnostics;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.ViewModels;

namespace USBAnywhere;

/// <summary>
/// App entry — Auto-elevation + Single instance (Mutex) + DI container
/// Uses programmatic elevation to avoid .NET 9 WPF crash with requireAdministrator manifest.
/// </summary>
public partial class App : System.Windows.Application
{
    private static Mutex? _mutex;
    private static bool _ownsMutex;
    private const string MutexName = "USBAnywhere_SingleInstance_Mutex";
    public const string DisconnectAllEventName = @"Local\USBAnywhere_DisconnectAll_Event";
    public const string GracefulExitEventName = @"Local\USBAnywhere_GracefulExit_Event";
    public const string IpcPipeName = "USBAnywhere_IpcPipe";
    public IServiceProvider ServiceProvider { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        // ── STEP 0: Global Unhandled Exception Handlers ──────────────────
        DispatcherUnhandledException += (s, args) =>
        {
            var logger = ServiceProvider?.GetService<ILoggerService>();
            logger?.Error("Unhandled Dispatcher Exception", args.Exception);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            var logger = ServiceProvider?.GetService<ILoggerService>();
            if (args.ExceptionObject is Exception ex)
            {
                logger?.Error("Unhandled AppDomain Exception", ex);
            }
        };

        TaskScheduler.UnobservedTaskException += (s, args) =>
        {
            var logger = ServiceProvider?.GetService<ILoggerService>();
            logger?.Error("Unobserved Task Exception", args.Exception);
            args.SetObserved();
        };

        try
        {
            // ── STEP 1: Headless CLI commands before UAC so non-admin queries (--status/--doctor/--pair) never block ──
            if (IsHeadlessCliInvocation(e.Args))
            {
                int? exitCode = Task.Run(() => TryHandleHeadlessCliAsync(e.Args)).GetAwaiter().GetResult();
                if (exitCode.HasValue)
                {
                    Shutdown(exitCode.Value);
                    return;
                }
            }

            // ── STEP 1.5: Auto-elevate if not admin ──────────────────────────
            if (!IsRunningAsAdmin())
            {
                try
                {
                    var exePath = Process.GetCurrentProcess().MainModule?.FileName
                                  ?? System.Environment.ProcessPath
                                  ?? throw new InvalidOperationException("Cannot determine executable path.");

                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = string.Join(" ", e.Args.Select(a => $"\"{a}\"")),
                        Verb = "runas",
                        UseShellExecute = true
                    };
                    Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // User declined UAC — exit silently
                }
                catch (Exception ex)
                {
                    string adminMsg = new LocalizationService().GetText("ui_admin_elevate_failed", LocalizationService.DetectSystemLanguage(), ex.Message);
                    System.Windows.MessageBox.Show(adminMsg, "USBAnywhere", MessageBoxButton.OK, MessageBoxImage.Warning);
                }

                Shutdown();
                return;
            }

            // ── STEP 2: Single instance guard (forward --connect/--attach if already running) ──
            _mutex = new Mutex(true, MutexName, out bool createdNew);
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                if (TryParseConnectArgs(e.Args, out string ipcIp, out string ipcBusId) &&
                    Task.Run(() => TrySendIpcConnectAsync(ipcIp, ipcBusId)).GetAwaiter().GetResult())
                {
                    Shutdown(0);
                    return;
                }

                string runningMsg = new LocalizationService().GetText("ui_already_running", LocalizationService.DetectSystemLanguage());
                System.Windows.MessageBox.Show(runningMsg, "USBAnywhere", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }

            // ── STEP 3: Build DI container ─────────────────────────────────
            var services = new ServiceCollection();
            ConfigureServices(services);
            ServiceProvider = services.BuildServiceProvider();

            // Initialize core services — order matters
            ServiceProvider.GetRequiredService<IEnvironmentService>().Initialize();
            ServiceProvider.GetRequiredService<ILoggerService>().Initialize();

            // Create and show MainWindow via DI
            var configService = ServiceProvider.GetRequiredService<IConfigService>();
            var appConfig = configService.Load();

            bool startMinimized = appConfig.StartMinimized
                || e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase) || a.Equals("-m", StringComparison.OrdinalIgnoreCase));

            var mainWindow = ServiceProvider.GetRequiredService<MainWindow>();
            if (startMinimized)
            {
                mainWindow.WindowState = WindowState.Minimized;
                mainWindow.Hide();
                _ = mainWindow.EnsureStartedAsync();
            }
            else
            {
                mainWindow.Show();
            }

            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Critical Startup Error: {ex.Message}\n\n{ex.InnerException?.Message}\n\n{ex.StackTrace}",
                "Fatal Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }

    internal static bool TryParseConnectArgs(string[]? args, out string ip, out string busId)
    {
        ip = string.Empty;
        busId = string.Empty;
        if (args == null || args.Length < 3) return false;
        for (int i = 0; i < args.Length - 2; i++)
        {
            if (args[i].Equals("--connect", StringComparison.OrdinalIgnoreCase) ||
                args[i].Equals("--attach", StringComparison.OrdinalIgnoreCase))
            {
                string candIp = args[i + 1].Trim();
                string candBusId = args[i + 2].Trim();
                if (USBAnywhere.Utils.InputValidator.IsValidCliServerTarget(candIp) &&
                    USBAnywhere.Utils.InputValidator.IsValidCliDeviceTarget(candBusId))
                {
                    ip = candIp;
                    busId = candBusId;
                    return true;
                }
            }
        }
        return false;
    }

    private static async Task<bool> TrySendIpcConnectAsync(string ip, string busId)
    {
        try
        {
            using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", IpcPipeName, System.IO.Pipes.PipeDirection.Out);
            await pipe.ConnectAsync(1500);
            using var writer = new System.IO.StreamWriter(pipe, System.Text.Encoding.UTF8) { AutoFlush = true };
            await writer.WriteLineAsync($"CONNECT|{ip}|{busId}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[IPC Connect] {ex.Message}");
            return false;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    internal static bool IsHeadlessCliInvocation(string[]? args)
    {
        if (args == null || args.Length == 0) return false;
        return args.Any(a =>
            a.Equals("--disconnect-all", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--disconnect", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--quit", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--exit", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--status", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--doctor", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--export-diagnostics", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--pair", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--remove-ude-node", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--install-ude-driver", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--ensure-ude-driver", StringComparison.OrdinalIgnoreCase));
    }

    internal static bool TryParseInstallUdeDriverArg(string[]? args, out string? infPath)
    {
        infPath = null;
        if (args == null || args.Length == 0) return false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--install-ude-driver", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    infPath = args[i + 1].Trim();
                }
                return true;
            }
        }
        return false;
    }

    internal static string BuildHeadlessReportJson(
        bool isDoctor,
        string version,
        Models.DriverStatus driver,
        IReadOnlyList<Models.ConnectedDevice> connected,
        int favoritesCount,
        bool autoDetachOnSleep,
        bool isPortableOs)
    {
        if (isDoctor)
        {
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                mode = "doctor",
                version,
                driverInstalled = driver.Installed,
                driverStatus = driver.Status,
                isPortableOs,
                connectedCount = connected.Count,
                favoritesCount,
                autoDetachOnSleep,
                healthy = driver.Installed
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }

        return System.Text.Json.JsonSerializer.Serialize(new
        {
            mode = "status",
            version,
            driver = new { installed = driver.Installed, status = driver.Status },
            connectedCount = connected.Count,
            favoritesCount,
            connected = connected.Select(d => new
            {
                port = d.Port,
                serverIp = d.ServerIP,
                busId = d.BusId,
                vid = d.VendorId,
                pid = d.ProductId,
                serial = d.Serial,
                description = d.Description
            })
        }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }

    private static async Task<int?> TryHandleHeadlessCliAsync(string[] args)
    {
        bool removeUdeNode = args.Any(a => a.Equals("--remove-ude-node", StringComparison.OrdinalIgnoreCase));
        bool ensureUdeDriver = args.Any(a => a.Equals("--ensure-ude-driver", StringComparison.OrdinalIgnoreCase));
        bool upgradeOnly = args.Any(a => a.Equals("--upgrade-only", StringComparison.OrdinalIgnoreCase));
        bool installUdeDriver = TryParseInstallUdeDriverArg(args, out string? explicitUdeInfPath);

        if (removeUdeNode || installUdeDriver || ensureUdeDriver)
        {
            if (!Console.IsOutputRedirected)
            {
                try { AttachConsole(-1); } catch { }
            }

            if (!IsRunningAsAdmin())
            {
                Console.Error.WriteLine("Administrator privileges are required for UDE driver node operations.");
                return 1;
            }

            if (removeUdeNode)
            {
                var removeRes = NativeDevnodeInstaller.RemoveRootDeviceNodes(DriverService.UdeHardwareId);
                if (!removeRes.Success)
                {
                    Console.Error.WriteLine(removeRes.ErrorMessage ?? "Failed to remove UDE device node.");
                    return 1;
                }
                Console.WriteLine($"Removed {removeRes.AffectedNodes} UDE device node(s).");
                return 0;
            }

            string expectedDriversDir = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "drivers"));
            if (ensureUdeDriver && !installUdeDriver)
            {
                bool dirReparse = System.IO.Directory.Exists(expectedDriversDir)
                    && (System.IO.File.GetAttributes(expectedDriversDir) & System.IO.FileAttributes.ReparsePoint) != 0;
                if (dirReparse)
                {
                    Console.Error.WriteLine("Refused untrusted or redirected drivers directory.");
                    return 1;
                }
                if (!DriverService.NeedsDriverUpdate(expectedDriversDir, upgradeOnly))
                    return 0;

                if (!DriverService.IsPortableOperatingSystem())
                {
                    string filterInf = System.IO.Path.Combine(expectedDriversDir, "usbip2_filter.inf");
                    if (System.IO.File.Exists(filterInf))
                    {
                        var pnputilFilter = System.IO.Path.Combine(System.Environment.SystemDirectory, "pnputil.exe");
                        if (System.IO.File.Exists(pnputilFilter))
                        {
                            try
                            {
                                var psiFilter = new ProcessStartInfo
                                {
                                    FileName = pnputilFilter,
                                    UseShellExecute = false,
                                    CreateNoWindow = true
                                };
                                psiFilter.ArgumentList.Add("/add-driver");
                                psiFilter.ArgumentList.Add(filterInf);
                                psiFilter.ArgumentList.Add("/install");
                                using var pFilter = Process.Start(psiFilter);
                                if (pFilter != null && !pFilter.WaitForExit(30000))
                                    try { pFilter.Kill(true); } catch { }
                            }
                            catch { }
                        }
                    }
                }
            }

            string resolvedInf = System.IO.Path.GetFullPath(!string.IsNullOrWhiteSpace(explicitUdeInfPath)
                ? explicitUdeInfPath
                : System.IO.Path.Combine(expectedDriversDir, "usbip2_ude.inf"));

            string expectedPrefix = expectedDriversDir.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
            bool insideDriversDir = resolvedInf.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase)
                && string.Equals(System.IO.Path.GetFileName(resolvedInf), "usbip2_ude.inf", StringComparison.OrdinalIgnoreCase);
            bool hasReparsePoint = (System.IO.Directory.Exists(expectedDriversDir) && (System.IO.File.GetAttributes(expectedDriversDir) & System.IO.FileAttributes.ReparsePoint) != 0)
                || (System.IO.File.Exists(resolvedInf) && (System.IO.File.GetAttributes(resolvedInf) & System.IO.FileAttributes.ReparsePoint) != 0);

            if (!insideDriversDir || hasReparsePoint)
            {
                Console.Error.WriteLine("Refused untrusted or redirected UDE INF path.");
                return 1;
            }

            NativeDevnodeInstaller.RemoveRootDeviceNodes(DriverService.UdeHardwareId);
            var installRes = NativeDevnodeInstaller.InstallRootDeviceNode(resolvedInf, DriverService.UdeHardwareId);
            if (installRes.Success)
            {
                Console.WriteLine(installRes.RebootRequired
                    ? "UDE driver installed successfully (reboot required)."
                    : "UDE driver installed successfully.");
                return 0;
            }

            Console.Error.WriteLine($"Native UDE install failed (Win32 {installRes.Win32Error}): {installRes.ErrorMessage}. Trying pnputil fallback...");
            try
            {
                var pnputil = System.IO.Path.Combine(System.Environment.SystemDirectory, "pnputil.exe");
                if (!System.IO.File.Exists(pnputil))
                {
                    Console.Error.WriteLine("pnputil.exe not found in SystemDirectory.");
                    return 1;
                }
                var psi = new ProcessStartInfo
                {
                    FileName = pnputil,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("/add-driver");
                psi.ArgumentList.Add(resolvedInf);
                psi.ArgumentList.Add("/install");
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    if (!proc.WaitForExit(30000))
                    {
                        try { proc.Kill(true); } catch { }
                        Console.Error.WriteLine("pnputil fallback timed out.");
                        return 1;
                    }
                    if (proc.ExitCode == 0 || proc.ExitCode == 3010)
                    {
                        var retryRes = NativeDevnodeInstaller.InstallRootDeviceNode(resolvedInf, DriverService.UdeHardwareId);
                        if (retryRes.Success)
                            return 0;
                        Console.Error.WriteLine($"pnputil staged driver but devnode creation failed: {retryRes.ErrorMessage}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"pnputil fallback failed: {ex.Message}");
            }
            return 1;
        }

        bool disconnectAll = args.Any(a => a.Equals("--disconnect-all", StringComparison.OrdinalIgnoreCase));
        bool quitApp = args.Any(a => a.Equals("--quit", StringComparison.OrdinalIgnoreCase) || a.Equals("--exit", StringComparison.OrdinalIgnoreCase));
        bool statusCmd = args.Any(a => a.Equals("--status", StringComparison.OrdinalIgnoreCase));
        bool doctorCmd = args.Any(a => a.Equals("--doctor", StringComparison.OrdinalIgnoreCase));
        bool exportDiagCmd = args.Any(a => a.Equals("--export-diagnostics", StringComparison.OrdinalIgnoreCase));
        string? exportDiagPath = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--export-diagnostics", StringComparison.OrdinalIgnoreCase) && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                exportDiagPath = args[i + 1];
                break;
            }
        }
        bool jsonOut = args.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase));
        string? pairHost = null;
        string? pairCode = null;
        for (int i = 0; i < args.Length - 2; i++)
        {
            if (args[i].Equals("--pair", StringComparison.OrdinalIgnoreCase))
            {
                pairHost = args[i + 1];
                pairCode = args[i + 2];
                break;
            }
        }
        string? disconnectPort = null;
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--disconnect", StringComparison.OrdinalIgnoreCase))
            {
                disconnectPort = args[i + 1];
                break;
            }
        }

        if (!disconnectAll && !quitApp && !statusCmd && !doctorCmd && !exportDiagCmd && string.IsNullOrWhiteSpace(pairHost) && string.IsNullOrWhiteSpace(disconnectPort))
            return null;

        try
        {
            if ((statusCmd || doctorCmd || exportDiagCmd || !string.IsNullOrWhiteSpace(pairHost)) && !Console.IsOutputRedirected)
            {
                try { AttachConsole(-1); } catch { }
            }

            if (quitApp)
            {
                try
                {
                    if (EventWaitHandle.TryOpenExisting(GracefulExitEventName, out var exitEvent))
                    {
                        using (exitEvent)
                            exitEvent.Set();
                    }
                }
                catch { }
            }
            else if (disconnectAll)
            {
                try
                {
                    if (EventWaitHandle.TryOpenExisting(DisconnectAllEventName, out var disconnectEvent))
                    {
                        using (disconnectEvent)
                            disconnectEvent.Set();
                        await Task.Delay(75);
                    }
                }
                catch { }
            }

            var services = new ServiceCollection();
            ConfigureServices(services, suppressConsoleLogging: true);
            using var sp = services.BuildServiceProvider();
            sp.GetRequiredService<IEnvironmentService>().Initialize();
            var logger = sp.GetRequiredService<ILoggerService>();
            logger.Initialize();
            sp.GetRequiredService<IConfigService>().Load();
            var usbip = sp.GetRequiredService<IUsbipService>();

            if (!string.IsNullOrWhiteSpace(pairHost) && !string.IsNullOrWhiteSpace(pairCode))
            {
                var pairSvc = new PairingClientService(sp.GetRequiredService<IConfigService>());
                var (ok, entry, msg) = await pairSvc.PairWithServerAsync(pairHost, pairCode);
                Console.WriteLine(ok ? $"Paired with {entry?.ServerName} ({entry?.Host})" : $"Pairing failed: {msg}");
            }
            else if (exportDiagCmd)
            {
                var env = sp.GetRequiredService<IEnvironmentService>();
                var cfg = sp.GetRequiredService<IConfigService>().Load();
                var drvSvc = sp.GetRequiredService<IDriverService>();
                string drvStatus = drvSvc.GetDriverStatus();
                var connected = await usbip.GetConnectedDevicesAsync();
                var persistent = await usbip.GetKernelPersistentDevicesAsync();
                var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "3.6.8";
                var extraLines = new[]
                {
                    $"ReceiveMode: {cfg.DefaultReceiveMode}",
                    $"AutoDetachOnSleep: {cfg.AutoDetachOnSleep}",
                    $"LocalApiEnabled: {cfg.LocalApiEnabled}",
                    $"EnforceSessionIsolation: {cfg.EnforceSessionIsolation}",
                    $"FavoritesCount: {cfg.Favorites?.Count ?? 0}",
                    $"PairedServersCount: {cfg.PairedServers?.Count ?? 0}"
                };
                string zipPath = KernelDiagnosticsService.ExportDiagnosticBundle(
                    outputZipPath: exportDiagPath,
                    recentUiLogs: null,
                    driverStatusText: drvStatus,
                    connectedDevices: connected,
                    persistentDevices: persistent,
                    logsDirectory: env.LogsPath,
                    appVersion: ver,
                    isPortableMode: env.IsPortableMode,
                    extraSummaryLines: extraLines);
                Console.WriteLine(jsonOut
                    ? System.Text.Json.JsonSerializer.Serialize(new { zipPath })
                    : zipPath);
            }
            else if (statusCmd || doctorCmd)
            {
                var cfg = sp.GetRequiredService<IConfigService>().Load();
                var drvSvc = sp.GetRequiredService<IDriverService>();
                var drv = new Models.DriverStatus
                {
                    Installed = await drvSvc.IsDriverInstalledAsync(),
                    Status = drvSvc.GetDriverStatus()
                };
                var connected = await usbip.GetConnectedDevicesAsync();
                var favCount = cfg.Favorites?.Count ?? 0;
                var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "3.6.8";
                bool portable = false;
                try
                {
                    using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control");
                    portable = Convert.ToInt32(key?.GetValue("PortableOperatingSystem", 0)) != 0;
                }
                catch { }

                if (jsonOut)
                {
                    Console.WriteLine(BuildHeadlessReportJson(doctorCmd, ver, drv, connected, favCount, cfg.AutoDetachOnSleep, portable));
                }
                else if (doctorCmd)
                {
                    Console.WriteLine($"USBAnywhere Doctor v{ver}");
                    Console.WriteLine($"  Driver Installed : {drv.Installed} ({drv.Status})");
                    Console.WriteLine($"  Portable OS (WTG): {portable}");
                    Console.WriteLine($"  Connected Ports  : {connected.Count}");
                    Console.WriteLine($"  Saved Favorites  : {favCount}");
                    Console.WriteLine($"  Sleep AutoDetach : {cfg.AutoDetachOnSleep}");
                }
                else
                {
                    Console.WriteLine($"USBAnywhere v{ver} | Driver: {drv.Status} | Connected: {connected.Count} | Favorites: {favCount}");
                    foreach (var d in connected)
                        Console.WriteLine($"  Port {d.Port}: {d.ServerIP}/{d.BusId} ({d.VendorId}:{d.ProductId}) {d.Description}");
                }
            }
            else if (disconnectAll || quitApp)
            {
                int detached = await usbip.DetachAllConnectedDevicesAsync();
                logger.Info($"CLI headless {(quitApp ? "--quit" : "--disconnect-all")}: detached {detached} device(s).");
            }
            else if (!string.IsNullOrWhiteSpace(disconnectPort))
            {
                bool ok = await usbip.DetachDeviceAsync(disconnectPort.Trim());
                logger.Info($"CLI headless --disconnect {disconnectPort}: {(ok ? "OK" : "FAILED")}.");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[HeadlessCli] {ex.Message}");
        }
        finally
        {
            try { Console.Out.Flush(); } catch { }
        }

        return 0;
    }

    private static void ConfigureServices(IServiceCollection services) =>
        ConfigureServices(services, suppressConsoleLogging: false);

    private static void ConfigureServices(IServiceCollection services, bool suppressConsoleLogging)
    {
        // Core infrastructure
        services.AddSingleton<IEnvironmentService, EnvironmentService>();
        services.AddSingleton<ILoggerService, LoggerService>();
        services.AddSingleton<IConfigService, ConfigService>();

        // Microsoft.Extensions.Logging (bridged to file logger for WinExe mode)
        services.AddSingleton<ILoggerProvider, FileLoggerProvider>();
        services.AddLogging(b =>
        {
            if (!suppressConsoleLogging)
                b.AddConsole();
            // FileLoggerProvider already registered as Singleton above
            b.SetMinimumLevel(LogLevel.Information);
        });

        // Domain services
        services.AddSingleton<IUsbipService, UsbipService>();
        services.AddSingleton<IUpdateService, UpdateService>();
        services.AddSingleton<IVpnService, VpnService>();
        services.AddSingleton<IDriverService, DriverService>();
        services.AddSingleton<IUsbIdsService, UsbIdsService>();
        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddSingleton<IFavoritesService, FavoritesService>();
        services.AddSingleton<IConnectionMonitorService, ConnectionMonitorService>();
        services.AddSingleton<INetworkScanner, NetworkScanner>();
        services.AddSingleton<INotificationService, NotificationService>();

        // ViewModels
        services.AddSingleton<MainViewModel>();

        // UI
        services.AddTransient<MainWindow>();
    }

    /// <summary>
    /// Check if the current process is running with administrator privileges.
    /// </summary>
    private static bool IsRunningAsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { if (_ownsMutex) _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}

