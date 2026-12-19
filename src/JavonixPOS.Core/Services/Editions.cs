namespace JavonixPOS.Core.Services;

/// <summary>What each license edition unlocks. Trials get everything so people can try the whole product.</summary>
public sealed record EditionLimits(string Edition, string DisplayName, int MaxRegisters, bool Networking, bool Loyalty, bool PromoCodes, bool CustomerDisplay)
{
    public static EditionLimits For(string? edition) => (edition ?? "").ToLowerInvariant() switch
    {
        "trial" => new("Trial", "Free trial", 10, true, true, true, true),
        "standard" => new("Standard", "Starter", 1, false, true, true, true),
        "professional" => new("Professional", "Pro", 3, true, true, true, true),
        "enterprise" => new("Enterprise", "Business", 10, true, true, true, true),
        _ => new("None", "Unlicensed", 0, false, false, false, false)
    };
}
