import type {
  BotStatusResponse,
  BuyItemResponse,
  OperatorResponse,
  ProfileResponse,
  PurchaseLogResponse,
  SellItemResponse,
  SettingsResponse,
  SteamStatusResponse,
  TradeLogResponse
} from '../api/generated/model';

// Whole, typed response bodies, so a mock that drifts from the contract fails to compile instead of rendering half a row.

export const botStatus = (over: Partial<BotStatusResponse> = {}): BotStatusResponse => ({
  buying: false,
  selling: false,
  lastEventAt: null,
  today: [],
  canToggleDryRun: true,
  dryRun: false,
  ...over
});

export const settings = (over: Partial<SettingsResponse> = {}): SettingsResponse => ({
  language: 'en',
  verboseActivity: false,
  activityCollapsed: false,
  notificationsEnabled: true,
  keepRunningOnClose: true,
  traySupported: true,
  onboardingDismissed: false,
  steamConnected: true,
  ...over
});

export const operator = (over: Partial<OperatorResponse> = {}): OperatorResponse => ({
  id: 'tm',
  status: 'ready',
  enabled: true,
  pollIntervalSeconds: 10,
  effectiveIntervalSeconds: 10,
  watchedItems: 0,
  waitingForLock: 0,
  liveFeedEnabled: true,
  supportsLiveFeed: true,
  activity: 'idle',
  currency: 'usd',
  balance: 25,
  minPrice: 0.5,
  priceTick: 0.001,
  problems: [],
  ...over
});

export const buyItem = (over: Partial<BuyItemResponse> = {}): BuyItemResponse => ({
  id: 'b1',
  operator: 'tm',
  ref: 'cs2',
  group: 'CS2',
  imageUrl: null,
  marketUrl: null,
  name: 'AK-47 | Redline (Field-Tested)',
  marketHashName: 'AK-47 | Redline (Field-Tested)',
  phase: null,
  marketLink: null,
  currency: 'usd',
  currencyMismatch: false,
  basePrice: 10,
  maxPrice: 12,
  capped: true,
  undercut: false,
  priceStep: 0.1,
  quantity: 1,
  snipeEnabled: false,
  snipePrice: 0,
  enabled: true,
  active: true,
  suppressed: false,
  ...over
});

export const sellItem = (over: Partial<SellItemResponse> = {}): SellItemResponse => ({
  id: 's1',
  operator: 'tm',
  ref: 'cs2',
  group: 'CS2',
  imageUrl: null,
  marketUrl: null,
  name: 'AWP | Asiimov (Field-Tested)',
  marketHashName: 'AWP | Asiimov (Field-Tested)',
  phase: null,
  marketLink: null,
  currency: 'usd',
  currencyMismatch: false,
  basePrice: 50,
  minPrice: 40,
  capped: true,
  undercut: false,
  priceStep: 0.1,
  quantity: 1,
  enabled: true,
  active: true,
  ...over
});

export const purchase = (over: Partial<PurchaseLogResponse> = {}): PurchaseLogResponse => ({
  id: 'p1',
  operator: 'tm',
  group: 'CS2',
  imageUrl: null,
  marketHashName: 'AK-47 | Redline (Field-Tested)',
  price: 9.5,
  currency: 'usd',
  count: null,
  status: 'purchased',
  stage: null,
  timestamp: new Date().toISOString(),
  ...over
});

export const tradeLogEntry = (over: Partial<TradeLogResponse> = {}): TradeLogResponse => ({
  tradeOfferId: 't1',
  kind: 'trade',
  headline: 'Trade with buyer',
  summary: null,
  icon: null,
  partner: 'buyer',
  direction: 'out',
  operator: null,
  status: 'confirmed',
  resolution: 'auto',
  updatedAt: new Date().toISOString(),
  ...over
});

export const profile = (over: Partial<ProfileResponse> = {}): ProfileResponse => ({
  id: 'pr1',
  name: 'Main',
  viewed: true,
  createdAt: '2026-10-01T00:00:00Z',
  buying: false,
  selling: false,
  ...over
});

export const steamStatus = (over: Partial<SteamStatusResponse> = {}): SteamStatusResponse => ({
  connected: true,
  linked: true,
  steamId: '76561198000000001',
  profileName: 'trader',
  avatarUrl: null,
  backupsAcknowledged: true,
  ...over
});
