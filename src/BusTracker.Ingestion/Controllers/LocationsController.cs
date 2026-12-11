using BusTracker.Contracts;
using MassTransit;
using Microsoft.AspNetCore.Mvc;

namespace BusTracker.Ingestion.Controllers;

[ApiController]
[Route("api/locations")]
public sealed class LocationsController(IPublishEndpoint publishEndpoint) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(OwnTracksLocation location, CancellationToken cancellationToken)
    {
        await publishEndpoint.Publish<IBusLocationUpdated>(new
        {
            BusId = location.Tid!,
            Latitude = location.Latitude!.Value,
            Longitude = location.Longitude!.Value,
            location.Accuracy,
            location.Altitude,
            location.Velocity,
            location.Battery,
            Timestamp = location.Timestamp!.Value,
            location.Course
        }, cancellationToken);

        return Ok(Array.Empty<object>());
    }
}
