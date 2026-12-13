import { Injectable, signal } from '@angular/core';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

export interface BusLocation {
  busId: string;
  latitude: number;
  longitude: number;
  accuracy: number | null;
  altitude: number | null;
  velocity: number | null;
  battery: number | null;
  timestamp: number;
  course: number | null;
}

@Injectable({ providedIn: 'root' })
export class LocationService {
  private readonly locationsState = signal<ReadonlyMap<string, BusLocation>>(new Map());
  private readonly statusState = signal('Connecting');
  readonly locations = this.locationsState.asReadonly();
  readonly status = this.statusState.asReadonly();

  private readonly connection = new HubConnectionBuilder()
    .withUrl('http://localhost:5002/hubs/locations')
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 5000 })
    .configureLogging(LogLevel.Warning)
    .build();

  constructor() {
    this.connection.on('BusLocationUpdated', (location: BusLocation) => {
      this.locationsState.update((locations) => {
        const previous = locations.get(location.busId);
        if (previous && previous.timestamp > location.timestamp) return locations;
        const updated = new Map(locations);
        updated.set(location.busId, location);
        return updated;
      });
    });
    this.connection.onreconnecting(() => this.statusState.set('Reconnecting'));
    this.connection.onreconnected(() => this.statusState.set('Connected'));
    this.connection.onclose(() => this.statusState.set('Disconnected'));
    void this.start();
  }

  private async start(): Promise<void> {
    try {
      await this.connection.start();
      this.statusState.set('Connected');
    } catch {
      this.statusState.set('Reconnecting');
      setTimeout(() => void this.start(), 5000);
    }
  }
}
