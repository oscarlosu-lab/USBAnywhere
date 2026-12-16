using System.Diagnostics;
using System.Text;

namespace USBAnywhere.Linux.Services;

public sealed record CommandExecutionResult(int ExitCode, string StdOut, string StdErr, bool TimedOut);

public sealed record CommandSpec(string FileName, IReadOnlyList<string> Arguments);

public interface ILinuxCommandRunner
{
    Task<CommandExecutionResult> RunAsync(
        string fileName,
        IReadOnlyList<string> args,
        int timeoutMs = 20000,
        CancellationToken ct = default);
}

/// <summary>
/// Safely constructs and executes commands for the Linux control daemon,
/// delegating privileged operations through pkexec when running unprivileged.
/// </summary>
public sealed class LinuxPrivilegeRunner : ILinuxCommandRunner
{
    private static readonly string[] CandidateCtlPaths =
    [
        "/usr/local/bin/usbanywhere-ctl",
        "/usr/bin/usbanywhere-ctl",
        "/opt/usbanywhere/usbanywhere-ctl"
    ];

    public static string ResolveCtlPath(Func<string, bool>? fileExists = null, string? baseDirectory = null)
    {
        var exists = fileExists ?? File.Exists;
        foreach (var candidate in CandidateCtlPaths)
        {
            if (exists(candidate))
            {
                return candidate;
            }
        }

        var appBase = baseDirectory ?? AppContext.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(appBase))
        {
            var localCtl = Path.Combine(appBase, "usbanywhere-ctl");
            if (exists(localCtl))
            {
                return localCtl;
            }
        }

        return "usbanywhere-ctl";
    }

    public static bool IsCurrentProcessRoot()
    {
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        if (string.Equals(Environment.UserName, "root", StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            if (File.Exists("/proc/self/status"))
            {
                foreach (var line in File.ReadLines("/proc/self/status"))
                {
                    if (line.StartsWith("Uid:", StringComparison.Ordinal))
                    {
                        var parts = line.Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 && parts[1] == "0")
                        {
                            return true;
                        }
                        break;
                    }
                }
            }
        }
        catch
        {
            // Ignore procfs read errors on restricted environments
        }

        return false;
    }

    public static CommandSpec BuildCommandSpec(
        string ctlPath,
        IReadOnlyList<string> args,
        bool requiresElevation,
        bool isRoot)
    {
        if (string.IsNullOrWhiteSpace(ctlPath) || ContainsUnsafeControlChars(ctlPath))
        {
            throw new ArgumentException("Invalid control binary path.", nameof(ctlPath));
        }

        var safeArgs = new List<string>(args.Count);
        foreach (var arg in args)
        {
            if (arg is null || ContainsUnsafeControlChars(arg))
            {
                throw new ArgumentException("Command argument contains unsafe control characters.", nameof(args));
            }
            safeArgs.Add(arg);
        }

        if (requiresElevation && !isRoot)
        {
            var pkexecArgs = new List<string>(safeArgs.Count + 1) { ctlPath };
            pkexecArgs.AddRange(safeArgs);
            return new CommandSpec("pkexec", pkexecArgs);
        }

        return new CommandSpec(ctlPath, safeArgs);
    }

    private static bool ContainsUnsafeControlChars(string value)
    {
        foreach (var ch in value)
        {
            if (ch == '\0' || ch == '\r' || ch == '\n')
            {
                return true;
            }
        }
        return false;
    }

    public async Task<CommandExecutionResult> RunAsync(
        string fileName,
        IReadOnlyList<string> args,
        int timeoutMs = 20000,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName) || ContainsUnsafeControlChars(fileName))
        {
            return new CommandExecutionResult(-1, string.Empty, "Invalid executable name.", false);
        }

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in args)
        {
            if (arg is null || ContainsUnsafeControlChars(arg))
            {
                return new CommandExecutionResult(-1, string.Empty, "Unsafe command argument rejected.", false);
            }
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        try
        {
            if (!process.Start())
            {
                return new CommandExecutionResult(-1, string.Empty, $"Failed to start {fileName}.", false);
            }
        }
        catch (Exception ex)
        {
            return new CommandExecutionResult(-1, string.Empty, ex.Message, false);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(Math.Max(1000, timeoutMs));

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            return new CommandExecutionResult(process.ExitCode, stdout, stderr, false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Best effort process termination on timeout
            }

            return new CommandExecutionResult(-1, string.Empty, "Command timed out.", !ct.IsCancellationRequested);
        }
    }
}
