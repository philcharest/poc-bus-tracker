using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using BusTracker.Contracts;
using BusTracker.Ingestion;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("ServiceBus")
    ?? throw new InvalidOperationException("ConnectionStrings:ServiceBus is required.");
var useEmulator = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries)
    .Select(part => part.Split('=', 2, StringSplitOptions.TrimEntries))
    .Any(part => part.Length == 2 && part[0].Equals("UseDevelopmentEmulator", StringComparison.OrdinalIgnoreCase)
        && part[1].Equals("true", StringComparison.OrdinalIgnoreCase));
var administrationConnectionString = useEmulator
    ? builder.Configuration.GetConnectionString("ServiceBusAdministration")
        ?? throw new InvalidOperationException("ConnectionStrings:ServiceBusAdministration is required for the emulator.")
    : null;

builder.Services.AddControllers();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(builder.Configuration["DashboardOrigin"] ?? "http://localhost:4200").AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddScoped<ILocationHistory, LocationHistory>();
builder.Services.AddHostedService<LocationDispatcher>();
builder.Services.AddMassTransit(x =>
{
    x.UsingAzureServiceBus((context, cfg) =>
    {
        if (!useEmulator)
            cfg.Host(connectionString);
        else
        {
            cfg.Host(
                ServiceBusConnectionStringProperties.Parse(connectionString).Endpoint,
                new ServiceBusClient(connectionString),
                new ServiceBusAdministrationClient(administrationConnectionString!));
            cfg.Publish<IBusLocationUpdated>(topic => topic.DefaultMessageTimeToLive = TimeSpan.FromHours(1));
        }
        cfg.ConfigureEndpoints(context);
    });
});

var app = builder.Build();
app.UseCors();
app.MapControllers();
app.Run();
