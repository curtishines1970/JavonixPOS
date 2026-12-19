using JavonixPOS.Core.Models;

namespace JavonixPOS.Core.Pricing;

/// <summary>A line in the cart before pricing.</summary>
public sealed class CartLineInput
{
    public Guid LineId { get; init; } = Guid.NewGuid();
    public Guid? ProductId { get; init; }
    public Guid? CategoryId { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal ModifiersTotal { get; init; }   // per unit
    public decimal Quantity { get; init; } = 1;
    public decimal TaxRatePercent { get; init; }
    public decimal ManualDiscount { get; init; }   // dollars off this line, entered by staff
}

public sealed class PricingRequest
{
    public required IReadOnlyList<CartLineInput> Lines { get; init; }
    public IReadOnlyList<Promotion> Promotions { get; init; } = [];
    public string? PromoCode { get; init; }
    public decimal OrderDiscountPercent { get; init; }   // manager discount on the whole order
    public decimal LoyaltyRedemption { get; init; }      // dollars
    public bool PricesIncludeTax { get; init; }
    public DateTime NowUtc { get; init; } = DateTime.UtcNow;
}

public sealed class PricedLine
{
    public Guid LineId { get; init; }
    public decimal Gross { get; init; }          // (price + modifiers) × qty
    public decimal Discount { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }           // what the customer pays for this line, tax included
    public string? PromotionName { get; set; }
}

public sealed class PricingResult
{
    public required IReadOnlyList<PricedLine> Lines { get; init; }
    public decimal Subtotal { get; init; }       // before discounts, before tax (or tax-inclusive gross when prices include tax)
    public decimal DiscountTotal { get; init; }
    public decimal TaxTotal { get; init; }
    public decimal Total { get; init; }
    public Promotion? CodePromotion { get; init; }
    public string? PromoCodeProblem { get; init; }
    public IReadOnlyList<Promotion> AppliedPromotions { get; init; } = [];
}

/// <summary>
/// Pure, testable pricing: item promotions (best one per line, no stacking), then order-level discounts
/// spread across lines in proportion to their value (so tax stays correct), then tax per line.
/// </summary>
public static class PricingEngine
{
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    public static PricingResult Calculate(PricingRequest req)
    {
        var lines = req.Lines.Select(l => new PricedLine
        {
            LineId = l.LineId,
            Gross = Round((l.UnitPrice + l.ModifiersTotal) * l.Quantity),
            Discount = Math.Min(Math.Max(0, l.ManualDiscount), Round((l.UnitPrice + l.ModifiersTotal) * l.Quantity))
        }).ToList();
        var applied = new List<Promotion>();

        // ---- which promotions are in play
        string? codeProblem = null;
        Promotion? codePromo = null;
        var code = (req.PromoCode ?? "").Trim();
        if (code.Length > 0)
        {
            codePromo = req.Promotions.FirstOrDefault(p => !p.IsDeleted && string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));
            if (codePromo == null) codeProblem = "That promo code wasn't found.";
            else if (!codePromo.IsAvailable(req.NowUtc)) { codeProblem = "That promo code isn't active right now."; codePromo = null; }
        }
        var candidates = req.Promotions.Where(p => p.Code.Length == 0 && p.IsAvailable(req.NowUtc)).ToList();
        if (codePromo != null) candidates.Add(codePromo);

        decimal grossTotal = lines.Sum(l => l.Gross);

        // ---- item-level promotions: best single promotion per line
        foreach (var promo in candidates.Where(p => p.Scope != PromotionScope.WholeOrder))
        {
            if (grossTotal < promo.MinimumSubtotal) continue;
            var eligible = req.Lines.Select((l, i) => (l, i))
                .Where(x => promo.Scope == PromotionScope.Product ? x.l.ProductId == promo.ProductId : x.l.CategoryId == promo.CategoryId)
                .ToList();
            if (eligible.Count == 0) continue;

            var perLine = new Dictionary<int, decimal>();
            if (promo.Type == PromotionType.BuyXGetY)
            {
                int buy = Math.Max(1, promo.BuyQuantity), get = Math.Max(1, promo.GetQuantity);
                // expand into units, cheapest units are the free/discounted ones
                var units = eligible.SelectMany(x => Enumerable.Repeat((x.i, price: x.l.UnitPrice + x.l.ModifiersTotal), (int)Math.Floor(x.l.Quantity)))
                                    .OrderBy(u => u.price).ToList();
                int discountedUnits = units.Count / (buy + get) * get;
                foreach (var u in units.Take(discountedUnits))
                    perLine[u.i] = perLine.GetValueOrDefault(u.i) + u.price * (promo.Value <= 0 ? 1 : promo.Value / 100m);
            }
            else
            {
                foreach (var (l, i) in eligible)
                {
                    var gross = lines[i].Gross;
                    perLine[i] = promo.Type == PromotionType.PercentOff
                        ? gross * promo.Value / 100m
                        : Math.Min(gross, promo.Value * l.Quantity);
                }
            }

            bool used = false;
            foreach (var (i, amount) in perLine)
            {
                var a = Round(amount);
                // keep whichever promotion is better for the customer on this line
                if (a > 0 && (lines[i].PromotionName == null || a > CurrentPromoDiscount(lines[i], req.Lines[i])))
                {
                    lines[i].Discount = Math.Min(lines[i].Gross, Round(Math.Max(0, req.Lines[i].ManualDiscount)) + a);
                    lines[i].PromotionName = promo.Name;
                    used = true;
                }
            }
            if (used) applied.Add(promo);
        }

        // ---- order-level discounts, spread across lines
        decimal netAfterItems = lines.Sum(l => l.Gross - l.Discount);
        decimal orderDiscount = 0;
        foreach (var promo in candidates.Where(p => p.Scope == PromotionScope.WholeOrder && p.Type != PromotionType.BuyXGetY))
        {
            if (grossTotal < promo.MinimumSubtotal) continue;
            var d = promo.Type == PromotionType.PercentOff ? netAfterItems * promo.Value / 100m : promo.Value;
            if (d > 0) { orderDiscount += d; applied.Add(promo); }
        }
        if (req.OrderDiscountPercent > 0) orderDiscount += netAfterItems * Math.Min(100, req.OrderDiscountPercent) / 100m;
        orderDiscount += Math.Max(0, req.LoyaltyRedemption);
        orderDiscount = Round(Math.Min(orderDiscount, netAfterItems));
        Spread(lines, orderDiscount);

        // ---- tax
        decimal taxTotal = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var net = lines[i].Gross - lines[i].Discount;
            var rate = req.Lines[i].TaxRatePercent / 100m;
            decimal tax = req.PricesIncludeTax ? Round(net - net / (1 + rate)) : Round(net * rate);
            lines[i].Tax = tax;
            lines[i].Total = req.PricesIncludeTax ? net : net + tax;
            taxTotal += tax;
        }

        var discountTotal = lines.Sum(l => l.Discount);
        var total = lines.Sum(l => l.Total);
        return new PricingResult
        {
            Lines = lines,
            Subtotal = grossTotal,
            DiscountTotal = discountTotal,
            TaxTotal = taxTotal,
            Total = total,
            CodePromotion = applied.Contains(codePromo!) ? codePromo : null,
            PromoCodeProblem = codeProblem ?? (codePromo != null && !applied.Contains(codePromo)
                ? (grossTotal < codePromo.MinimumSubtotal ? $"This code needs a {codePromo.MinimumSubtotal:C} minimum." : "No items in the cart qualify for this code.")
                : null),
            AppliedPromotions = applied
        };
    }

    static decimal CurrentPromoDiscount(PricedLine line, CartLineInput input) => line.Discount - Round(Math.Max(0, input.ManualDiscount));

    /// <summary>Spreads an order discount over lines by value; the rounding remainder goes on the largest line.</summary>
    static void Spread(List<PricedLine> lines, decimal amount)
    {
        if (amount <= 0) return;
        var basis = lines.Sum(l => l.Gross - l.Discount);
        if (basis <= 0) return;
        decimal given = 0;
        foreach (var l in lines)
        {
            var share = Round(amount * (l.Gross - l.Discount) / basis);
            l.Discount += share;
            given += share;
        }
        var largest = lines.OrderByDescending(l => l.Gross - l.Discount).First();
        largest.Discount += amount - given;
    }

    /// <summary>Loyalty points earned on what the customer actually paid (before tax).</summary>
    public static int PointsEarned(decimal netBeforeTax, decimal pointsPerDollar) =>
        (int)Math.Floor(Math.Max(0, netBeforeTax) * pointsPerDollar);
}
