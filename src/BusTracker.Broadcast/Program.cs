using BusTracker.Broadcast;
using MassTransit;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("ServiceBus")
    ?? throw new InvalidOperationException("ConnectionStrings:ServiceBus is required.");
var dashboardOrigin = builder.Configuration["DashboardOrigin"] ?? "http://localhost:4200";

builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(dashboardOrigin).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddSignalR();
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<BusLocationUpdatedConsumer>();
    x.UsingAzureServiceBus((context, cfg) =>
    {
        cfg.Host(connectionString);
        cfg.ReceiveEndpoint("bus-location-broadcast", endpoint =>
            endpoint.ConfigureConsumer<BusLocationUpdatedConsumer>(context));
    });
});

var app = builder.Build();
app.UseCors();
app.MapHub<LocationsHub>("/hubs/locations");
app.Run();
