import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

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
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(102_000));
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => [] }));
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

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

  it('retains ordered live trail points and ignores duplicate reports', () => {
    const service = TestBed.inject(LocationService);
    const update = hub.handlers['BusLocationUpdated'];
    update({ busId: 'T1', latitude: 2, longitude: 2, timestamp: 102 });
    update({ busId: 'T1', latitude: 1, longitude: 1, timestamp: 101 });
    update({ busId: 'T1', latitude: 1, longitude: 1, timestamp: 101 });
    expect(service.trails().get('T1')?.map((point) => point.timestamp)).toEqual([101, 102]);
    expect(service.locations().get('T1')?.latitude).toBe(2);
  });

  it('merges paginated history with live reports without duplicates', async () => {
    const firstPage = Array.from({ length: 500 }, (_, index) => ({
      id: index + 1, busId: 'H1', latitude: index, longitude: 1, timestamp: 100,
    }));
    vi.mocked(fetch).mockResolvedValueOnce({ ok: true, json: async () => firstPage } as Response)
      .mockResolvedValueOnce({ ok: true, json: async () => [
        { id: 501, busId: 'H1', latitude: 501, longitude: 1, timestamp: 101 },
      ] } as Response);
    const service = TestBed.inject(LocationService);
    hub.handlers['BusLocationUpdated']({ busId: 'H1', latitude: 501, longitude: 1, timestamp: 101 });
    await vi.waitFor(() => expect(service.historyStatus()).toBe('History loaded'));
    expect(fetch).toHaveBeenCalledTimes(2);
    expect(service.trails().get('H1')).toHaveLength(501);
    expect(service.locations().get('H1')?.latitude).toBe(501);
  });

  it('expires old trails and latest positions', () => {
    const service = TestBed.inject(LocationService);
    hub.handlers['BusLocationUpdated']({ busId: 'T1', latitude: 1, longitude: 1, timestamp: 102 });
    vi.advanceTimersByTime(24 * 60 * 60 * 1000 + 60_000);
    expect(service.trails().size).toBe(0);
    expect(service.locations().size).toBe(0);
  });

  it('retries failed history requests without requiring a reconnect', async () => {
    vi.mocked(fetch).mockRejectedValueOnce(new Error('offline'));
    const log = vi.spyOn(console, 'error').mockImplementation(() => {});
    const service = TestBed.inject(LocationService);
    await vi.advanceTimersByTimeAsync(0);
    expect(service.historyStatus()).toBe('History unavailable; retrying');
    await vi.advanceTimersByTimeAsync(10_000);
    expect(service.historyStatus()).toBe('History loaded');
    expect(fetch).toHaveBeenCalledTimes(2);
    log.mockRestore();
  });
});
