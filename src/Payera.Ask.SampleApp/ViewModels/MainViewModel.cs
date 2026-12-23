// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using Payera.Ask.Client;
using Payera.Ask.SampleApp.Services;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>Ana pencere. Paneller tek bir <see cref="DeviceSession"/>'ı paylaşır; burada birbirine bağlanır.</summary>
public sealed class MainViewModel : ViewModelBase
{
    public MainViewModel(DeviceSession session, SettingsStore settings, IDesktopShell shell, LicenseKeyStore? licenseKeys = null)
    {
        Session = session;
        Connection = new ConnectionViewModel(session, settings, licenseKeys ?? new LicenseKeyStore());
        Screen = new ScreenViewModel(session, shell);
        Payment = new PaymentViewModel(session, Screen);
        TerminalOps = new TerminalOpsViewModel(session, Screen);
        History = new HistoryViewModel(Payment);
        WireLog = new WireLogViewModel(shell, () => session.Device?.DeviceSerial);
        Update = UpdateViewModel.Create(shell, session);

        Payment.Completed += History.Add;
        // Terminal ekranı cihazın durumunu sol paneldeki son okumadan alır.
        Connection.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ConnectionViewModel.Status))
            {
                Screen.DeviceStatus = Connection.Status;
            }
        };
        session.MessageLogged += WireLog.Add;
    }

    public DeviceSession Session { get; }

    // --- Ürün kimliği: Directory.Build.props'tan gelir (ProductInfo) ---

    public string WindowTitle => $"Payera ASK Örnek Uygulama {ProductInfo.Version}";
    public string VersionText => $"Sürüm {ProductInfo.Version}";
    public string CompanyText => $"{ProductInfo.Company} ürünüdür. Örnek uygulamadır.";

    public ConnectionViewModel Connection { get; }
    public ScreenViewModel Screen { get; }
    public TerminalOpsViewModel TerminalOps { get; }
    public PaymentViewModel Payment { get; }
    public HistoryViewModel History { get; }
    public WireLogViewModel WireLog { get; }

    /// <summary>Yeni sürüm denetimi: açılışta GitHub'daki son sürüme bakar, yenisi varsa güncellemeyi sorar.</summary>
    public UpdateViewModel Update { get; }
}
