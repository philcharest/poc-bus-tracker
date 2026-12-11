namespace BusTracker.Contracts;

public interface IBusLocationUpdated
{
    string BusId { get; }
    double Latitude { get; }
    double Longitude { get; }
    double? Accuracy { get; }
    double? Altitude { get; }
    double? Velocity { get; }
    int? Battery { get; }
    long Timestamp { get; }
    double? Course { get; }
}
