import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

export interface BusLocation {
  id?: number;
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
  private readonly trailsState = signal<ReadonlyMap<string, readonly BusLocation[]>>(new Map());
  private readonly statusState = signal('Connecting');
  private readonly historyStatusState = signal('Loading history');
  readonly locations = this.locationsState.asReadonly();
  readonly trails = this.trailsState.asReadonly();
  readonly status = this.statusState.asReadonly();
  readonly historyStatus = this.historyStatusState.asReadonly();
  private historyLoading = false;
  private reloadRequested = false;
  private historyRetry?: ReturnType<typeof setTimeout>;
  private destroyed = false;

  private readonly connection = new HubConnectionBuilder()
    .withUrl('http://localhost:5002/hubs/locations')
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 5000 })
    .configureLogging(LogLevel.Warning)
    .build();

  constructor() {
    const cleanup = setInterval(() => {
      const cutoff = Math.floor(Date.now() / 1000) - 24 * 60 * 60;
      this.trailsState.update((trails) => {
        const updated = new Map<string, readonly BusLocation[]>();
        for (const [busId, points] of trails) {
          const retained = points.filter((point) => point.timestamp >= cutoff);
          if (retained.length) updated.set(busId, retained);
        }
        return updated;
      });
      this.locationsState.update((locations) => new Map(
        [...locations].filter(([, location]) => location.timestamp >= cutoff),
      ));
    }, 60_000);
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      clearInterval(cleanup);
      clearTimeout(this.historyRetry);
    });
    this.connection.on('BusLocationUpdated', (location: BusLocation) => this.addLocation(location));
    this.connection.onreconnecting(() => this.statusState.set('Reconnecting'));
    this.connection.onreconnected(() => {
      this.statusState.set('Connected');
      void this.loadHistory();
    });
    this.connection.onclose(() => this.statusState.set('Disconnected'));
    void this.start();
  }

  private addLocation(location: BusLocation): void {
      if (location.timestamp < Math.floor(Date.now() / 1000) - 24 * 60 * 60) return;
      this.trailsState.update((trails) => {
        const previous = trails.get(location.busId) ?? [];
        if (previous.some((point) => point.timestamp === location.timestamp
          && point.latitude === location.latitude && point.longitude === location.longitude)) return trails;
        const updated = new Map(trails);
        updated.set(location.busId, [...previous, location].sort((a, b) => a.timestamp - b.timestamp));
        return updated;
      });
      this.locationsState.update((locations) => {
        const previous = locations.get(location.busId);
        if (previous && previous.timestamp > location.timestamp) return locations;
        const updated = new Map(locations);
        updated.set(location.busId, location);
        return updated;
      });
  }

  private async loadHistory(): Promise<void> {
    if (this.historyLoading) {
      this.reloadRequested = true;
      return;
    }
    clearTimeout(this.historyRetry);
    this.historyLoading = true;
    this.historyStatusState.set('Loading history');
    try {
      let after = 0;
      while (true) {
        const response = await fetch(`http://localhost:5001/api/locations?after=${after}`);
        if (!response.ok) throw new Error(`History request failed: ${response.status}`);
        const page: (BusLocation & { id: number })[] = await response.json();
        for (const point of page) this.addLocation(point);
        if (page.length < 500) break;
        after = page[page.length - 1].id;
      }
      this.historyStatusState.set('History loaded');
    } catch (error) {
      console.error('Unable to load location history', error);
      this.historyStatusState.set('History unavailable; retrying');
      if (!this.destroyed) this.historyRetry = setTimeout(() => void this.loadHistory(), 10_000);
    } finally {
      this.historyLoading = false;
      if (this.reloadRequested && !this.destroyed) {
        this.reloadRequested = false;
        void this.loadHistory();
      }
    }
  }

  private async start(): Promise<void> {
    try {
      await this.connection.start();
      this.statusState.set('Connected');
      await this.loadHistory();
    } catch (error) {
      console.error('Unable to connect to the location hub', error);
      this.statusState.set('Reconnecting');
      if (!this.destroyed) setTimeout(() => void this.start(), 5000);
    }
  }
}
