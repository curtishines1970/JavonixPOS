using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JavonixPOS.App.Services;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Payments;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App.ViewModels;

public sealed partial class TipOption : ObservableObject
{
    public required string Label { get; init; }
    public decimal Percent { get; init; }
    public bool IsCustom { get; init; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(AmountText))] private decimal _amount;
    public string AmountText => IsCustom && Amount == 0 ? "Enter amount" : Amount.ToString("C");
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Taking payment: cash with change, card (Stripe reader or the store's own reader), other, or a mix.</summary>
public sealed partial class TenderViewModel : ViewModelBase
{
    readonly SellViewModel _sell;
    readonly decimal _baseTotal;
    CancellationTokenSource? _cardCts;

    public ObservableCollection<Payment> Payments { get; } = new();
    public ObservableCollection<TipOption> Tips { get; } = new();
    public ObservableCollection<decimal> QuickCash { get; } = new();

    [ObservableProperty] private string _method = "cash";
    [ObservableProperty] private decimal _tip;
    [ObservableProperty] private string _cashEntry = "";
    [ObservableProperty] private bool _cardBusy;
    [ObservableProperty] private string _cardStatus = "";
    [ObservableProperty] private bool _cardError;
    [ObservableProperty] private string _last4 = "";
    [ObservableProperty] private string _authCode = "";
    [ObservableProperty] private string _otherLabel = "Check";
    [ObservableProperty] private bool _completing;

    public TenderViewModel(SellViewModel sell, decimal total)
    {
        _sell = sell;
        _baseTotal = total;
        var store = AppServices.Store;
        if (store.TipsEnabled)
        {
            Tips.Add(new TipOption { Label = "No tip", IsSelected = true });
            foreach (var part in store.TipPercents.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (decimal.TryParse(part, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                    Tips.Add(new TipOption { Label = $"{pct:0.#}%", Percent = pct, Amount = Math.Round(total * pct / 100m, 2) });
            Tips.Add(new TipOption { Label = "Custom", IsCustom = true });
        }
        BuildQuickCash();
    }

    public decimal AmountDue => _baseTotal + Tip;
    public decimal Paid => Payments.Sum(p => p.Amount);
    public decimal Remaining => Math.Max(0, AmountDue - Paid);
    public bool HasTips => Tips.Count > 0;
    public bool HasPayments => Payments.Count > 0;
    public bool CanCancel => !Payments.Any(p => p.Method is PaymentMethod.Card or PaymentMethod.ExternalCard) && !CardBusy;
    public string CashDisplay => CashEntry.Length == 0 ? Remaining.ToString("C") : (Cents(CashEntry) / 100m).ToString("C");
    public decimal CashTendered => CashEntry.Length == 0 ? Remaining : Cents(CashEntry) / 100m;
    public string ChangePreview => CashTendered > Remaining ? $"Change {CashTendered - Remaining:C}" : CashTendered < Remaining ? $"Partial — {Remaining - CashTendered:C} left after" : "Exact";

    public bool IsCash => Method == "cash";
    public bool IsCard => Method == "card";
    public bool IsOther => Method == "other";
    public bool UsesStripe => AppServices.Station.Card == CardProvider.StripeTerminal;
    public bool UsesExternal => AppServices.Station.Card != CardProvider.StripeTerminal;
    public string ReaderName => AppServices.Station.Card == CardProvider.StripeTerminal
        ? (AppServices.Station.StripeReaderLabel.Length > 0 ? AppServices.Station.StripeReaderLabel : "Stripe reader")
        : AppServices.Station.ExternalReaderName;
    public string ExternalInstructions => $"Enter {Remaining:C} on your {ReaderName}. When it says approved, tap Approved.";
    public bool AskForLast4 => AppServices.Station.AskForLast4;

    static long Cents(string s) => long.TryParse(s, out var v) ? v : 0;

    void Refresh()
    {
        foreach (var p in new[] { nameof(AmountDue), nameof(Paid), nameof(Remaining), nameof(HasPayments), nameof(CanCancel), nameof(CashDisplay),
                     nameof(CashTendered), nameof(ChangePreview), nameof(ExternalInstructions) })
            OnPropertyChanged(p);
        BuildQuickCash();
        CustomerDisplay.ShowTotal(Remaining);
    }

    void BuildQuickCash()
    {
        QuickCash.Clear();
        var r = Remaining;
        if (r <= 0) return;
        var set = new SortedSet<decimal> { Math.Ceiling(r), Math.Ceiling(r / 5) * 5, Math.Ceiling(r / 10) * 10, Math.Ceiling(r / 20) * 20, 50, 100 };
        foreach (var v in set.Where(v => v >= r).Take(5)) QuickCash.Add(v);
    }

    partial void OnMethodChanged(string value) { OnPropertyChanged(nameof(IsCash)); OnPropertyChanged(nameof(IsCard)); OnPropertyChanged(nameof(IsOther)); CardStatus = ""; CardError = false; }
    partial void OnTipChanged(decimal value) => Refresh();
    partial void OnCashEntryChanged(string value) { OnPropertyChanged(nameof(CashDisplay)); OnPropertyChanged(nameof(CashTendered)); OnPropertyChanged(nameof(ChangePreview)); }
    partial void OnCardBusyChanged(bool value) => OnPropertyChanged(nameof(CanCancel));

    [RelayCommand] void SetMethod(string m) => Method = m;

    [RelayCommand]
    void PickTip(TipOption t)
    {
        if (t.IsCustom)
        {
            CustomTipEntry = t.Amount > 0 ? ((long)(t.Amount * 100)).ToString() : "";
            IsCustomTipOpen = true;
            return;
        }
        foreach (var x in Tips) x.IsSelected = x == t;
        Tip = t.Amount;
    }

    // ------------------------------------------------------------------ custom tip
    [ObservableProperty] private bool _isCustomTipOpen;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CustomTipDisplay), nameof(CustomTipHint))] private string _customTipEntry = "";
    decimal CustomTipValue => Cents(CustomTipEntry) / 100m;
    public string CustomTipDisplay => CustomTipValue.ToString("C");
    public string CustomTipHint => _baseTotal <= 0 || CustomTipValue <= 0 ? "Or tap a quick amount."
        : CustomTipValue > _baseTotal ? $"That's more than the sale ({_baseTotal:C}) — double-check with the customer."
        : $"About {CustomTipValue / _baseTotal * 100m:0}% of {_baseTotal:C}.";

    [RelayCommand]
    void CustomTipKey(string k)
    {
        if (k == "back") { if (CustomTipEntry.Length > 0) CustomTipEntry = CustomTipEntry[..^1]; }
        else if (k == "00") { if (CustomTipEntry.Length is > 0 and < 6) CustomTipEntry += "00"; }
        else if (CustomTipEntry.Length < 7) CustomTipEntry = (CustomTipEntry + k).TrimStart('0');
    }

    [RelayCommand] void CustomTipQuick(string dollars) => CustomTipEntry = (decimal.Parse(dollars, System.Globalization.CultureInfo.InvariantCulture) * 100).ToString("0");

    [RelayCommand]
    void CustomTipOk()
    {
        var custom = Tips.FirstOrDefault(t => t.IsCustom);
        if (custom == null) { IsCustomTipOpen = false; return; }
        custom.Amount = CustomTipValue;
        foreach (var x in Tips) x.IsSelected = CustomTipValue > 0 ? x == custom : x.Label == "No tip";
        Tip = CustomTipValue;
        IsCustomTipOpen = false;
    }

    [RelayCommand] void CustomTipCancel() => IsCustomTipOpen = false;

    // ------------------------------------------------------------------ cash
    [RelayCommand]
    void CashKey(string k)
    {
        if (k == "back") { if (CashEntry.Length > 0) CashEntry = CashEntry[..^1]; }
        else if (k == "clear") CashEntry = "";
        else if (k == "00") { if (CashEntry.Length is > 0 and < 7) CashEntry += "00"; }
        else if (CashEntry.Length < 8) CashEntry += k;
    }

    [RelayCommand]
    async Task QuickAsync(decimal amount)
    {
        CashEntry = ((long)(amount * 100)).ToString();
        await TakeCashAsync();
    }

    [RelayCommand]
    async Task TakeCashAsync()
    {
        var tendered = CashTendered;
        if (tendered <= 0) return;
        var remaining = Remaining;
        var applied = Math.Min(tendered, remaining);
        Payments.Add(new Payment { Method = PaymentMethod.Cash, Amount = applied, Tendered = tendered, Change = Math.Max(0, tendered - remaining), Provider = "Cash" });
        CashEntry = "";
        Refresh();
        await FinishIfPaidAsync();
    }

    // ------------------------------------------------------------------ card
    [RelayCommand]
    async Task ChargeCardAsync()
    {
        var st = AppServices.Station;
        var key = SecretProtector.Unprotect(st.StripeSecretKey);
        if (key.Length == 0 || st.StripeReaderId.Length == 0) { CardError = true; CardStatus = "Stripe isn't set up on this register (Back office → Hardware → Card payments)."; return; }

        CardBusy = true; CardError = false;
        _cardCts = new CancellationTokenSource();
        var processor = new StripeTerminalProcessor(key, st.StripeReaderId);
        var amount = Remaining;
        var result = await processor.ChargeAsync(new CardRequest(amount, AppServices.Store.CurrencyCode, $"{AppServices.Store.BusinessName} sale"),
            new Progress<string>(m => CardStatus = m), _cardCts.Token);
        CardBusy = false;

        if (!result.Approved) { CardError = true; CardStatus = result.Message; return; }
        Payments.Add(new Payment { Method = PaymentMethod.Card, Amount = amount, Provider = "Stripe", Reference = result.Reference, CardBrand = result.Brand, Last4 = result.Last4, AuthCode = result.AuthCode });
        CardStatus = "Approved";
        Refresh();
        await FinishIfPaidAsync();
    }

    [RelayCommand] void CancelCard() => _cardCts?.Cancel();

    /// <summary>Second step of "your own card reader": the cashier confirms the reader approved it.</summary>
    [RelayCommand]
    async Task ExternalApprovedAsync()
    {
        var r = new ExternalReaderProcessor(ReaderName).Confirm(Last4, AuthCode);
        Payments.Add(new Payment { Method = PaymentMethod.ExternalCard, Amount = Remaining, Provider = ReaderName, Last4 = r.Last4, AuthCode = r.AuthCode });
        Last4 = ""; AuthCode = "";
        Refresh();
        await FinishIfPaidAsync();
    }

    [RelayCommand]
    void ExternalDeclined()
    {
        CardError = true;
        CardStatus = "Declined on the reader. Try another card or take cash.";
    }

    // ------------------------------------------------------------------ other
    [RelayCommand]
    async Task TakeOtherAsync()
    {
        Payments.Add(new Payment { Method = PaymentMethod.Other, Amount = Remaining, Provider = OtherLabel.Trim().Length > 0 ? OtherLabel.Trim() : "Other" });
        Refresh();
        await FinishIfPaidAsync();
    }

    [RelayCommand] void PickOther(string label) => OtherLabel = label;

    [RelayCommand]
    void RemovePayment(Payment p)
    {
        if (p.Method is PaymentMethod.Card) { _sell.Shell.ShowToast("Card payments can't be removed here. Refund it after the sale if needed.", true); return; }
        Payments.Remove(p);
        Refresh();
    }

    async Task FinishIfPaidAsync()
    {
        if (Remaining > 0 || Completing) return;
        Completing = true;
        await _sell.CompleteSaleAsync(Payments.ToList(), Tip);
        Completing = false;
    }

    [RelayCommand]
    void Cancel()
    {
        if (!CanCancel) return;
        _sell.CancelTender();
    }
}
