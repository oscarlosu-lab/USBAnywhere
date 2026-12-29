using System.Windows;
using System.Windows.Controls;
using USBAnywhere.Models;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Views;

public partial class PairServerDialog : Window
{
    private readonly IConfigService _config;
    private readonly ILocalizationService _localization;
    private readonly string _language;
    private readonly IUsbipService? _usbipService;

    public string? PairedHost { get; private set; }

    private sealed record PairedRow(string Host, string Display);

    public PairServerDialog(
        IConfigService config,
        string? initialHost = null,
        ILocalizationService? localization = null,
        string language = "es",
        IUsbipService? usbipService = null)
    {
        _config = config;
        _localization = localization ?? new LocalizationService();
        _language = string.IsNullOrWhiteSpace(language) ? "es" : language;
        _usbipService = usbipService;

        InitializeComponent();
        FlowDirection = LocalizationService.GetFlowDirection(_language);
        ApplyLocalization();
        LoadMtlsState();

        if (!string.IsNullOrWhiteSpace(initialHost))
        {
            var trimmed = initialHost.Trim();
            txtHost.Text = trimmed;
            if (InputValidator.TryParseHostAndPort(trimmed, out var bare, out _))
            {
                txtMtlsHost.Text = bare;
            }
            else
            {
                txtMtlsHost.Text = trimmed;
            }
        }
    }

    private void ApplyLocalization()
    {
        Title = _localization.GetText("pair_title", _language);
        tabLegacyPair.Header = _localization.GetText("pair_tab_legacy", _language);
        tabMutualTls.Header = _localization.GetText("pair_tab_mtls", _language);
        lblUa2Token.Text = _localization.GetText("pair_ua2_label", _language);
        lblHost.Text = _localization.GetText("pair_host_label", _language);
        lblCode.Text = _localization.GetText("pair_code_label", _language);
        chkUseTls.Content = _localization.GetText("pair_tls_check", _language);
        btnCancel.Content = _localization.GetText("pair_btn_cancel", _language);
        btnPairNow.Content = _localization.GetText("pair_btn_confirm", _language);

        lblPcPin.Text = _localization.GetText("pair_mtls_pc_pin", _language);
        btnCopyPcPin.Content = _localization.GetText("pair_mtls_copy", _language);
        btnRotatePcKey.Content = _localization.GetText("pair_mtls_rotate", _language);
        lblMtlsHost.Text = _localization.GetText("pair_mtls_host", _language);
        lblMtlsPort.Text = _localization.GetText("pair_mtls_port", _language);
        lblMtlsName.Text = _localization.GetText("pair_mtls_name", _language);
        lblMtlsServerPin.Text = _localization.GetText("pair_mtls_server_pin", _language);
        btnPairMtls.Content = _localization.GetText("pair_mtls_btn", _language);
        lblPairedList.Text = _localization.GetText("pair_mtls_list", _language);

        if (!SecureClientIdentity.IsTls13Supported)
        {
            txtWin10Notice.Text = _localization.GetText("pair_mtls_win10_notice", _language);
            txtWin10Notice.Visibility = Visibility.Visible;
        }
    }

    private void LoadMtlsState()
    {
        try
        {
            txtPcPin.Text = SecureClientIdentity.FormatFingerprint(SecureClientIdentity.GetFingerprint());
        }
        catch (Exception ex)
        {
            txtMtlsStatus.Text = ex.Message;
        }
        RefreshPairedList();
    }

    private void RefreshPairedList()
    {
        var cfg = _config.Load();
        var rows = (cfg.PairedServers ?? new List<PairedServerEntry>())
            .Select(s => new PairedRow(
                s.Host,
                $"{(string.IsNullOrWhiteSpace(s.ServerName) ? s.Host : s.ServerName)} ({s.Host}) — {(s.UseMutualTls ? "mTLS" : (s.UseTls ? "TLS" : "TCP"))}"))
            .ToList();
        lstPairedServers.ItemsSource = rows;
    }

    private void TxtUa2Token_TextChanged(object sender, TextChangedEventArgs e)
    {
        var parsed = PairingClientService.ParseUa2Token(txtUa2Token.Text);
        if (parsed == null) return;

        txtHost.Text = InputValidator.FormatHostPort(parsed.Value.Host, parsed.Value.UsbipPort);
        txtCode.Text = parsed.Value.Code;
        chkUseTls.IsChecked = parsed.Value.TlsPort > 0 && !string.IsNullOrWhiteSpace(parsed.Value.TlsFingerprint);
        txtPairStatus.Text = string.Format(
            _localization.GetText("pair_status_ua2_valid", _language),
            parsed.Value.ServerName,
            parsed.Value.Host);
    }

    private async void BtnPairNow_Click(object sender, RoutedEventArgs e)
    {
        btnPairNow.IsEnabled = false;
        txtPairStatus.Text = _localization.GetText("pair_status_pairing", _language);
        try
        {
            var host = txtHost.Text.Trim();
            var code = txtCode.Text.Trim();
            var svc = new PairingClientService(_config);
            var (ok, entry, msg) = await svc.PairWithServerAsync(host, code);
            if (!ok || entry == null)
            {
                txtPairStatus.Text = $"Error: {msg}";
                return;
            }

            if (chkUseTls.IsChecked != true)
            {
                var cfg = _config.Load();
                var saved = cfg.PairedServers.FirstOrDefault(s => string.Equals(s.Host, entry.Host, StringComparison.OrdinalIgnoreCase));
                if (saved != null)
                {
                    saved.UseTls = false;
                    _config.Save(cfg);
                }
            }

            PairedHost = InputValidator.FormatHostPort(entry.Host, entry.UsbipPort);
            var fpPreview = string.IsNullOrEmpty(entry.TlsFingerprint) ? "N/A" : entry.TlsFingerprint[..Math.Min(16, entry.TlsFingerprint.Length)];
            txtPairStatus.Text = string.Format(
                _localization.GetText("pair_status_paired", _language),
                entry.ServerName,
                fpPreview);
            RefreshPairedList();
            DialogResult = true;
            Close();
        }
        finally
        {
            btnPairNow.IsEnabled = true;
        }
    }

    private void BtnCopyPcPin_Click(object sender, RoutedEventArgs e)
    {
        var fp = SecureClientIdentity.NormalizeFingerprint(txtPcPin.Text);
        if (fp != null)
        {
            System.Windows.Clipboard.SetText(fp);
            txtMtlsStatus.Text = _localization.GetText("pair_mtls_copied", _language);
        }
    }

    private void BtnRotatePcKey_Click(object sender, RoutedEventArgs e)
    {
        using var fresh = SecureClientIdentity.RotateIdentity();
        txtPcPin.Text = SecureClientIdentity.FormatFingerprint(SecureClientIdentity.ComputeFingerprint(fresh));
        _usbipService?.ResetMutualTlsBridges();
        txtMtlsStatus.Text = _localization.GetText("pair_mtls_rotated", _language);
    }

    private async void BtnPairMtls_Click(object sender, RoutedEventArgs e)
    {
        var rawHost = txtMtlsHost.Text.Trim();
        var serverPin = SecureClientIdentity.NormalizeFingerprint(txtMtlsServerPin.Text);
        if (!InputValidator.TryParseHostAndPort(rawHost, out var bareHost, out _) && !InputValidator.IsValidHost(rawHost))
        {
            txtMtlsStatus.Text = _localization.GetText("pair_mtls_err_host", _language);
            return;
        }
        if (string.IsNullOrWhiteSpace(bareHost)) bareHost = rawHost;

        if (!int.TryParse(txtMtlsPort.Text.Trim(), out int tlsPort) || !InputValidator.IsValidTcpPort(tlsPort))
        {
            tlsPort = 3243;
        }
        if (serverPin == null)
        {
            txtMtlsStatus.Text = _localization.GetText("pair_mtls_err_pin", _language);
            return;
        }

        btnPairMtls.IsEnabled = false;
        txtMtlsStatus.Text = _localization.GetText("pair_status_pairing", _language);
        try
        {
            using var clientCert = SecureClientIdentity.GetOrCreateIdentity();
            var res = await TlsTunnelBridge.TestMutualTlsAsync(bareHost, tlsPort, serverPin, clientCert);
            if (!res.Success)
            {
                txtMtlsStatus.Text = $"{res.FailureKind}: {res.Message}";
                return;
            }

            var cfg = _config.Load();
            cfg.PairedServers ??= new List<PairedServerEntry>();
            cfg.PairedServers.RemoveAll(s => string.Equals(s.Host, bareHost, StringComparison.OrdinalIgnoreCase));
            var serverName = string.IsNullOrWhiteSpace(txtMtlsName.Text) ? bareHost : txtMtlsName.Text.Trim();
            cfg.PairedServers.Add(new PairedServerEntry
            {
                Host = bareHost,
                ServerName = serverName,
                UsbipPort = 3240,
                TlsPort = tlsPort,
                TlsFingerprint = serverPin,
                UseTls = true,
                UseMutualTls = true,
                PairedAtUtc = DateTime.UtcNow.ToString("O")
            });
            _config.Save(cfg);

            PairedHost = InputValidator.FormatHostPort(bareHost, tlsPort);
            txtMtlsStatus.Text = res.Message;
            RefreshPairedList();
        }
        finally
        {
            btnPairMtls.IsEnabled = true;
        }
    }

    private async void BtnForgetServer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string host) return;
        if (_usbipService != null)
        {
            await _usbipService.ForgetPairedServerAsync(host);
        }
        else
        {
            var cfg = _config.Load();
            cfg.PairedServers?.RemoveAll(s => string.Equals(s.Host, host, StringComparison.OrdinalIgnoreCase));
            _config.Save(cfg);
        }
        RefreshPairedList();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = !string.IsNullOrEmpty(PairedHost);
        Close();
    }
}
