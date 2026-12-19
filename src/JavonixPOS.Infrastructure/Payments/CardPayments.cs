using JavonixPOS.Infrastructure.Platform;
using Stripe;
using Stripe.Terminal;

namespace JavonixPOS.Infrastructure.Payments;

public sealed record CardRequest(decimal Amount, string Currency, string Description);

public sealed record CardResult(bool Approved, string Message, string Provider = "", string Reference = "",
    string Brand = "", string Last4 = "", string AuthCode = "")
{
    public static CardResult Declined(string message, string provider = "") => new(false, message, provider);
}

/// <summary>
/// A card processor the register drives directly. Card data never touches JavonixPOS: the reader talks to
/// the processor, so the store stays out of most PCI scope.
/// </summary>
public interface ICardProcessor
{
    string Name { get; }
    Task<CardResult> ChargeAsync(CardRequest request, IProgress<string> progress, CancellationToken ct);
    Task<CardResult> RefundAsync(string reference, decimal amount, CancellationToken ct);
}

public sealed record ReaderInfo(string Id, string Label, string DeviceType, string Status)
{
    public string Display => $"{(string.IsNullOrEmpty(Label) ? DeviceType : Label)} — {Status}";
}

/// <summary>
/// Stripe Terminal, server-driven: works with Stripe's smart readers (Reader S700, BBPOS WisePOS E…)
/// on the same internet connection. The register tells Stripe "collect $X on reader Y" and waits.
/// </summary>
public sealed class StripeTerminalProcessor(string secretKey, string readerId) : ICardProcessor
{
    public string Name => "Stripe";
    readonly StripeClient _client = new(secretKey);

    public static async Task<List<ReaderInfo>> ListReadersAsync(string secretKey, CancellationToken ct = default)
    {
        var svc = new ReaderService(new StripeClient(secretKey));
        var list = await svc.ListAsync(new ReaderListOptions { Limit = 50 }, cancellationToken: ct);
        return list.Data.Select(r => new ReaderInfo(r.Id, r.Label ?? "", r.DeviceType ?? "", r.Status ?? "")).ToList();
    }

    public async Task<CardResult> ChargeAsync(CardRequest request, IProgress<string> progress, CancellationToken ct)
    {
        var intents = new PaymentIntentService(_client);
        var readers = new ReaderService(_client);
        PaymentIntent? pi = null;
        try
        {
            progress.Report("Sending the amount to the card reader…");
            var create = new PaymentIntentCreateOptions
            {
                Amount = (long)Math.Round(request.Amount * 100m, MidpointRounding.AwayFromZero),
                Currency = request.Currency.ToLowerInvariant(),
                CaptureMethod = "automatic",
                Description = request.Description
            };
            // Stripe.net 50+ no longer exposes PaymentMethodTypes as a property; send the raw API parameter
            create.AddExtraParam("payment_method_types[0]", "card_present");
            pi = await intents.CreateAsync(create, cancellationToken: ct);

            await readers.ProcessPaymentIntentAsync(readerId, new ReaderProcessPaymentIntentOptions { PaymentIntent = pi.Id }, cancellationToken: ct);
            progress.Report("Ask the customer to tap, insert or swipe.");

            var started = DateTime.UtcNow;
            while (true)
            {
                await Task.Delay(1200, ct);
                pi = await intents.GetAsync(pi.Id, new PaymentIntentGetOptions { Expand = ["latest_charge"] }, cancellationToken: ct);
                if (pi.Status == "succeeded")
                {
                    var card = pi.LatestCharge?.PaymentMethodDetails?.CardPresent;
                    return new CardResult(true, "Approved", Name, pi.Id, Cap(card?.Brand), card?.Last4 ?? "", pi.LatestCharge?.AuthorizationCode ?? "");
                }
                var reader = await readers.GetAsync(readerId, cancellationToken: ct);
                if (reader.Action?.Status == "failed")
                    return CardResult.Declined(reader.Action.FailureMessage ?? "The card was declined.", Name);
                if (pi.Status == "requires_payment_method" && pi.LastPaymentError != null)
                    return CardResult.Declined(pi.LastPaymentError.Message ?? "The card was declined.", Name);
                if (DateTime.UtcNow - started > TimeSpan.FromMinutes(3))
                {
                    await SafeCancel(readers, intents, pi.Id);
                    return CardResult.Declined("The reader timed out. Try again.", Name);
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (pi != null) await SafeCancel(readers, intents, pi.Id);
            return CardResult.Declined("Canceled.", Name);
        }
        catch (StripeException e)
        {
            AppPaths.Log("Stripe: " + e.Message);
            if (pi != null) await SafeCancel(readers, intents, pi.Id);
            return CardResult.Declined(e.StripeError?.Message ?? e.Message, Name);
        }
        catch (HttpRequestException)
        {
            return CardResult.Declined("No internet connection to Stripe. Take cash or use another card reader.", Name);
        }
    }

    async Task SafeCancel(ReaderService readers, PaymentIntentService intents, string piId)
    {
        try { await readers.CancelActionAsync(readerId); } catch { }
        try { await intents.CancelAsync(piId); } catch { }
    }

    public async Task<CardResult> RefundAsync(string reference, decimal amount, CancellationToken ct)
    {
        try
        {
            var r = await new RefundService(_client).CreateAsync(new RefundCreateOptions
            {
                PaymentIntent = reference,
                Amount = (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero)
            }, cancellationToken: ct);
            return new CardResult(r.Status is "succeeded" or "pending", r.Status ?? "", Name, r.Id);
        }
        catch (StripeException e) { return CardResult.Declined(e.StripeError?.Message ?? e.Message, Name); }
    }

    static string Cap(string? s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s[1..];
}

/// <summary>
/// The store's own card machine (Square, Clover, a bank terminal, Tap to Pay on a phone…).
/// Two steps: JavonixPOS shows the amount, the cashier runs it on their reader, then confirms
/// "Approved" here (optionally typing the last 4 digits and approval code for the receipt).
/// </summary>
public sealed class ExternalReaderProcessor(string readerName) : ICardProcessor
{
    public string Name => readerName;

    public Task<CardResult> ChargeAsync(CardRequest request, IProgress<string> progress, CancellationToken ct) =>
        throw new NotSupportedException("The cashier confirms external card payments on screen.");

    public Task<CardResult> RefundAsync(string reference, decimal amount, CancellationToken ct) =>
        Task.FromResult(new CardResult(true, $"Refund {amount:C} on {readerName}, then tap Done.", Name));

    public CardResult Confirm(string last4, string authCode) =>
        new(true, "Approved", Name, "", "", new string(last4.Where(char.IsDigit).TakeLast(4).ToArray()), authCode.Trim());
}
