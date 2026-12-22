using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MITMPulse.Models;
using MITMPulse.Services;

namespace MITMPulse.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly ISslInspectionService _sslInspectionService;
    private readonly IProxyService _proxyService;
    private readonly IHistoryService _historyService;
    private readonly ISettingsService? _settingsService;

    public string AppTitleWithVersion
    {
        get
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            string verStr = version != null ? $"v{version.Major}.{version.Minor}.{version.Build}" : "v1.0.0";
            return $"MITMPulse {verStr}";
        }
    }

    [ObservableProperty]
    private ObservableCollection<LanguageOption> _availableLanguages = new();

    [ObservableProperty]
    private LanguageOption? _selectedLanguage;

    [ObservableProperty]
    private ObservableCollection<EndpointPreset> _presets = new();

    [ObservableProperty]
    private EndpointPreset? _selectedPreset;

    [ObservableProperty]
    private string _targetInput = "global-all.g.nssvc.net:443";

    [ObservableProperty]
    private string _expectedThumbprint = string.Empty;

    [ObservableProperty]
    private ProxyMode _selectedProxyMode = ProxyMode.System;

    private DateTime? _disclaimerAckDate;

    [ObservableProperty]
    private string _customProxyHost = string.Empty;

    [ObservableProperty]
    private int _customProxyPort = 8080;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private SslInspectionResult? _inspectionResult;

    [ObservableProperty]
    private ObservableCollection<InspectionHistoryEntry> _history = new();

    public bool IsSslInspectionDetected => !IsLoading && InspectionResult != null && InspectionResult.IsSuccess && InspectionResult.IsSslInspectionDetected;
    public bool IsCertificateExpired => !IsLoading && InspectionResult != null && InspectionResult.IsSuccess && !InspectionResult.IsSslInspectionDetected && InspectionResult.ServerCertificate != null && (DateTime.UtcNow > InspectionResult.ServerCertificate.ValidTo || DateTime.UtcNow < InspectionResult.ServerCertificate.ValidFrom);
    public bool IsDirectConnection => !IsLoading && InspectionResult != null && InspectionResult.IsSuccess && !InspectionResult.IsSslInspectionDetected && !IsCertificateExpired;
    public bool IsConnectionError => !IsLoading && InspectionResult != null && !InspectionResult.IsSuccess;
    public bool IsDtlsActive => !IsLoading && InspectionResult != null && InspectionResult.IsSuccess && InspectionResult.IsDtlsSupported;

    partial void OnInspectionResultChanged(SslInspectionResult? value)
    {
        OnPropertyChanged(nameof(IsSslInspectionDetected));
        OnPropertyChanged(nameof(IsCertificateExpired));
        OnPropertyChanged(nameof(IsDirectConnection));
        OnPropertyChanged(nameof(IsConnectionError));
        OnPropertyChanged(nameof(IsDtlsActive));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsSslInspectionDetected));
        OnPropertyChanged(nameof(IsCertificateExpired));
        OnPropertyChanged(nameof(IsDirectConnection));
        OnPropertyChanged(nameof(IsConnectionError));
        OnPropertyChanged(nameof(IsDtlsActive));
    }

    public MainViewModel(
        ISslInspectionService sslInspectionService,
        IProxyService proxyService,
        IHistoryService historyService,
        ISettingsService? settingsService = null,
        AppSettings? initialSettings = null)
    {
        _sslInspectionService = sslInspectionService;
        _proxyService = proxyService;
        _historyService = historyService;
        _settingsService = settingsService;

        InitializeLanguages(initialSettings?.LanguageCode ?? "auto");

        if (initialSettings != null)
        {
            SelectedProxyMode = initialSettings.SelectedProxyMode;
            CustomProxyHost = initialSettings.CustomProxyHost;
            CustomProxyPort = initialSettings.CustomProxyPort;
            _disclaimerAckDate = initialSettings.DisclaimerAckDate;
        }

        InitializePresets();
        _ = LoadHistoryAsync();
    }

    public void CheckFirstLaunchDisclaimer()
    {
        if (_disclaimerAckDate.HasValue) return;

        string title = LocalizedStrings.Instance["DisclaimerTitle"];
        string text = LocalizedStrings.Instance["DisclaimerText"];

        System.Windows.MessageBox.Show(
            text,
            title,
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information);

        _disclaimerAckDate = DateTime.UtcNow;
        _ = SaveSettingsAsync();
    }

    private void InitializeLanguages(string initialCode)
    {
        AvailableLanguages = new ObservableCollection<LanguageOption>
        {
            new LanguageOption("auto", "Auto (System Language)"),
            new LanguageOption("en", "English (en-US)"),
            new LanguageOption("it", "Italiano (it-IT)"),
            new LanguageOption("fr", "Français (fr-FR)")
        };

        SelectedLanguage = AvailableLanguages.FirstOrDefault(l => l.Code.Equals(initialCode, StringComparison.OrdinalIgnoreCase))
                           ?? AvailableLanguages.First();
    }

    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value != null && _settingsService != null)
        {
            _settingsService.ApplyLanguage(value.Code);
            _ = SaveSettingsAsync();
        }
    }

    private void InitializePresets()
    {
        Presets = new ObservableCollection<EndpointPreset>
        {
            new EndpointPreset(
                "NetScaler Gateway Service",
                "global-all.g.nssvc.net",
                443,
                "Citrix NetScaler Gateway Service Endpoint (DaaS)",
                new[] { "DigiCert", "Sectigo", "GoDaddy" },
                new DateTime(2027, 3, 26, 23, 59, 59, DateTimeKind.Utc),
                "D9FB9DD65AC73D24871630CF2B8A4E001CFE5AA3"),

            new EndpointPreset(
                "Citrix Workspace Agent Hub (EU)",
                "agenthub-eu.citrixworkspacesapi.net",
                443,
                "Citrix Workspace Agent Control Plane (Europe)",
                new[] { "DigiCert", "Sectigo" },
                new DateTime(2027, 5, 29, 23, 59, 59, DateTimeKind.Utc),
                "1030A21607F1A0EEA78AEDDE7E8EC1EE3B741CA5"),

            new EndpointPreset(
                "Citrix Workspace Agent Hub (US)",
                "agenthub-us.citrixworkspacesapi.net",
                443,
                "Citrix Workspace Agent Control Plane (United States)",
                new[] { "DigiCert", "Sectigo" },
                new DateTime(2027, 5, 29, 23, 59, 59, DateTimeKind.Utc),
                "A69FFA8E451A4AA6004AEABF9BC39422F86AE648"),

            new EndpointPreset(
                "Citrix Workspace Agent Hub (AP-S)",
                "agenthub-ap-s.citrixworkspacesapi.net",
                443,
                "Citrix Workspace Agent Control Plane (Asia-Pacific)",
                new[] { "DigiCert", "Sectigo" },
                new DateTime(2027, 5, 29, 23, 59, 59, DateTimeKind.Utc),
                "2870CFB4C6EBFDD0A358015F424317A68616DEA1"),

            new EndpointPreset(
                "Microsoft Entra ID / Azure AD",
                "login.microsoftonline.com",
                443,
                "Microsoft Authentication Service (High SSO SSL Inspection Risk)",
                new[] { "DigiCert", "Microsoft", "Sectigo", "GlobalSign" },
                new DateTime(2027, 3, 15, 23, 59, 59, DateTimeKind.Utc),
                "7533FD14D50ABF3BEC9672E70F48DD2A8D280E2A"),

            new EndpointPreset(
                "Azure Virtual Desktop Gateway",
                "rdgateway.wvd.microsoft.com",
                443,
                "Microsoft Remote Desktop / AVD Gateway Service",
                new[] { "Microsoft", "DigiCert", "Sectigo" },
                new DateTime(2027, 3, 8, 12, 36, 36, DateTimeKind.Utc),
                "D3228B03399C8C48DC0EE25045A9E9EA9868E96E;FBB003D0152D0AEC3846F76915BF162E6494457B"),

            new EndpointPreset(
                "Microsoft Teams",
                "teams.microsoft.com",
                443,
                "Microsoft Teams Web & Native Client Endpoint",
                new[] { "Microsoft", "DigiCert", "Sectigo", "GlobalSign" },
                new DateTime(2027, 4, 21, 17, 15, 54, DateTimeKind.Utc),
                "204B2DB378F4501748DE248D695DFA4F13B9864B"),

            new EndpointPreset(
                "Office 365 Exchange",
                "outlook.office365.com",
                443,
                "Microsoft Exchange Online Mail Endpoint",
                new[] { "DigiCert", "Microsoft", "Sectigo", "GlobalSign" },
                new DateTime(2027, 4, 29, 23, 59, 59, DateTimeKind.Utc),
                "1285C76B907378AB55CBEB80ED5C0206FB707248;1DC177F355493A39AFEBB042BA76C086CEA4D39A"),

            new EndpointPreset(
                "GitHub Services",
                "github.com",
                443,
                "GitHub Repository & Git HTTPS Endpoint",
                new[] { "Sectigo", "DigiCert", "USERTrust" },
                new DateTime(2027, 1, 27, 23, 59, 59, DateTimeKind.Utc),
                "E652C8BD1CAFD04A44239FA8DAB0C59DEACB79EE"),

            new EndpointPreset(
                "Amazon S3 API",
                "s3.amazonaws.com",
                443,
                "AWS S3 Cloud Storage API Endpoint",
                new[] { "Amazon", "Starfield", "DigiCert", "Sectigo" },
                new DateTime(2027, 4, 5, 23, 59, 59, DateTimeKind.Utc),
                "FFD2CC93E6A2F0C1C3B5F5684B6493825411D641"),

            new EndpointPreset(
                "Docker Hub Registry",
                "registry-1.docker.io",
                443,
                "Docker Hub Container Image Registry",
                new[] { "Amazon", "Let's Encrypt", "DigiCert", "Sectigo" },
                new DateTime(2027, 3, 10, 23, 59, 59, DateTimeKind.Utc),
                "536DDA64A259990A60571BDAC3D70201A742F618"),

            new EndpointPreset(
                "Zoom Cloud Meetings",
                "zoom.us",
                443,
                "Zoom Video Conferencing Service",
                new[] { "DigiCert", "Sectigo", "GTS" },
                new DateTime(2027, 5, 31, 23, 59, 59, DateTimeKind.Utc),
                "6BC4AE0EFD12108AECEF1DBCC0DA84C53AB43E23"),

            new EndpointPreset(
                "Google Public Web",
                "google.com",
                443,
                "Google Public Edge Endpoint",
                new[] { "GTS", "Google", "DigiCert" },
                new DateTime(2027, 2, 22, 8, 34, 8, DateTimeKind.Utc),
                "BB82CF389FFF7F5533831FDBE31D8F4643DCB356"),

            new EndpointPreset(
                "Cloudflare Public Edge",
                "cloudflare.com",
                443,
                "Cloudflare Public Edge Endpoint",
                new[] { "Cloudflare", "GTS", "Google", "DigiCert", "Sectigo" },
                new DateTime(2027, 2, 1, 23, 47, 8, DateTimeKind.Utc),
                "4FB6A9F126F6FD68391614597DA2E883D9729A3B"),

            new EndpointPreset(
                "BadSSL Expired (Test)",
                "expired.badssl.com",
                443,
                "BadSSL Expired Certificate Test",
                new[] { "COMODO", "Comodo", "Sectigo", "Let's Encrypt", "BadSSL", "DigiCert" },
                new DateTime(2015, 4, 12, 23, 59, 59, DateTimeKind.Utc),
                "4F62A43B80E04071383A4C03B8D99215A429E57A"),

            new EndpointPreset(
                "BadSSL Self-Signed (Test)",
                "self-signed.badssl.com",
                443,
                "BadSSL Self-Signed Certificate Test",
                new[] { "BadSSL" }),

            new EndpointPreset(
                "BadSSL Untrusted Root (Test)",
                "untrusted-root.badssl.com",
                443,
                "BadSSL Untrusted Root Test",
                new[] { "BadSSL" })
        };

        SelectedPreset = Presets.First();
    }

    partial void OnSelectedPresetChanged(EndpointPreset? value)
    {
        if (value != null)
        {
            TargetInput = value.FullAddress;
        }
    }

    [RelayCommand]
    public async Task InspectEndpointAsync()
    {
        if (string.IsNullOrWhiteSpace(TargetInput))
        {
            StatusMessage = "Please specify a target endpoint.";
            return;
        }

        if (SelectedProxyMode == ProxyMode.Custom && string.IsNullOrWhiteSpace(CustomProxyHost))
        {
            StatusMessage = "Custom Proxy mode selected: please specify Proxy Host in Settings tab.";
            return;
        }

        IsLoading = true;
        StatusMessage = "Connecting and inspecting SSL/TLS endpoint...";
        InspectionResult = null;

        string input = TargetInput.Trim();
        if (input.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            input = input.Substring(8);
        }
        else if (input.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            input = input.Substring(7);
        }

        int slashIndex = input.IndexOf('/');
        if (slashIndex >= 0)
        {
            input = input.Substring(0, slashIndex);
        }

        string host = input;
        int port = 443; // Default to port 443 if omitted

        if (host.Contains(':'))
        {
            var parts = host.Split(':');
            host = parts[0];
            if (parts.Length > 1 && int.TryParse(parts[1], out int parsedPort))
            {
                port = parsedPort;
            }
        }

        var proxySettings = new ProxySettings
        {
            Mode = SelectedProxyMode,
            Host = CustomProxyHost,
            Port = CustomProxyPort
        };

        try
        {
            var currentPreset = Presets.FirstOrDefault(p => p.Host.Equals(host, StringComparison.OrdinalIgnoreCase)) ?? SelectedPreset;

            InspectionResult = await _sslInspectionService.InspectEndpointAsync(
                host,
                port,
                proxySettings,
                ExpectedThumbprint,
                currentPreset);

            if (InspectionResult.IsSuccess)
            {
                if (InspectionResult.IsSslInspectionDetected)
                {
                    StatusMessage = "SSL INSPECTION DETECTED (MITM Proxy Active)";
                }
                else if (IsCertificateExpired)
                {
                    StatusMessage = $"CERTIFICATE EXPIRED ({InspectionResult.ServerCertificate?.ValidTo:yyyy-MM-dd}) - Direct Connection";
                }
                else
                {
                    StatusMessage = "DIRECT CONNECTION (No SSL Inspection Detected)";
                }

                await _historyService.SaveEntryAsync(InspectionResult);
                await LoadHistoryAsync();
            }
            else
            {
                StatusMessage = $"Connection failed: {InspectionResult.ErrorMessage}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task LoadHistoryAsync()
    {
        var entries = await _historyService.GetHistoryAsync();
        History = new ObservableCollection<InspectionHistoryEntry>(entries);
    }

    [RelayCommand]
    public async Task ClearHistoryAsync()
    {
        await _historyService.ClearHistoryAsync();
        History.Clear();
        StatusMessage = "History cleared.";
    }

    [RelayCommand]
    public async Task ExportJsonAsync(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        await _historyService.ExportToJsonAsync(filePath);
        StatusMessage = $"Exported history to JSON: {filePath}";
    }

    [RelayCommand]
    public async Task ExportCsvAsync(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        await _historyService.ExportToCsvAsync(filePath);
        StatusMessage = $"Exported history to CSV: {filePath}";
    }

    partial void OnSelectedProxyModeChanged(ProxyMode value) => _ = SaveSettingsAsync();
    partial void OnCustomProxyHostChanged(string value) => _ = SaveSettingsAsync();
    partial void OnCustomProxyPortChanged(int value) => _ = SaveSettingsAsync();

    private async Task SaveSettingsAsync()
    {
        if (_settingsService != null)
        {
            var settings = new AppSettings
            {
                LanguageCode = SelectedLanguage?.Code ?? "auto",
                SelectedProxyMode = SelectedProxyMode,
                CustomProxyHost = CustomProxyHost,
                CustomProxyPort = CustomProxyPort,
                DisclaimerAckDate = _disclaimerAckDate
            };
            await _settingsService.SaveSettingsAsync(settings);
        }
    }
}
