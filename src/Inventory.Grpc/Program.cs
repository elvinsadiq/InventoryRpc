using Inventory.Core.Abstractions;
using Inventory.Core.Domain;
using Inventory.Core.Services;
using Inventory.Grpc.Configuration;
using Inventory.Grpc.Infrastructure;
using Inventory.Grpc.Services;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOptions<InventoryOptions>()
    .BindConfiguration(InventoryOptions.SectionName)
    .ValidateOnStart();

builder.Services.AddSingleton<IValidateOptions<InventoryOptions>, InventoryOptionsValidator>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp =>
{
    var opts = sp.GetRequiredService<IOptions<InventoryOptions>>().Value;
    return new ReservationPolicy(
        TimeSpan.FromSeconds(opts.DefaultTtlSeconds),
        TimeSpan.FromSeconds(opts.MinTtlSeconds),
        TimeSpan.FromSeconds(opts.MaxTtlSeconds),
        opts.MaxQuantityPerReservation);
});
builder.Services.AddSingleton<IStockStore, InMemoryStockStore>();
builder.Services.AddSingleton<ReservationEngine>();
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<InventoryGrpcService>();

app.Run();

public partial class Program;
