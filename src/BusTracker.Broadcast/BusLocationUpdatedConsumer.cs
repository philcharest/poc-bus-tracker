using BusTracker.Contracts;
using MassTransit;
using Microsoft.AspNetCore.SignalR;

namespace BusTracker.Broadcast;

public sealed class BusLocationUpdatedConsumer(IHubContext<LocationsHub> hub) : IConsumer<IBusLocationUpdated>
{
    public Task Consume(ConsumeContext<IBusLocationUpdated> context)
    {
        var location = context.Message;
        return hub.Clients.All.SendAsync("BusLocationUpdated", new
        {
            location.BusId,
            location.Latitude,
            location.Longitude,
            location.Accuracy,
            location.Altitude,
            location.Velocity,
            location.Battery,
            location.Timestamp,
            location.Course
        }, context.CancellationToken);
    }
}
