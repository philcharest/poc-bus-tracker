using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace BusTracker.Ingestion.Controllers;

[ApiController]
[Route("api/locations")]
public sealed class LocationsController(
    ILocationHistory history,
    IOptions<JsonOptions> jsonOptions) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post(JsonElement payload, CancellationToken cancellationToken)
    {
        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("_type", out var type)
            || type.ValueKind != JsonValueKind.String)
            return BadRequest(new ProblemDetails { Title = "A message type is required.", Status = 400 });

        if (type.GetString() == "status")
        {
            if (payload.TryGetProperty("_id", out var id) && id.ValueKind != JsonValueKind.String
                || payload.TryGetProperty("android", out var android)
                && android.ValueKind != JsonValueKind.Object && android.ValueKind != JsonValueKind.Null)
                return BadRequest(new ProblemDetails { Title = "Invalid status message.", Status = 400 });

            return Ok(Array.Empty<object>());
        }

        if (type.GetString() != "location")
            return BadRequest(new ProblemDetails { Title = "Unsupported message type.", Status = 400 });

        OwnTracksLocation? location;
        try
        {
            location = payload.Deserialize<OwnTracksLocation>(jsonOptions.Value.JsonSerializerOptions);
        }
        catch (JsonException)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid location message.", Status = 400 });
        }

        if (location is null)
            return BadRequest(new ProblemDetails { Title = "Invalid location message.", Status = 400 });
        if (!TryValidateModel(location))
            return ValidationProblem(ModelState);

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (location.Timestamp!.Value < now - 86400 || location.Timestamp.Value > now + 300)
            return BadRequest(new ProblemDetails { Title = "Location timestamp must be within the last 24 hours and at most five minutes in the future.", Status = 400 });
        await history.Store(location, cancellationToken);

        return Ok(Array.Empty<object>());
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] long after = 0, CancellationToken cancellationToken = default)
    {
        if (after < 0)
            return BadRequest(new ProblemDetails { Title = "Invalid history cursor.", Status = 400 });
        return Ok(await history.Read(after, cancellationToken));
    }
}
