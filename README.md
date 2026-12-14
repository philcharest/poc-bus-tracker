# Real-time bus tracker POC

## Topology

```text
OwnTracks (HTTP private mode)
  -> HTTPS ngrok tunnel -> POST /api/locations (Ingestion, localhost:5001)
  -> SQL Server location history and pending-dispatch record
  -> MassTransit publish IBusLocationUpdated (background dispatcher)
  -> Azure Service Bus Standard topic BusTracker.Contracts:IBusLocationUpdated
  -> MassTransit subscription -> queue bus-location-broadcast
  -> Broadcast consumer -> SignalR /hubs/locations (localhost:5002)
  -> Angular dashboard (localhost:4200), Signal state -> Leaflet map
```

MassTransit creates the topic, subscription and queue when the services start. Both services must use the same namespace and shared contract. The named receive endpoint is a competing-consumer queue; MassTransit also creates error and skipped-message queues as needed. Start Broadcast before sending locations so its subscription exists. Ingestion returns `200` and an empty JSON array after storing a location; publishing happens asynchronously and is retried if it fails. An error storing a location returns an error, not success. It also acknowledges OwnTracks status messages without storing or publishing them. Malformed or unsupported messages return `400`. `tid`, `lat`, `lon`, and `tst` are required for locations; the remaining OwnTracks measurements are optional. Velocity is in km/h and timestamp is Unix seconds. Locations older than 24 hours or more than five minutes in the future are rejected.

## Run locally with the Service Bus emulator

Requirements: .NET 10 SDK, Docker Desktop using Linux containers, Node.js compatible with Angular 22, npm, ngrok, and OwnTracks on an Android phone. The local Azure Service Bus emulator is for development and testing only; it is not a production replacement. It uses SQL Server Linux in a second container, supports AMQP/TCP (not AMQP WebSockets), and does not persist broker entities or messages when restarted.

The local connection strings are already set in `appsettings.Development.json` for both .NET services. `ConnectionStrings:ServiceBus` is used for AMQP messaging on port 5672; `ConnectionStrings:ServiceBusAdministration` is used for the emulator's management API on port 5300. When `ServiceBus` specifies the emulator, both services use the emulator's maximum one-hour message time-to-live and Broadcast uses a topic subscription forwarding to its queue. A real Azure connection string ignores the emulator-specific administration setting and keeps the normal cloud topology. Never commit a real Azure connection string.

PostgreSQL and pgAdmin cannot replace the emulator's SQL Server dependency: PostgreSQL is a database, not an Azure Service Bus-compatible broker, and the official emulator specifically requires SQL Server Linux internally. This POC also uses a separate `BusTracker` database on that local SQL Server for location history; it does not use PostgreSQL.

Copy the example environment file and set a strong local-only SQL password. Review and accept both the Azure Service Bus Emulator and SQL Server EULAs before setting `ACCEPT_EULA=Y`:

```powershell
Copy-Item .env.example .env
# Edit .env: set ACCEPT_EULA=Y only after accepting both EULAs,
# and replace MSSQL_SA_PASSWORD with a strong local-only password.
docker compose up -d
docker compose logs -f servicebus-emulator
```

Stop the containers with `docker compose down`. The emulator is configured with an empty namespace; MassTransit provisions the POC topic, subscription, queue, and error queues as the services start. Emulator entities and messages are lost when its containers are restarted.

The `mssql-data` named volume persists the SQL databases separately from the emulator's transient messaging state. Do not use `docker compose down -v` if you want to keep those databases. Back up the volume separately when its data matters.

After SQL Server has started, create the application database and schema (safe to rerun):

```powershell
docker cp servicebus\locations.sql bus-tracker-mssql:/tmp/bus-tracker-locations.sql
docker exec bus-tracker-mssql /bin/bash -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b -i /tmp/bus-tracker-locations.sql'
```

Configure Ingestion's local SQL connection using .NET user secrets. This reads the SQL password from the running container rather than displaying it:

```powershell
$line = docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' bus-tracker-mssql | Where-Object { $_ -like 'MSSQL_SA_PASSWORD=*' } | Select-Object -First 1
if (-not $line) { throw 'SQL password was not found in the container environment.' }
$password = $line.Substring('MSSQL_SA_PASSWORD='.Length).Replace('"', '""')
$connection = 'Server=127.0.0.1,1433;Database=BusTracker;User ID=sa;Password="' + $password + '";Encrypt=True;TrustServerCertificate=True'
dotnet user-secrets set 'ConnectionStrings:LocationHistory' $connection --project src\BusTracker.Ingestion
```

User secrets are local development storage, not encrypted production secret storage. Restart Ingestion after changing the connection. For other environments, supply `ConnectionStrings__LocationHistory` through an appropriate secret store or environment variable.

Start Broadcast first, then Ingestion. Run both with the Development environment so the local emulator connection strings are loaded. These PowerShell commands use ports 5002 and 5001 respectively:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src\BusTracker.Broadcast --no-launch-profile -- --urls http://localhost:5002
```

In another terminal:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src\BusTracker.Ingestion --no-launch-profile -- --urls http://localhost:5001
```

Then start the Angular dashboard:

```sh
cd frontend
npm ci
npm start
```

Open `http://localhost:4200`. The hub URL and history API URL are in `frontend/src/app/location.service.ts`; change them if Broadcast or Ingestion runs elsewhere. Set `DashboardOrigin` on both services to the exact dashboard origin if it differs from `http://localhost:4200`. Use HTTPS for deployed frontend and endpoints.

### Android OwnTracks settings

The phone sends location updates to Ingestion, not directly to the emulator or dashboard. Start Ingestion and run `ngrok http 5001`, then in OwnTracks open Settings and configure:

- Under **Connection settings**, set the connection mode to **HTTP** and the URL to `https://<your-ngrok-host>/api/locations` (use the current ngrok hostname; do not enter `localhost`, since that would mean the phone itself).
- Under **Device identification**, set **Tracker ID** to two alphanumeric characters, such as `B1`. This is sent as `tid` and is the bus label shown in the dashboard.
- Authentication: none; this POC endpoint does not implement authentication. Do not expose it longer than needed for a controlled test.
- Encryption: leave OwnTracks payload encryption disabled; the endpoint expects regular JSON.
- Android location permission: allow precise location, and allow background access if you want updates while OwnTracks is not open. For an initial check, open OwnTracks and manually publish/report a location.

After confirming a location arrives, configure OwnTracks' monitoring/reporting behavior as desired. Location updates appear only after OwnTracks sends a new location. The endpoint accepts OwnTracks `location` payloads; its required `tid`, `lat`, `lon`, and `tst` fields are validated by the API.

You can exercise the same endpoint locally without the phone or ngrok:

```powershell
$body = @{ _type = 'location'; tid = 'T9'; lat = 45.3; lon = -72.15; tst = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() } | ConvertTo-Json
Invoke-RestMethod -Uri http://localhost:5001/api/locations -Method Post -ContentType 'application/json' -Body $body
```

The map displays the latest position per bus and a colored trail of reports from the last 24 hours, including reports made while the dashboard was closed. History loads after connecting and is reloaded on reconnect; the dashboard retries failed history requests. The first map fit includes the loaded trails. Older timestamps do not overwrite newer positions. SQL cleanup and the dashboard remove points older than 24 hours; points still awaiting dispatch also expire after that window. Duplicate reports with the same bus ID, timestamp and coordinates are stored once. Dispatch is at least once, so duplicate live events are possible and the dashboard deduplicates them. Color is deterministic but different IDs can occasionally have similar colors.

To inspect stored data in SQL Server Management Studio or Azure Data Studio, connect to `127.0.0.1,1433` with SQL authentication, username `sa`, the password from your local `.env`, and trust the local server certificate. Run:

```sql
USE BusTracker;
SELECT TOP (100) BusId, Latitude, Longitude, Timestamp, Published
FROM dbo.Locations
ORDER BY Id DESC;
```

`Timestamp` is Unix seconds; `Published` indicates whether dispatch succeeded, not whether a phone or dashboard received the update. pgAdmin cannot connect to SQL Server.

### Use a real Azure Service Bus namespace instead

The emulator connection string is for local Development only. For Azure, use a Service Bus **Standard** namespace and set `ConnectionStrings__ServiceBus` in the environment of both services to the namespace-level connection string, with permissions to create topology and send/listen. Keep the connection string in a secret store or local environment, not in source control. The emulator does not provide production service guarantees or complete cloud parity.

## Verify

```sh
dotnet build BusTracker.sln
cd frontend
npm test -- --watch=false
npm run build
```

## POC boundaries

The public ingestion endpoint, history API, and hub have **no authentication or authorization**. Do not expose this unchanged to untrusted users: add device authentication, authorization, rate and payload limits, secret management, and TLS before deployment. An ngrok tunnel makes the endpoint and stored location history publicly reachable. Restrict its access or stop it immediately after testing. Location data is sensitive; define retention, access and privacy policies before collecting real data. OpenStreetMap tiles require network access and are subject to the provider's usage policy.

With multiple Ingestion instances, dispatchers can publish the same pending record concurrently. The queue distributes each event to only one Broadcast instance, and the default in-memory SignalR lifetime manager reaches only clients on the instance that consumed it. Add dispatch coordination and a shared SignalR backplane or Azure SignalR Service before scaling out. Monitor broker retries, dead letters, throughput and Standard-tier quotas. History is time-limited, but the number of reports in that window is not capped, so memory and query costs grow with reporting frequency.
