using Microsoft.Extensions.Options;

namespace Checkout.Api.Configuration;

public sealed class InventoryClientOptions
{
    public const string SectionName = "InventoryGrpc";

    public string ServiceAddress { get; set; } = "http://localhost:5051";
    public int RequestDeadlineMs { get; set; } = 1500;
    public int ConnectTimeoutMs { get; set; } = 2000;
}

public sealed class InventoryClientOptionsValidator : IValidateOptions<InventoryClientOptions>
{
    public ValidateOptionsResult Validate(string? name, InventoryClientOptions options)
    {
        if (!Uri.TryCreate(options.ServiceAddress, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return ValidateOptionsResult.Fail("InventoryGrpc:ServiceAddress must be a valid HTTP/HTTPS URI.");
        }

        if (options.RequestDeadlineMs is < 50 or > 30000)
        {
            return ValidateOptionsResult.Fail("InventoryGrpc:RequestDeadlineMs must be between 50 and 30000 ms.");
        }

        if (options.ConnectTimeoutMs is < 100 or > 30000)
        {
            return ValidateOptionsResult.Fail("InventoryGrpc:ConnectTimeoutMs must be between 100 and 30000 ms.");
        }

        return ValidateOptionsResult.Success;
    }
}
