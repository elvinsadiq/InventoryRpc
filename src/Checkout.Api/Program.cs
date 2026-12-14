using Checkout.Api.Clients;
using Checkout.Api.Configuration;
using Checkout.Api.Endpoints;
using Checkout.Api.Infrastructure;
using Inventory.Contracts.V1;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOptions<InventoryClientOptions>()
    .BindConfiguration(InventoryClientOptions.SectionName)
    .ValidateOnStart();

builder.Services.AddSingleton<IValidateOptions<InventoryClientOptions>, InventoryClientOptionsValidator>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GrpcRpcExceptionHandler>();

builder.Services
    .AddGrpcClient<InventoryService.InventoryServiceClient>((sp, options) =>
    {
        var cfg = sp.GetRequiredService<IOptions<InventoryClientOptions>>().Value;
        options.Address = new Uri(cfg.ServiceAddress);
    })
    .ConfigurePrimaryHttpMessageHandler(sp =>
    {
        var cfg = sp.GetRequiredService<IOptions<InventoryClientOptions>>().Value;
        return new SocketsHttpHandler
        {
            EnableMultipleHttp2Connections = true,
            ConnectTimeout = TimeSpan.FromMilliseconds(cfg.ConnectTimeoutMs)
        };
    });

builder.Services.AddScoped<IInventoryGateway, GrpcInventoryGateway>();

var app = builder.Build();

app.UseExceptionHandler();
app.MapCheckoutEndpoints();

app.Run();
