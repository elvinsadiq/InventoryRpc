using Microsoft.Extensions.Options;

namespace Inventory.Grpc.Configuration;

public sealed class InventoryOptions
{
    public const string SectionName = "Inventory";

    public int DefaultTtlSeconds { get; set; } = 300;
    public int MinTtlSeconds { get; set; } = 5;
    public int MaxTtlSeconds { get; set; } = 3600;
    public int MaxQuantityPerReservation { get; set; } = 1000;
    public int ReaperIntervalSeconds { get; set; } = 5;
    public Dictionary<string, int> SeedStock { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class InventoryOptionsValidator : IValidateOptions<InventoryOptions>
{
    public ValidateOptionsResult Validate(string? name, InventoryOptions options)
    {
        if (options.MinTtlSeconds <= 0)
        {
            return ValidateOptionsResult.Fail("Inventory:MinTtlSeconds must be greater than zero.");
        }

        if (options.ReaperIntervalSeconds <= 0)
        {
            return ValidateOptionsResult.Fail("Inventory:ReaperIntervalSeconds must be greater than zero.");
        }

        if (options.DefaultTtlSeconds < options.MinTtlSeconds)
        {
            return ValidateOptionsResult.Fail("Inventory:DefaultTtlSeconds must be >= MinTtlSeconds.");
        }

        if (options.MaxTtlSeconds < options.DefaultTtlSeconds)
        {
            return ValidateOptionsResult.Fail("Inventory:MaxTtlSeconds must be >= DefaultTtlSeconds.");
        }

        if (options.MaxQuantityPerReservation <= 0)
        {
            return ValidateOptionsResult.Fail("Inventory:MaxQuantityPerReservation must be greater than zero.");
        }

        foreach (var (sku, quantity) in options.SeedStock)
        {
            if (string.IsNullOrWhiteSpace(sku))
            {
                return ValidateOptionsResult.Fail("Inventory:SeedStock contains an empty SKU key.");
            }

            if (quantity < 0)
            {
                return ValidateOptionsResult.Fail($"Inventory:SeedStock quantity for '{sku}' cannot be negative.");
            }
        }

        return ValidateOptionsResult.Success;
    }
}
