import { AfterViewInit, Component, effect, inject, OnDestroy, signal } from '@angular/core';
import * as L from 'leaflet';
import { LocationService } from './location.service';

@Component({
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App implements AfterViewInit, OnDestroy {
  protected readonly locationService = inject(LocationService);
  private readonly mapReady = signal(false);
  private readonly markers = new Map<string, L.CircleMarker>();
  private readonly trails = new Map<string, L.Polyline>();
  private hasCentered = false;
  private map?: L.Map;

  constructor() {
    effect(() => {
      const locations = this.locationService.locations();
      const trails = this.locationService.trails();
      if (!this.mapReady() || !this.map) return;
      if (!this.hasCentered && this.locationService.historyStatus() === 'History loaded' && locations.size) {
        this.map.fitBounds(L.latLngBounds([...trails.values()]
          .flatMap((points) => points.map((point) => [point.latitude, point.longitude] as L.LatLngExpression))), { maxZoom: 15 });
        this.hasCentered = true;
      }
      for (const [busId, trail] of this.trails) {
        if (!trails.has(busId)) {
          trail.remove();
          this.trails.delete(busId);
        }
        for (const [busId, marker] of this.markers) {
          if (!locations.has(busId)) {
            marker.remove();
            this.markers.delete(busId);
          }
        }
      }
      for (const location of locations.values()) {
        const position: L.LatLngExpression = [location.latitude, location.longitude];
        const color = this.busColor(location.busId);
        const points: L.LatLngExpression[] = (trails.get(location.busId) ?? [])
          .map((point) => [point.latitude, point.longitude]);
        const trail = this.trails.get(location.busId);
        if (trail) {
          trail.setLatLngs(points);
        } else {
          this.trails.set(location.busId, L.polyline(points, { color }).addTo(this.map));
        }
        const marker = this.markers.get(location.busId);
        if (marker) {
          marker.setLatLng(position);
        } else {
          const label = document.createElement('span');
          label.textContent = location.busId;
          this.markers.set(location.busId, L.circleMarker(position, { color }).bindTooltip(label).addTo(this.map));
        }
      }
    });
  }

  ngAfterViewInit(): void {
    this.map = L.map('map').setView([45.3, -72.15], 10);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors',
    }).addTo(this.map);
    this.mapReady.set(true);
  }

  ngOnDestroy(): void {
    this.map?.remove();
  }

  private busColor(busId: string): string {
    let hash = 0;
    for (const character of busId) hash = (Math.imul(hash, 31) + character.charCodeAt(0)) | 0;
    return `hsl(${((hash >>> 0) * 137.508) % 360}, 75%, 40%)`;
  }
}
