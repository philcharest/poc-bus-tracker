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
  private map?: L.Map;

  constructor() {
    effect(() => {
      const locations = this.locationService.locations();
      if (!this.mapReady() || !this.map) return;
      for (const location of locations.values()) {
        const position: L.LatLngExpression = [location.latitude, location.longitude];
        const marker = this.markers.get(location.busId);
        if (marker) {
          marker.setLatLng(position);
        } else {
          const label = document.createElement('span');
          label.textContent = location.busId;
          this.markers.set(location.busId, L.circleMarker(position).bindTooltip(label).addTo(this.map));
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
}
