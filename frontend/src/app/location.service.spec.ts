import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';

const hub = vi.hoisted(() => {
  const handlers: Record<string, (...args: any[]) => void> = {};
  return {
    handlers,
    connection: {
      on: (name: string, handler: (...args: any[]) => void) => (handlers[name] = handler),
      onreconnecting: vi.fn(),
      onreconnected: vi.fn(),
      onclose: vi.fn(),
      start: vi.fn().mockResolvedValue(undefined),
    },
  };
});

vi.mock('@microsoft/signalr', () => ({
  HubConnectionBuilder: class {
    withUrl() { return this; }
    withAutomaticReconnect() { return this; }
    configureLogging() { return this; }
    build() { return hub.connection; }
  },
  LogLevel: { Warning: 3 },
}));

import { LocationService } from './location.service';

describe('LocationService', () => {
  it('updates buses independently and ignores older updates', () => {
    const service = TestBed.inject(LocationService);
    const update = hub.handlers['BusLocationUpdated'];
    update({ busId: 'B1', latitude: 45, longitude: -72, timestamp: 100 });
    update({ busId: 'B2', latitude: 46, longitude: -73, timestamp: 101 });
    update({ busId: 'B1', latitude: 1, longitude: 1, timestamp: 99 });
    expect(service.locations().size).toBe(2);
    expect(service.locations().get('B1')?.latitude).toBe(45);
    update({ busId: 'B1', latitude: 47, longitude: -72, timestamp: 102 });
    expect(service.locations().get('B1')?.latitude).toBe(47);
  });
});
