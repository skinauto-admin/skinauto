import type { Page } from '@playwright/test';

// Shared fixture for every screenshot spec: one set of plausible market.csgo data so the marketing
// site and the docs show the same account, the same items and the same prices.

const now = Date.now();
export const ago = (minutes: number) => new Date(now - minutes * 60000).toISOString();

export const settings = {
  language: 'en',
  verboseActivity: false,
  activityCollapsed: false,
  notificationsEnabled: true,
  keepRunningOnClose: true,
  traySupported: true,
  onboardingDismissed: false,
  steamConnected: true
};

export const botStatus = {
  buying: true,
  selling: true,
  lastEventAt: ago(0),
  today: [
    { operator: 'tm', currency: 'usd', purchases: 11, spent: 3.42, sales: 4, earned: 1.08 },
    { operator: 'steam', currency: 'usd', purchases: 3, spent: 12.5, sales: 1, earned: 4.2 }
  ],
  canToggleDryRun: true,
  dryRun: false
};

const image = (hash: string) => `https://cdn2.csgo.com/item/image/width=128/${encodeURIComponent(hash)}.webp`;
const market = (hash: string) => `https://market.csgo.com/en/${encodeURIComponent(hash)}`;

const buyItem = (
  id: string,
  marketHashName: string,
  basePrice: number,
  maxPrice: number,
  quantity: number,
  phase: string | null = null
) => ({
  id,
  operator: 'tm',
  ref: 'Cs2',
  group: 'CS2',
  imageUrl: image(marketHashName),
  marketUrl: market(marketHashName),
  name: marketHashName,
  marketHashName,
  phase,
  marketLink: null,
  currency: 'usd',
  currencyMismatch: false,
  basePrice,
  maxPrice,
  capped: true,
  undercut: true,
  priceStep: 0.01,
  quantity,
  snipeEnabled: true,
  snipePrice: basePrice,
  enabled: true,
  active: true,
  suppressed: false
});

export const buyItems = [
  buyItem('b1', 'AWP | Dragon Lore (Field-Tested)', 8420, 8900, 1),
  buyItem('b2', '★ Karambit | Doppler (Factory New)', 1180, 1245, 2, 'phase2'),
  buyItem('b3', 'AK-47 | Case Hardened (Minimal Wear)', 512.4, 545, 3),
  buyItem('b4', 'Desert Eagle | Blaze (Factory New)', 386.5, 402, 4),
  buyItem('b5', 'USP-S | Kill Confirmed (Factory New)', 118.9, 126.5, 6)
];

export const buyMarket = {
  b1: { price: 8615.0, bid: 8404.0, myBid: 8420.0, position: 1 },
  b2: { price: 1232.5, bid: 1176.0, myBid: 1180.0, position: 1 },
  b3: { price: 528.7, bid: 509.9, myBid: 512.4, position: 1 },
  b4: { price: 397.2, bid: 384.0, myBid: 386.5, position: 2 },
  b5: { price: 124.35, bid: 117.5, myBid: 118.9, position: 1 }
};

const purchase = (
  id: string,
  marketHashName: string,
  price: number,
  status: string,
  minutes: number,
  count: number | null = 1
) => ({
  id,
  operator: 'tm',
  group: 'CS2',
  imageUrl: image(marketHashName),
  marketHashName,
  price,
  count,
  status,
  stage: null,
  timestamp: ago(minutes)
});

export const purchases = [
  purchase('p1', 'AK-47 | Redline (Field-Tested)', 12.31, 'purchased', 1, 2),
  purchase('p2', 'USP-S | Kill Confirmed (Factory New)', 117.5, 'purchased', 4),
  purchase('p3', '★ Karambit | Doppler (Factory New)', 1176.0, 'purchased', 12),
  purchase('p4', 'Desert Eagle | Blaze (Factory New)', 384.0, 'sold', 26),
  purchase('p5', 'AK-47 | Case Hardened (Minimal Wear)', 509.9, 'purchased', 41),
  purchase('p6', 'Glock-18 | Fade (Factory New)', 243.0, 'sold', 63)
];

const sellItem = (id: string, marketHashName: string, basePrice: number, minPrice: number, quantity: number) => ({
  id,
  operator: 'tm',
  ref: 'Cs2',
  group: 'CS2',
  imageUrl: image(marketHashName),
  marketUrl: market(marketHashName),
  name: marketHashName,
  marketHashName,
  phase: null,
  marketLink: null,
  currency: 'usd',
  currencyMismatch: false,
  basePrice,
  minPrice,
  capped: true,
  undercut: false,
  priceStep: 0.01,
  quantity,
  enabled: true,
  active: true
});

export const sellItems = [
  sellItem('s1', 'M4A4 | Howl (Minimal Wear)', 3980, 3720, 1),
  sellItem('s2', '★ Butterfly Knife | Fade (Factory New)', 2145, 2010, 1),
  sellItem('s3', 'AK-47 | Case Hardened (Minimal Wear)', 545, 512, 3),
  sellItem('s4', 'Desert Eagle | Blaze (Factory New)', 402, 386, 2)
];

export const sellMarket = {
  s1: { lowestAsk: 3974.0, myAsk: 3973.99, position: 1, positionEnd: 1, owned: 1, itemId: 90001, marketUrl: null },
  s2: { lowestAsk: 2141.0, myAsk: 2140.99, position: 1, positionEnd: 1, owned: 1, itemId: 90002, marketUrl: null },
  s3: { lowestAsk: 528.7, myAsk: 528.69, position: 1, positionEnd: 3, owned: 3, itemId: 90003, marketUrl: null },
  s4: { lowestAsk: 397.2, myAsk: 397.19, position: 1, positionEnd: 2, owned: 2, itemId: 90004, marketUrl: null }
};

export const operators = [
  {
    id: 'tm',
    status: 'ready',
    enabled: true,
    pollIntervalSeconds: 5,
    liveFeedEnabled: true,
    supportsLiveFeed: true,
    feed: 'live',
    // Required on the response, so omitting it is not a state the app can reach - left out, the card rendered the
    // literal key operators.activity.undefined, and that is what the captured screenshots showed.
    activity: 'working',
    currency: 'usd',
    balance: 4187.62,
    priceTick: 0.001,
    minPrice: 0.5,
    problems: []
  }
];

export const steamStatus = {
  connected: true,
  linked: true,
  steamId: '76561198000000101',
  profileName: 'skinflip',
  avatarUrl: null,
  backupsAcknowledged: true
};

// Three profiles, all trading, so the shot shows the thing that makes profiles worth having: the two
// the user is not looking at are still working. One idle row keeps the dot legend honest.
export const profiles = [
  { id: 'pr1', name: 'Main account', viewed: true, createdAt: ago(60 * 24 * 90), buying: true, selling: true },
  { id: 'pr2', name: 'Knives & gloves', viewed: false, createdAt: ago(60 * 24 * 40), buying: true, selling: true },
  { id: 'pr3', name: 'Cases', viewed: false, createdAt: ago(60 * 24 * 12), buying: true, selling: false },
  { id: 'pr4', name: 'Test bench', viewed: false, createdAt: ago(60 * 24 * 3), buying: false, selling: false }
];

const avatar = (hex: string) =>
  `data:image/svg+xml;base64,${btoa(`<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32"><rect width="32" height="32" rx="4" fill="${hex}"/></svg>`)}`;

// Steam titles a trade confirmation with the partner's persona and describes it as what each side gives up. Left null
// every row renders the "Unknown sender" fallback, which is what a confirmation looks like when Steam told us nothing -
// not what the user sees, and these mocks are what the published docs screenshots are taken from.
const confirmed = (
  tradeOfferId: string,
  persona: string,
  summary: string,
  hex: string,
  partner: string,
  direction: 'in' | 'out',
  resolution: string,
  minutes: number
) => ({
  tradeOfferId,
  kind: 'trade',
  headline: persona,
  summary,
  icon: avatar(hex),
  partner,
  direction,
  game: 'Cs2',
  status: 'confirmed',
  resolution,
  updatedAt: ago(minutes)
});

export const tradeLog = [
  confirmed(
    '7284119503',
    'sixtiesinsects9x',
    'You will receive AWP | Dragon Lore (Field-Tested), You will give up nothing',
    '#2f6f4e',
    '76561198000000102',
    'in',
    'auto',
    2
  ),
  confirmed(
    '7284118776',
    'sixtiesinsects9x',
    'You will give up M4A4 | Howl (Minimal Wear), You will receive nothing',
    '#2f6f4e',
    '76561198000000102',
    'out',
    'auto',
    9
  ),
  confirmed(
    '7284117340',
    'quietcarbon',
    'You will receive ★ Karambit | Doppler (Factory New), You will give up nothing',
    '#3b5f8a',
    '76561198000000105',
    'in',
    'auto',
    23
  ),
  confirmed(
    '7284115902',
    'lowball_larry',
    'You will give up AK-47 | Redline (Field-Tested), You will receive nothing',
    '#8a5a3b',
    '76561198000000103',
    'out',
    'manual',
    51
  )
];

// A confirmation the app could NOT match to a market trade: it is held, never auto-confirmed, and
// waits for the user to allow or deny it. Used for the manual-review docs shots.
export const heldTradeLog = [
  // Held rows keep the fallback deliberately: an unmatched confirmation is exactly the case where nothing named it.
  {
    tradeOfferId: '7284120817',
    kind: 'trade',
    headline: null,
    summary: null,
    icon: null,
    partner: null,
    direction: 'in',
    game: 'Cs2',
    status: 'unmatched_held',
    resolution: null,
    updatedAt: ago(3)
  },
  ...tradeLog
];

// Steam's own description of a pending confirmation. The long item list is deliberate: it is what the
// review row has to truncate.
export const pendingConfirmations = [
  {
    tradeOfferId: '7284120817',
    headline: 'Trade with SkinBaron_Trader_2019',
    summary: [
      'AWP | Dragon Lore (Field-Tested)',
      '★ Karambit | Doppler (Factory New)',
      'AK-47 | Case Hardened (Minimal Wear)'
    ],
    icon: null,
    createdAt: ago(3)
  }
];

// What Steam actually sends for a Community Market purchase: type 12, no partner, no game - the headline,
// summary and icon are the only things identifying it.
export const marketHeldTradeLog = [
  {
    tradeOfferId: '8448832057995040630',
    kind: 'market',
    headline: 'Community Market',
    summary: 'Purchase confirmation needed',
    icon: 'data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIzMiIgaGVpZ2h0PSIzMiI+PHJlY3Qgd2lkdGg9IjMyIiBoZWlnaHQ9IjMyIiBmaWxsPSIjMWU3YTUwIi8+PC9zdmc+',
    partner: null,
    direction: null,
    game: null,
    status: 'unmatched_held',
    resolution: null,
    updatedAt: ago(1)
  },
  ...tradeLog
];

export const marketPendingConfirmations = [
  {
    tradeOfferId: '8448832057995040630',
    headline: 'Community Market',
    summary: ['Purchase confirmation needed'],
    icon: 'data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIzMiIgaGVpZ2h0PSIzMiI+PHJlY3Qgd2lkdGg9IjMyIiBoZWlnaHQ9IjMyIiBmaWxsPSIjMWU3YTUwIi8+PC9zdmc+',
    createdAt: ago(1)
  }
];

const owned = (marketHashName: string, count: number) => ({
  operator: 'tm',
  ref: 'Cs2',
  group: 'CS2',
  marketHashName,
  count,
  imageUrl: image(marketHashName)
});

// The listing picker offers what is owned *and not already listed*, so these have to outnumber sellItems or the dialog
// renders its empty state - which is what the published sell-item-dialog screenshot used to show. The first three are
// deliberately also on the sell list, so the filtering itself stays covered.
export const inventory = [
  owned('M4A4 | Howl (Minimal Wear)', 1),
  owned('★ Butterfly Knife | Fade (Factory New)', 1),
  owned('AK-47 | Case Hardened (Minimal Wear)', 3),
  owned('AWP | Asiimov (Field-Tested)', 2),
  owned('USP-S | Kill Confirmed (Factory New)', 1),
  owned('Glock-18 | Fade (Factory New)', 1)
];

export interface MockOverrides {
  settings?: Partial<typeof settings>;
  botStatus?: Partial<typeof botStatus>;
  steamStatus?: Partial<typeof steamStatus>;
  operators?: typeof operators;
  profiles?: typeof profiles;
  tradeLog?: typeof tradeLog;
  pendingConfirmations?: typeof pendingConfirmations;
  update?: Record<string, unknown>;
  purchases?: typeof purchases;
}

export async function mockApi(page: Page, overrides: MockOverrides = {}) {
  const appSettings = { ...settings, ...overrides.settings };
  const bot = { ...botStatus, ...overrides.botStatus };
  const steam = { ...steamStatus, ...overrides.steamStatus };
  const venues = overrides.operators ?? operators;
  const trades = overrides.tradeLog ?? tradeLog;
  const confirmations = overrides.pendingConfirmations ?? pendingConfirmations;

  await page.route('**/api/**', async (route) => {
    const url = route.request().url();
    const json = (body: unknown) =>
      route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });

    if (url.includes('/api/update/apply')) return json(false);
    if (url.includes('/api/update')) return json({ current: '1.4.2', version: null, notes: null, ...overrides.update });
    if (url.includes('/api/bot/status')) return json(bot);
    if (url.includes('/api/bot/balance')) return json({ amount: 4187.62, currency: 'usd' });
    if (url.includes('/api/bot/purchases')) return json(overrides.purchases ?? purchases);
    if (url.includes('/api/settings')) return json(appSettings);
    if (url.includes('/api/profiles')) return json(overrides.profiles ?? profiles);
    // Order matters: the venue's own row and the link resolver both live under /api/operators.
    if (url.includes('/api/operators/resolve')) return route.fulfill({ status: 204 });
    if (url.includes('/api/operators/tm')) return json(venues[0]);
    if (url.includes('/api/operators')) return json(venues);
    if (url.includes('/api/buying/market')) return json(buyMarket);
    if (url.includes('/api/buying/item-info')) return json(null);
    if (url.endsWith('/api/buying')) return json(buyItems);
    if (url.includes('/api/selling/market')) return json(sellMarket);
    if (url.includes('/api/selling/inventory')) return json(inventory);
    if (url.endsWith('/api/selling')) return json(sellItems);
    if (url.includes('/api/steam/status')) return json(steam);
    if (url.includes('/api/steam/login-code')) return json({ code: 'K4NQ7', secondsRemaining: 21 });
    if (url.includes('/api/steam/login/qr')) return json({ challengeUrl: 'https://s.team/q/1/9876543210123456789' });
    if (url.includes('/api/steam/login/poll')) return json({ completed: false, newChallengeUrl: null, expired: false });
    if (url.includes('/api/steam/authenticator/add')) return json({ channel: 'email', phoneHint: '' });
    if (url.includes('/api/steam/revocation-code')) return json({ code: 'R47KQ2X9' });
    if (url.includes('/api/steam/confirmations/pending')) return json(confirmations);
    if (url.includes('/api/trade-log')) return json(trades);
    return json({});
  });
}

// Item art streams from the market CDN; without it the rows capture as empty thumbnails.
export async function settle(page: Page) {
  await page.waitForLoadState('networkidle').catch(() => undefined);
  await page.waitForTimeout(600);
}

// Panels and dialogs all render inside a `rounded-card` box titled by a heading, so this crops the
// shot to the thing being explained instead of the whole 1280px window.
export function cardFor(page: Page, heading: string | RegExp) {
  return page
    .getByRole('heading', { name: heading })
    .locator('xpath=ancestor::div[contains(@class,"rounded-card")][1]');
}
