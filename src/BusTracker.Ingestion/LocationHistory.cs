using System.Data;
using BusTracker.Contracts;
using MassTransit;
using Microsoft.Data.SqlClient;

namespace BusTracker.Ingestion;

public sealed record LocationRecord(
    long Id, string BusId, double Latitude, double Longitude, double? Accuracy,
    double? Altitude, double? Velocity, int? Battery, long Timestamp, double? Course);

public interface ILocationHistory
{
    Task Store(OwnTracksLocation location, CancellationToken cancellationToken);
    Task<IReadOnlyList<LocationRecord>> Read(long after, CancellationToken cancellationToken);
    Task Dispatch(IPublishEndpoint publisher, CancellationToken cancellationToken);
}

public sealed class LocationHistory(IConfiguration configuration) : ILocationHistory
{
    private readonly string connectionString = configuration.GetConnectionString("LocationHistory")
        ?? throw new InvalidOperationException("ConnectionStrings:LocationHistory is required.");

    public async Task Store(OwnTracksLocation location, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            BEGIN TRANSACTION;
            IF NOT EXISTS (SELECT 1 FROM dbo.Locations WITH (UPDLOCK, HOLDLOCK)
                WHERE BusId = @bus AND Timestamp = @timestamp AND Latitude = @lat AND Longitude = @lon)
            INSERT INTO dbo.Locations (BusId, Latitude, Longitude, Accuracy, Altitude, Velocity, Battery, Timestamp, Course, Published)
            VALUES (@bus, @lat, @lon, @accuracy, @altitude, @velocity, @battery, @timestamp, @course, 0)
            COMMIT TRANSACTION;
            """;
        command.Parameters.Add("@bus", SqlDbType.NVarChar, 64).Value = location.Tid!;
        command.Parameters.Add("@lat", SqlDbType.Float).Value = location.Latitude!.Value;
        command.Parameters.Add("@lon", SqlDbType.Float).Value = location.Longitude!.Value;
        command.Parameters.Add("@timestamp", SqlDbType.BigInt).Value = location.Timestamp!.Value;
        AddNullable(command, "@accuracy", SqlDbType.Float, location.Accuracy);
        AddNullable(command, "@altitude", SqlDbType.Float, location.Altitude);
        AddNullable(command, "@velocity", SqlDbType.Float, location.Velocity);
        AddNullable(command, "@battery", SqlDbType.Int, location.Battery);
        AddNullable(command, "@course", SqlDbType.Float, location.Course);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LocationRecord>> Read(long after, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT TOP (500) Id, BusId, Latitude, Longitude, Accuracy, Altitude, Velocity, Battery, Timestamp, Course
            FROM dbo.Locations WHERE Id > @after AND Timestamp >= @cutoff ORDER BY Id
            """;
        command.Parameters.Add("@after", SqlDbType.BigInt).Value = after;
        command.Parameters.Add("@cutoff", SqlDbType.BigInt).Value = DateTimeOffset.UtcNow.AddHours(-24).ToUnixTimeSeconds();
        return await ReadRows(command, cancellationToken);
    }

    public async Task Dispatch(IPublishEndpoint publisher, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM dbo.Locations WHERE Timestamp < @cutoff;
            SELECT TOP (100) Id, BusId, Latitude, Longitude, Accuracy, Altitude, Velocity, Battery, Timestamp, Course
            FROM dbo.Locations WHERE Published = 0 ORDER BY Id
            """;
        command.Parameters.Add("@cutoff", SqlDbType.BigInt).Value = DateTimeOffset.UtcNow.AddHours(-24).ToUnixTimeSeconds();
        var records = await ReadRows(command, cancellationToken);
        foreach (var record in records)
        {
            await publisher.Publish<IBusLocationUpdated>(record, cancellationToken);
            await using var mark = connection.CreateCommand();
            mark.CommandText = "UPDATE dbo.Locations SET Published = 1 WHERE Id = @id";
            mark.Parameters.Add("@id", SqlDbType.BigInt).Value = record.Id;
            await mark.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static void AddNullable(SqlCommand command, string name, SqlDbType type, object? value) =>
        command.Parameters.Add(name, type).Value = value ?? DBNull.Value;

    private static async Task<IReadOnlyList<LocationRecord>> ReadRows(SqlCommand command, CancellationToken cancellationToken)
    {
        var records = new List<LocationRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            records.Add(new LocationRecord(reader.GetInt64(0), reader.GetString(1), reader.GetDouble(2),
                reader.GetDouble(3), reader.IsDBNull(4) ? null : reader.GetDouble(4),
                reader.IsDBNull(5) ? null : reader.GetDouble(5), reader.IsDBNull(6) ? null : reader.GetDouble(6),
                reader.IsDBNull(7) ? null : reader.GetInt32(7), reader.GetInt64(8),
                reader.IsDBNull(9) ? null : reader.GetDouble(9)));
        return records;
    }
}

public sealed class LocationDispatcher(IServiceScopeFactory scopeFactory, ILogger<LocationDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ILocationHistory>()
                    .Dispatch(scope.ServiceProvider.GetRequiredService<IPublishEndpoint>(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "Location history dispatch failed; pending locations will be retried.");
            }
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }
}
