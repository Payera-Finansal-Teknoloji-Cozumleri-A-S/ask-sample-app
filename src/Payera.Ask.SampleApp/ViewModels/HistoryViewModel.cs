// ---------------------------------------------------------------------------------
//  Payera ASK Örnek Harici Satış Uygulaması · Sürüm 1.0.4
//  PAYERA FİNANSAL TEKNOLOJİ ÇÖZÜMLERİ A.Ş. ürünüdür. Bu bir örnek uygulamadır.
// ---------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Payera.Ask.Client;

namespace Payera.Ask.SampleApp.ViewModels;

/// <summary>Son işlemler: bu oturumda alınan sonuçlar. Satırdan iptal, iade ya da sorgu başlatılır.</summary>
public sealed partial class HistoryViewModel : ViewModelBase
{
    private readonly PaymentViewModel _payment;

    public HistoryViewModel(PaymentViewModel payment)
    {
        _payment = payment;
        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    public ObservableCollection<HistoryItem> Items { get; } = [];

    public bool IsEmpty => Items.Count == 0;

    /// <summary>Yeni sonucu en üste ekler. Aynı referans zaten listedeyse (ör. sorgu sonucu) günceller.</summary>
    public void Add(PaymentResult result)
    {
        var item = new HistoryItem(result, _payment);
        var existing = Items.FirstOrDefault(i => i.Result.Reference == result.Reference);
        if (existing is null)
        {
            Items.Insert(0, item);
        }
        else
        {
            Items[Items.IndexOf(existing)] = item;
        }
    }

    [RelayCommand]
    private void Clear() => Items.Clear();
}

/// <summary>Son işlemler tablosunda bir satır.</summary>
public sealed partial class HistoryItem(PaymentResult result, PaymentViewModel payment)
{
    public PaymentResult Result { get; } = result;

    public string Time => Result.CompletedAt?.LocalDateTime.ToString("HH:mm:ss") ?? "";
    public string Operation => Result.Title();
    public string Amount => Result.Amount.ToString();
    public string Status => Result.Status.Title();
    public string AuthCode => Result.AuthCode ?? "-";
    public string Reference => Result.Reference ?? "-";
    public bool IsOk => Result.Status.Tone() == Tone.Ok;
    public bool IsWarn => Result.Status.Tone() == Tone.Warn;
    public bool IsBad => Result.Status.Tone() == Tone.Bad;

    /// <summary>Gün sonu alınmamış onaylı satış, iade ve ön provizyon iptal edilebilir.</summary>
    public bool CanVoid => Result.IsApproved && Result.Operation is PaymentOperation.Sale or PaymentOperation.Refund
        or PaymentOperation.PreAuth or PaymentOperation.PreAuthClose;

    /// <summary>Onaylı satış ve kapanmış ön provizyon iade edilebilir.</summary>
    public bool CanRefund => Result.IsApproved && Result.Operation is PaymentOperation.Sale or PaymentOperation.PreAuthClose;

    /// <summary>Onaylı ön provizyon kapatılabilir.</summary>
    public bool CanClose => Result is { Operation: PaymentOperation.PreAuth, IsApproved: true };

    [RelayCommand]
    private void Close() => payment.PrepareClose(Result);

    [RelayCommand]
    private void Void() => payment.PrepareVoid(Result);

    [RelayCommand]
    private void Refund() => payment.PrepareRefund(Result);

    [RelayCommand]
    private void Query() => payment.PrepareQuery(Result.Reference ?? "");
}
