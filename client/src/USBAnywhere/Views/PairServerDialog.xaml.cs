using System.Windows;
using System.Windows.Controls;
using USBAnywhere.Services;
using USBAnywhere.Services.Interfaces;
using USBAnywhere.Utils;

namespace USBAnywhere.Views;

public partial class PairServerDialog : Window
{
    private readonly IConfigService _config;
    private readonly ILocalizationService _localization;
    private readonly string _language;

    public string? PairedHost { get; private set; }

    public PairServerDialog(
        IConfigService config,
        string? initialHost = null,
        ILocalizationService? localization = null,
        string language = "es")
    {
        _config = config;
        _localization = localization ?? new LocalizationService();
        _language = string.IsNullOrWhiteSpace(language) ? "es" : language;

        InitializeComponent();
        FlowDirection = LocalizationService.GetFlowDirection(_language);
        ApplyLocalization();

        if (!string.IsNullOrWhiteSpace(initialHost))
        {
            txtHost.Text = initialHost.Trim();
        }
    }

    private void ApplyLocalization()
    {
        Title = _localization.GetText("pair_title", _language);
        lblUa2Token.Text = _localization.GetText("pair_ua2_label", _language);
        lblHost.Text = _localization.GetText("pair_host_label", _language);
        lblCode.Text = _localization.GetText("pair_code_label", _language);
        chkUseTls.Content = _localization.GetText("pair_tls_check", _language);
        btnCancel.Content = _localization.GetText("pair_btn_cancel", _language);
        btnPairNow.Content = _localization.GetText("pair_btn_confirm", _language);
    }

    private void TxtUa2Token_TextChanged(object sender, TextChangedEventArgs e)
    {
        var parsed = PairingClientService.ParseUa2Token(txtUa2Token.Text);
        if (parsed == null)
        {
            return;
        }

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
            DialogResult = true;
            Close();
        }
        finally
        {
            btnPairNow.IsEnabled = true;
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
