using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace BusTracker.Ingestion;

public sealed class OwnTracksLocation
{
    [JsonPropertyName("_type")]
    [Required]
    [RegularExpression("^location$")]
    public string? Type { get; init; }

    [JsonPropertyName("tid")]
    [Required]
    [StringLength(64, MinimumLength = 1)]
    public string? Tid { get; init; }

    [JsonPropertyName("lat")]
    [Required]
    [Range(-90, 90)]
    public double? Latitude { get; init; }

    [JsonPropertyName("lon")]
    [Required]
    [Range(-180, 180)]
    public double? Longitude { get; init; }

    [JsonPropertyName("acc")]
    public double? Accuracy { get; init; }

    [JsonPropertyName("alt")]
    public double? Altitude { get; init; }

    [JsonPropertyName("vel")]
    public double? Velocity { get; init; }

    [JsonPropertyName("batt")]
    public int? Battery { get; init; }

    [JsonPropertyName("tst")]
    [Required]
    [Range(0, 253402300799)]
    public long? Timestamp { get; init; }

    [JsonPropertyName("cog")]
    public double? Course { get; init; }
}
