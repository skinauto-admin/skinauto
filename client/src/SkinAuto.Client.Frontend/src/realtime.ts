import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr';
import type { QueryClient } from '@tanstack/react-query';
import { secret } from './api/fetcher';
import { getGetBotPurchasesQueryKey, getGetBotStatusQueryKey } from './api/generated/bot/bot';
import { getGetBuyingQueryKey } from './api/generated/buying/buying';
import { getGetOperatorsQueryKey } from './api/generated/operators/operators';
import { getGetProfilesQueryKey } from './api/generated/profiles/profiles';
import { getGetSellingQueryKey } from './api/generated/selling/selling';
import { getGetTradeLogQueryKey } from './api/generated/sending/sending';
import { getGetSettingsQueryKey } from './api/generated/settings/settings';
import { getGetSteamStatusQueryKey } from './api/generated/steam/steam';
import { getGetUpdateQueryKey } from './api/generated/update/update';

const RETRY_MS = 5000;

// For a push-backed query: the hub announces each change, so this only catches one that was dropped.
export const PUSH_FALLBACK_MS = 60_000;

// Operators rather than a balance of its own: a fill moves the wallet of the venue it happened on, and that row is where
// every venue's balance now lives.
const PUSHED_KEYS = [
  getGetBotStatusQueryKey(),
  getGetBotPurchasesQueryKey(),
  getGetOperatorsQueryKey(),
  getGetProfilesQueryKey(),
  getGetBuyingQueryKey(),
  getGetSellingQueryKey(),
  getGetUpdateQueryKey()
];

export function connectRealtime(queryClient: QueryClient): HubConnection {
  const connection = new HubConnectionBuilder()
    .withUrl(`/hub/updates?s=${encodeURIComponent(secret)}`)
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  // A bare signal: the server used to push its own read model, which does not serialise like the endpoint's response,
  // so writing it into the cache put a numeric operator id and a currency object under the key the endpoint fills with
  // names. Refetching keeps one serialisation of this cache key.
  connection.on('botStatusChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetBotStatusQueryKey() });
  });

  // Every profile trades at once, so this fires for profiles other than the one on screen - the list is where each one's
  // running state is shown, and botStatus above only ever carries the profile being viewed.
  connection.on('profilesChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetProfilesQueryKey() });
  });

  connection.on('buyItemsChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetBuyingQueryKey() });
  });

  connection.on('sellItemsChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetSellingQueryKey() });
  });

  connection.on('updateChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetUpdateQueryKey() });
  });

  connection.on('activityChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetBotPurchasesQueryKey() });
    queryClient.invalidateQueries({ queryKey: getGetTradeLogQueryKey() });
  });

  connection.on('balanceChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetOperatorsQueryKey() });
  });

  connection.on('steamStatusChanged', () => {
    queryClient.invalidateQueries({ queryKey: getGetSteamStatusQueryKey() });
    queryClient.invalidateQueries({ queryKey: getGetSettingsQueryKey() });
  });

  const resync = () => {
    for (const queryKey of PUSHED_KEYS) {
      queryClient.invalidateQueries({ queryKey });
    }
  };

  connection.onreconnected(resync);

  const start = async (resyncOnConnect: boolean) => {
    try {
      await connection.start();
      if (resyncOnConnect) {
        resync();
      }
    } catch {
      setTimeout(() => start(true), RETRY_MS);
    }
  };

  connection.onclose(() => {
    setTimeout(() => start(true), RETRY_MS);
  });

  void start(false);
  return connection;
}
