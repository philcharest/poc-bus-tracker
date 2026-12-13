# Real-time bus tracker POC

## Topology

```text
OwnTracks (HTTP private mode)
  -> HTTPS ngrok tunnel -> POST /api/locations (Ingestion, localhost:5001)
  -> MassTransit publish IBusLocationUpdated
  -> Azure Service Bus Standard topic BusTracker.Contracts:IBusLocationUpdated
  -> MassTransit subscription -> queue bus-location-broadcast
  -> Broadcast consumer -> SignalR /hubs/locations (localhost:5002)
  -> Angular dashboard (localhost:4200), Signal state -> Leaflet map
```

MassTransit creates the topic, subscription and queue when the services start. Use a namespace-level connection string with **Manage**, **Send** and **Listen** rights for topology creation. Both services must use the same namespace and shared contract. The named receive endpoint is a competing-consumer queue; MassTransit also creates error and skipped-message queues as needed. Start Broadcast before sending locations so its subscription exists. Ingestion returns `200` and an empty JSON array only after publishing succeeds; malformed or non-location payloads return `400`. `tid`, `lat`, `lon`, and `tst` are required; the remaining OwnTracks measurements are optional. Velocity is in km/h and timestamp is Unix seconds.

## Run locally

Requirements: .NET 10 SDK, Node.js compatible with Angular 22, npm, an Azure Service Bus **Standard** namespace, ngrok, and OwnTracks on a phone. MassTransit 8.5 is used under its Apache 2.0 license.

Set the connection string in each service's environment (do not commit it):

```sh
export ConnectionStrings__ServiceBus='<namespace connection string>'
dotnet run --project src/BusTracker.Broadcast --no-launch-profile --urls http://localhost:5002
```

In another terminal with the same environment variable:

```sh
dotnet run --project src/BusTracker.Ingestion --no-launch-profile --urls http://localhost:5001
```

Then start the dashboard:

```sh
cd frontend
npm ci
npm start
```

Open `http://localhost:4200`. The hub URL is in `frontend/src/app/location.service.ts`; change it if Broadcast runs elsewhere. Set `DashboardOrigin` on Broadcast to the exact dashboard origin if it differs from `http://localhost:4200`. Use HTTPS for deployed frontend and hub endpoints.

Run `ngrok http 5001`, and configure OwnTracks for **HTTP private mode**, using `https://<your-ngrok-host>/api/locations` as its URL and a tracker ID such as `B1`. Send a location from the phone, or exercise the same endpoint locally:

```sh
curl -i http://localhost:5001/api/locations \
  -H 'Content-Type: application/json' \
  -d '{"_type":"location","tid":"B1","lat":45.3,"lon":-72.15,"acc":15,"alt":210,"vel":12,"batt":85,"tst":1704067200,"cog":180.5}'
```

The map displays the latest received position per bus. Older timestamps do not overwrite newer positions. The app has no historical storage or initial snapshot: locations appear only after a client connects and receives an update, and may be missed during disconnection.

## Verify

```sh
dotnet build BusTracker.sln
cd frontend
npm test -- --watch=false
npm run build
```

## POC boundaries

The public ingestion endpoint and hub have **no authentication or authorization**. Do not expose this unchanged to untrusted users: add device authentication, authorization, rate and payload limits, secret management, and TLS before deployment. An ngrok tunnel makes the endpoint publicly reachable. Restrict its access or stop it immediately after testing. Location data is sensitive; define retention, access and privacy policies before collecting real data. OpenStreetMap tiles require network access and are subject to the provider's usage policy.

Scaling ingestion and the queue consumers is possible, but the queue distributes each event to only one Broadcast instance. With multiple Broadcast instances, the default in-memory SignalR lifetime manager reaches only clients on the instance that consumed the event. Configure a shared SignalR backplane or Azure SignalR Service before scaling out Broadcast. Add durable latest-location storage and a snapshot/replay mechanism for reconnects, and monitor broker retries, dead letters, throughput and Standard-tier quotas. The client keeps one location per bus in memory, not a bounded history.
