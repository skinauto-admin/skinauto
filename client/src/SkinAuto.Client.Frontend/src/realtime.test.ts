import { describe, expect, it, vi } from 'vitest';

const handlers: Record<string, (...args: unknown[]) => void> = {};
const mockConnection = {
  on: vi.fn((name: string, cb: (...a: unknown[]) => void) => {
    handlers[name] = cb;
  }),
  onreconnected: vi.fn(),
  onclose: vi.fn(),
  start: vi.fn(() => Promise.resolve())
};

vi.mock('@microsoft/signalr', () => ({
  LogLevel: { Warning: 3 },
  HubConnectionBuilder: class {
    withUrl() {
      return this;
    }
    withAutomaticReconnect() {
      return this;
    }
    configureLogging() {
      return this;
    }
    build() {
      return mockConnection;
    }
  }
}));

const { connectRealtime } = await import('./realtime');

describe('connectRealtime', () => {
  const makeClient = () => ({ setQueryData: vi.fn(), invalidateQueries: vi.fn() });

  // The push is a signal now: it used to carry the server's own read model, which put a numeric operator id and a
  // currency object under the key the endpoint fills with names.
  it('refetches bot status on a push rather than trusting its payload', () => {
    const queryClient = makeClient();
    connectRealtime(queryClient as never);

    handlers.botStatusChanged();

    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/bot/status'] });
    expect(queryClient.setQueryData).not.toHaveBeenCalled();
  });

  it('maps semantic events to the right query keys', () => {
    const queryClient = makeClient();
    connectRealtime(queryClient as never);

    handlers.activityChanged();
    handlers.balanceChanged();
    handlers.steamStatusChanged();
    handlers.profilesChanged();

    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/bot/purchases'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/trade-log'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/operators'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/steam/status'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/profiles'] });
  });

  it('refetches the rules and the update when the engine or a background check moves them', () => {
    const queryClient = makeClient();
    connectRealtime(queryClient as never);

    handlers.buyItemsChanged();
    handlers.sellItemsChanged();
    handlers.updateChanged();

    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/buying'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/selling'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/update'] });
  });

  it('re-syncs only the push-backed keys on reconnect (never the market quotes)', () => {
    const queryClient = makeClient();
    connectRealtime(queryClient as never);

    const onReconnected = mockConnection.onreconnected.mock.calls.at(-1)?.[0] as () => void;
    onReconnected();

    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/bot/status'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/bot/purchases'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/operators'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/buying'] });
    expect(queryClient.invalidateQueries).toHaveBeenCalledWith({ queryKey: ['/api/update'] });
    expect(queryClient.invalidateQueries).not.toHaveBeenCalledWith({ queryKey: ['/api/buying/market'] });
    expect(queryClient.invalidateQueries).not.toHaveBeenCalledWith({ queryKey: ['/api/selling/market'] });
  });

  it('restarts the connection after it closes for good', () => {
    vi.useFakeTimers();
    try {
      const queryClient = makeClient();
      connectRealtime(queryClient as never);

      const onClose = mockConnection.onclose.mock.calls.at(-1)?.[0] as () => void;
      const before = mockConnection.start.mock.calls.length;
      onClose();
      vi.advanceTimersByTime(5000);

      expect(mockConnection.start.mock.calls.length).toBeGreaterThan(before);
    } finally {
      vi.useRealTimers();
    }
  });
});
