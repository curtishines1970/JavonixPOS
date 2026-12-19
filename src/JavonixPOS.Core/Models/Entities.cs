namespace JavonixPOS.Core.Models;

/// <summary>
/// Everything the main register shares with the other registers implements this.
/// Version is assigned by the main register (a store-wide counter) and is how the other
/// registers ask "what changed since I last looked?". 0 means "changed here, not yet on the main register".
/// </summary>
public interface ISyncEntity
{
    Guid Id { get; set; }
    long Version { get; set; }
    DateTime UpdatedUtc { get; set; }
    bool IsDeleted { get; set; }
}

public abstract class SyncEntity : ISyncEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Version { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}

public enum BusinessType { RetailStore, FireworksStand, FoodTruck, Restaurant, PopUpOrMarket, Other }
public enum ThemeMode { Light, Dark }
public enum TaxMode { StoreDefault, Exempt, SpecificRate }
public enum EmployeeRole { Cashier = 0, Manager = 1, Owner = 2 }
public enum PromotionType { PercentOff, AmountOff, BuyXGetY }
public enum PromotionScope { WholeOrder, Category, Product }
public enum SaleStatus { Completed, Voided, Refunded }
public enum PaymentMethod { Cash, Card, ExternalCard, Other }

/// <summary>One row (the store). Everything a shop owner can change without a developer.</summary>
public class StoreProfile : SyncEntity
{
    public static readonly Guid SingletonId = new("00000000-0000-0000-0000-000000000001");

    public string BusinessName { get; set; } = "My Store";
    public BusinessType BusinessType { get; set; } = BusinessType.RetailStore;
    public string AddressLine { get; set; } = "";
    public string CityStateZip { get; set; } = "";
    public string Phone { get; set; } = "";
    public string State { get; set; } = "";
    public string CurrencyCode { get; set; } = "USD";

    // Look & feel
    public byte[]? LogoPng { get; set; }
    public string PrimaryColor { get; set; } = "#1F4D3A";
    public string AccentColor { get; set; } = "#E8A33D";
    public ThemeMode Theme { get; set; } = ThemeMode.Light;
    public int TileSize { get; set; } = 140;          // product button size on the sell screen
    public bool ShowProductColors { get; set; } = true;
    public bool ShowStockOnTiles { get; set; } = true;

    // Receipt
    public string ReceiptHeader { get; set; } = "";
    public string ReceiptFooter { get; set; } = "Thank you for your business!";
    public bool PrintLogoOnReceipt { get; set; } = true;
    public bool AskBeforePrinting { get; set; } = true;

    // Selling rules
    public bool PricesIncludeTax { get; set; }
    public bool TipsEnabled { get; set; }
    public string TipPercents { get; set; } = "15,18,20";
    public bool AllowNegativeStock { get; set; } = true;
    public bool RequireCustomerForLoyalty { get; set; }

    // Loyalty program
    public bool LoyaltyEnabled { get; set; } = true;
    public decimal PointsPerDollar { get; set; } = 1m;
    public int RewardThresholdPoints { get; set; } = 100;
    public decimal RewardValue { get; set; } = 5m;
}

public class TaxRate : SyncEntity
{
    public string Name { get; set; } = "Sales tax";
    public decimal RatePercent { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Category : SyncEntity
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#3B6E8F";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Product : SyncEntity
{
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Barcode { get; set; } = "";
    public Guid? CategoryId { get; set; }
    public decimal Price { get; set; }
    public decimal Cost { get; set; }
    public TaxMode TaxMode { get; set; } = TaxMode.StoreDefault;
    public Guid? TaxRateId { get; set; }
    public bool TrackInventory { get; set; } = true;
    public decimal QuantityOnHand { get; set; }
    public decimal ReorderLevel { get; set; }
    public string Color { get; set; } = "";
    public byte[]? ImagePng { get; set; }
    public bool IsActive { get; set; } = true;
    public bool OpenPrice { get; set; }          // price typed in at the register (e.g. "Custom item")
    public int MinimumAge { get; set; }          // 0 = no ID check; fireworks, alcohol, tobacco…
    public bool ShowOnSellScreen { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>Add-ons such as "Extra cheese +$1.00" or "No onions".</summary>
public class ProductModifier : SyncEntity
{
    public Guid ProductId { get; set; }
    public string Name { get; set; } = "";
    public decimal PriceDelta { get; set; }
    public int SortOrder { get; set; }
}

public class Customer : SyncEntity
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public int Points { get; set; }
    public decimal LifetimeSpend { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string Notes { get; set; } = "";
}

public class Promotion : SyncEntity
{
    public string Name { get; set; } = "";
    /// <summary>Empty = applies automatically; otherwise the customer must give this code.</summary>
    public string Code { get; set; } = "";
    public PromotionType Type { get; set; } = PromotionType.PercentOff;
    public PromotionScope Scope { get; set; } = PromotionScope.WholeOrder;
    public Guid? CategoryId { get; set; }
    public Guid? ProductId { get; set; }
    /// <summary>Percent (10 = 10%) or dollar amount. For Buy X Get Y it is the percent off the "get" items (100 = free).</summary>
    public decimal Value { get; set; }
    public int BuyQuantity { get; set; } = 1;
    public int GetQuantity { get; set; } = 1;
    public decimal MinimumSubtotal { get; set; }
    public DateTime? StartsUtc { get; set; }
    public DateTime? EndsUtc { get; set; }
    public int? MaxUses { get; set; }
    public int Uses { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsAvailable(DateTime nowUtc) =>
        IsActive && !IsDeleted
        && (StartsUtc == null || StartsUtc <= nowUtc)
        && (EndsUtc == null || EndsUtc >= nowUtc)
        && (MaxUses == null || Uses < MaxUses);
}

public class Employee : SyncEntity
{
    public string Name { get; set; } = "";
    public string PinHash { get; set; } = "";
    public EmployeeRole Role { get; set; } = EmployeeRole.Cashier;
    public bool IsActive { get; set; } = true;
}

/// <summary>A register. Its token lets it talk to the main register.</summary>
public class Station : SyncEntity
{
    public string Name { get; set; } = "";
    public string Code { get; set; } = "A";          // prefix on receipt numbers: A-00042
    public string MachineId { get; set; } = "";
    public bool IsMain { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime? LastSeenUtc { get; set; }
    public string LastAddress { get; set; } = "";
}

public class Sale
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public Guid StationId { get; set; }
    public Guid? EmployeeId { get; set; }
    public string EmployeeName { get; set; } = "";
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Tip { get; set; }
    public decimal Total { get; set; }
    public SaleStatus Status { get; set; } = SaleStatus.Completed;
    public string PromoCode { get; set; } = "";
    public int PointsEarned { get; set; }
    public int PointsRedeemed { get; set; }
    public string Note { get; set; } = "";
    public DateTime? SyncedUtc { get; set; }
    public List<SaleLine> Lines { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();

    public DateTime CreatedLocal => CreatedUtc.ToLocalTime();   // not stored (no setter)
}

public class SaleLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleId { get; set; }
    public Guid? ProductId { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string ModifiersText { get; set; } = "";
    public decimal ModifiersTotal { get; set; }
    public decimal Discount { get; set; }
    public decimal TaxRatePercent { get; set; }
    public decimal Tax { get; set; }
    public decimal LineTotal { get; set; }
    public string Note { get; set; } = "";
}

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SaleId { get; set; }
    public PaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public string Provider { get; set; } = "";
    public string Reference { get; set; } = "";
    public string CardBrand { get; set; } = "";
    public string Last4 { get; set; } = "";
    public string AuthCode { get; set; } = "";
}

public class InventoryAdjustment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public decimal Delta { get; set; }
    public string Reason { get; set; } = "";
    public Guid StationId { get; set; }
    public string EmployeeName { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SyncedUtc { get; set; }
}

/// <summary>A cash drawer session (open with a float, close with a count).</summary>
public class Shift
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StationId { get; set; }
    public string OpenedBy { get; set; } = "";
    public DateTime OpenedUtc { get; set; } = DateTime.UtcNow;
    public decimal OpeningCash { get; set; }
    public DateTime? ClosedUtc { get; set; }
    public string ClosedBy { get; set; } = "";
    public decimal? CountedCash { get; set; }
    public decimal ExpectedCash { get; set; }
}

/// <summary>Work waiting to be sent to the main register (sales, edits, stock counts made while it was unreachable).</summary>
public class OutboxItem
{
    public long Id { get; set; }
    public string Kind { get; set; } = "";       // sale | upsert | adjust | refund
    public string TypeName { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public int Attempts { get; set; }
    public string LastError { get; set; } = "";
}

/// <summary>Key/value bookkeeping (store-wide version counter, last pulled version, receipt counter…).</summary>
public class SyncState
{
    public string Key { get; set; } = "";
    public long Value { get; set; }
}
