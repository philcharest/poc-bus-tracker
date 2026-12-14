using Azure.Messaging.ServiceBus;
using Azure.Messaging.ServiceBus.Administration;
using BusTracker.Broadcast;
using BusTracker.Contracts;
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
var dashboardOrigin = builder.Configuration["DashboardOrigin"] ?? "http://localhost:4200";

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(dashboardOrigin).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddSignalR();
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<BusLocationUpdatedConsumer>();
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
        cfg.ReceiveEndpoint("bus-location-broadcast", endpoint =>
        {
            if (useEmulator)
            {
                endpoint.DefaultMessageTimeToLive = TimeSpan.FromHours(1);
                endpoint.ConfigureConsumeTopology = false;
                endpoint.Subscribe<IBusLocationUpdated>("bus-location-broadcast",
                    subscription => subscription.DefaultMessageTimeToLive = TimeSpan.FromHours(1));
            }
            endpoint.ConfigureConsumer<BusLocationUpdatedConsumer>(context);
        });
    });
});

var app = builder.Build();
app.UseCors();
app.MapHub<LocationsHub>("/hubs/locations");
app.Run();
