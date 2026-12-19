using JavonixPOS.Core.Models;
using JavonixPOS.Core.Pricing;

namespace JavonixPOS.Tests;

public class PricingEngineTests
{
    static CartLineInput Line(decimal price, decimal qty = 1, decimal tax = 8.25m, Guid? product = null, Guid? category = null) =>
        new() { UnitPrice = price, Quantity = qty, TaxRatePercent = tax, ProductId = product ?? Guid.NewGuid(), CategoryId = category };

    [Fact]
    public void Adds_tax_on_top()
    {
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(10m, 2)] });
        Assert.Equal(20m, r.Subtotal);
        Assert.Equal(1.65m, r.TaxTotal);
        Assert.Equal(21.65m, r.Total);
    }

    [Fact]
    public void Tax_inclusive_prices_keep_the_sticker_total()
    {
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(20m, 1, 10m)], PricesIncludeTax = true });
        Assert.Equal(20m, r.Total);
        Assert.Equal(1.82m, r.TaxTotal);
    }

    [Fact]
    public void Exempt_items_pay_no_tax()
    {
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(5m, 1, 0m)] });
        Assert.Equal(0m, r.TaxTotal);
        Assert.Equal(5m, r.Total);
    }

    [Fact]
    public void Promo_code_percent_off_order_is_spread_and_taxed_correctly()
    {
        var promo = new Promotion { Name = "10 off", Code = "SAVE10", Type = PromotionType.PercentOff, Scope = PromotionScope.WholeOrder, Value = 10 };
        var r = PricingEngine.Calculate(new PricingRequest
        {
            Lines = [Line(30m, 1, 0m), Line(70m, 1, 10m)],
            Promotions = [promo],
            PromoCode = "save10"
        });
        Assert.Equal(10m, r.DiscountTotal);
        Assert.Equal(6.30m, r.TaxTotal);          // 10% of (70 - 7)
        Assert.Equal(96.30m, r.Total);
        Assert.Same(promo, r.CodePromotion);
        Assert.Null(r.PromoCodeProblem);
    }

    [Fact]
    public void Unknown_code_is_reported()
    {
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(10m)], PromoCode = "NOPE" });
        Assert.NotNull(r.PromoCodeProblem);
        Assert.Equal(0m, r.DiscountTotal);
    }

    [Fact]
    public void Expired_promotion_does_not_apply()
    {
        var promo = new Promotion { Name = "Old", Type = PromotionType.AmountOff, Value = 5, EndsUtc = DateTime.UtcNow.AddDays(-1) };
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(10m)], Promotions = [promo] });
        Assert.Equal(0m, r.DiscountTotal);
    }

    [Fact]
    public void Buy_one_get_one_free_discounts_the_cheaper_units()
    {
        var cat = Guid.NewGuid();
        var bogo = new Promotion { Name = "BOGO", Type = PromotionType.BuyXGetY, Scope = PromotionScope.Category, CategoryId = cat, BuyQuantity = 1, GetQuantity = 1, Value = 100 };
        var r = PricingEngine.Calculate(new PricingRequest
        {
            Lines = [Line(40m, 1, 0m, category: cat), Line(25m, 1, 0m, category: cat)],
            Promotions = [bogo]
        });
        Assert.Equal(25m, r.DiscountTotal);
        Assert.Equal(40m, r.Total);
    }

    [Fact]
    public void Minimum_subtotal_is_enforced()
    {
        var promo = new Promotion { Name = "$10 off $100", Code = "BIG", Type = PromotionType.AmountOff, Value = 10, MinimumSubtotal = 100 };
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(50m, 1, 0m)], Promotions = [promo], PromoCode = "BIG" });
        Assert.Equal(0m, r.DiscountTotal);
        Assert.NotNull(r.PromoCodeProblem);
    }

    [Fact]
    public void Loyalty_reward_never_makes_the_total_negative()
    {
        var r = PricingEngine.Calculate(new PricingRequest { Lines = [Line(3m, 1, 0m)], LoyaltyRedemption = 5m });
        Assert.Equal(0m, r.Total);
    }

    [Fact]
    public void Points_are_whole_numbers()
    {
        Assert.Equal(12, PricingEngine.PointsEarned(12.99m, 1m));
        Assert.Equal(25, PricingEngine.PointsEarned(12.99m, 2m));
    }
}
