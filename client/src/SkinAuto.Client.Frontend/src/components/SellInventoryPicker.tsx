import { useQueryClient } from '@tanstack/react-query';
import { useVirtualizer } from '@tanstack/react-virtual';
import { useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { SellItemResponseOperator } from '../api/generated/model';
import {
  getGetSellingInventoryQueryKey,
  getSellingInventory,
  useGetSelling,
  useGetSellingInventory
} from '../api/generated/selling/selling';
import { operatorName } from '../operators';
import { groupKey, type InventoryGroup } from './drafts/itemQueries';
import { IconRefresh } from './icons';
import { OperatorChip } from './operators/OperatorChip';
import { Input } from './ui/Field';
import { ItemThumb } from './ui/ItemThumb';
import { cn } from './ui/utils';

interface SellInventoryPickerProps {
  picked: ReadonlySet<string>;
  onToggle: (group: InventoryGroup) => void;
}

// The inventory to list from, several at a time. Kept mounted while the user edits what they picked, so the filters and
// the scroll position are where they left them when they come back for more.
export function SellInventoryPicker({ picked, onToggle }: SellInventoryPickerProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState('');
  // One venue at a time: a listing belongs to exactly one market, and a mixed list is how a market.com copy gets mistaken
  // for the Steam one. null means "not chosen yet", which resolves to the first venue holding anything.
  const [venue, setVenue] = useState<SellItemResponseOperator | null>(null);
  // null is every game. Kept per venue visit: switching market resets it, since the other market may not hold that game.
  const [game, setGame] = useState<string | null>(null);

  // Stale-while-revalidate on purpose: reopening the dialog paints the inventory it showed last time and refetches
  // behind it, so a new copy appears without the user waiting on a paged, rate-limited read. gcTime outlives the
  // default 5 minutes because otherwise the cache is dropped between openings and every open is a cold one. This query
  // is the venue overview - every venue, no forced refresh - and is what the tab counts are drawn from.
  const inventory = useGetSellingInventory(undefined, { query: { staleTime: 30_000, gcTime: 30 * 60_000 } });

  // The sell list, to take what is already listed out of the picker. Offering a copy and then refusing it makes the user
  // discover the rule by hitting it; not offering it says the same thing without the dead end.
  const selling = useGetSelling({ query: { staleTime: 30_000 } });

  const listed = useMemo(() => new Set((selling.data ?? []).map(groupKey)), [selling.data]);

  const available = useMemo(
    () => (inventory.data ?? []).filter((g) => !listed.has(groupKey(g))),
    [inventory.data, listed]
  );

  // Venues that actually hold something listable, with what they hold: a tab per venue is only worth its space when the
  // count behind it is real, and the number is what tells the user where their items are.
  const venues = useMemo(() => {
    const counts = new Map<SellItemResponseOperator, number>();
    for (const group of available) {
      counts.set(group.operator, (counts.get(group.operator) ?? 0) + group.count);
    }
    // Most-held venue first, so the default tab is where the user actually has items rather than whichever venue sorts
    // first alphabetically. Id breaks ties, so the order is stable between renders.
    return [...counts.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]));
  }, [available]);

  // Derived rather than an effect: the default is "whichever venue has items", and it must follow the data arriving.
  const activeVenue = venue ?? venues[0]?.[0] ?? null;

  // market.com serves a cached mirror of the Steam inventory, so a freshly deposited item is invisible until the venue
  // is told to re-read. This refreshes only the venue the user is about to list from, keyed by it so switching tabs
  // triggers a new refresh; the server throttles the actual re-read, so opening the dialog repeatedly stays cheap and
  // the user never waits on it - the overview paints first and this fills in behind it.
  const refreshParams = { operator: activeVenue ?? undefined, refresh: true };
  const refreshed = useGetSellingInventory(refreshParams, {
    query: { enabled: activeVenue !== null, staleTime: 30_000, gcTime: 30 * 60_000 }
  });

  // The button beside the picker: a user who just deposited an item wants it now, not after the server's re-read
  // throttle elapses, so this forces the re-read and writes the result into the same query the picker reads. isFetching
  // drives the spinner, so the affordance matches what actually happens.
  const refreshInventory = async () => {
    if (activeVenue === null) {
      return;
    }

    const fresh = await queryClient.fetchQuery({
      queryKey: getGetSellingInventoryQueryKey(refreshParams),
      queryFn: () => getSellingInventory({ ...refreshParams, force: true }),
      staleTime: 0
    });
    queryClient.setQueryData(getGetSellingInventoryQueryKey(refreshParams), fresh);
    // Exact: the overview's key is a prefix of the refreshed venue's, which was just written and must not refetch.
    await queryClient.invalidateQueries({ queryKey: getGetSellingInventoryQueryKey(), exact: true });
  };

  const unlisted = useMemo(() => {
    // The active venue's groups come from the fresh re-read once it arrives; every other venue, and the moment before it
    // arrives, from the overview. This is what surfaces a just-deposited market.com item without the user waiting.
    const forActive =
      refreshed.data !== undefined && activeVenue !== null
        ? refreshed.data.filter((g) => g.operator === activeVenue)
        : available.filter((g) => g.operator === activeVenue);
    return forActive.filter((g) => !listed.has(groupKey(g)));
  }, [available, refreshed.data, listed, activeVenue]);

  // The games this venue holds, most-held first, like the venue tabs. group is the game's label on both venues.
  const games = useMemo(() => {
    const counts = new Map<string, number>();
    for (const g of unlisted) {
      if (g.group) {
        counts.set(g.group, (counts.get(g.group) ?? 0) + g.count);
      }
    }
    return [...counts.entries()].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]));
  }, [unlisted]);

  const groups = useMemo(() => {
    const inGame = game === null ? unlisted : unlisted.filter((g) => g.group === game);
    const q = search.trim().toLowerCase();
    return q.length === 0
      ? inGame
      : inGame.filter((g) => `${g.marketHashName} ${g.group ?? ''}`.toLowerCase().includes(q));
  }, [unlisted, game, search]);
  const pickerScrollRef = useRef<HTMLDivElement>(null);
  // TanStack Virtual returns non-memoizable functions by design; the React Compiler can't optimize it, which is
  // expected and harmless here (we don't pass the virtualizer's functions into other memoized components).
  // eslint-disable-next-line react-hooks/incompatible-library
  const pickerVirtualizer = useVirtualizer({
    count: groups.length,
    getScrollElement: () => pickerScrollRef.current,
    estimateSize: () => 64,
    getItemKey: (index) => groupKey(groups[index]),
    overscan: 8
  });

  return (
    <div className="space-y-3">
      <div>
        <p className="text-sm font-medium text-ink">{t('selling.dialog.pickerTitle')}</p>
        <p className="text-xs text-muted">{t('selling.dialog.pickerHint')}</p>
      </div>
      {venues.length > 1 && (
        <div
          role="radiogroup"
          aria-label={t('selling.dialog.venueFilter')}
          className="flex gap-1 rounded-control bg-surface-muted p-1"
        >
          {venues.map(([id, count]) => (
            <button
              key={id}
              type="button"
              role="radio"
              aria-checked={id === activeVenue}
              onClick={() => {
                setVenue(id);
                setGame(null);
              }}
              className={cn(
                'flex flex-1 items-center justify-center gap-1.5 rounded-control px-2.5 py-1.5 text-xs font-medium transition-colors',
                id === activeVenue ? 'bg-surface text-ink shadow-soft' : 'text-muted hover:text-ink-soft'
              )}
            >
              {operatorName(id, t)}
              <span className="tabular-nums text-[10px] text-muted">{count}</span>
            </button>
          ))}
        </div>
      )}
      {games.length > 1 && (
        <div role="radiogroup" aria-label={t('selling.dialog.gameFilter')} className="flex flex-wrap gap-1.5">
          {[[null, games.reduce((sum, [, count]) => sum + count, 0)] as const, ...games].map(([id, count]) => (
            <button
              key={id ?? 'all'}
              type="button"
              role="radio"
              aria-checked={id === game}
              onClick={() => setGame(id)}
              className={cn(
                'flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-xs font-medium transition-colors',
                id === game
                  ? 'border-primary bg-primary-soft text-primary'
                  : 'border-border bg-surface text-muted hover:text-ink-soft'
              )}
            >
              {id ?? t('selling.dialog.allGames')}
              <span className="tabular-nums text-[10px] opacity-75">{count}</span>
            </button>
          ))}
        </div>
      )}
      <div className="flex items-center gap-2">
        <Input
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          placeholder={t('selling.dialog.searchPlaceholder')}
        />
        <button
          type="button"
          onClick={() => void refreshInventory().catch(() => {})}
          disabled={activeVenue === null || refreshed.isFetching}
          title={t('selling.dialog.refreshHint')}
          aria-label={t('selling.dialog.refresh')}
          className="flex h-9 w-9 shrink-0 items-center justify-center rounded-control border border-border bg-surface text-muted outline-none transition-colors hover:text-ink focus-visible:border-primary focus-visible:ring-2 focus-visible:ring-ring/40 disabled:pointer-events-none disabled:opacity-50"
        >
          <IconRefresh className={cn('h-4 w-4', refreshed.isFetching && 'motion-safe:animate-spin')} />
        </button>
      </div>
      {inventory.isLoading ? (
        <p className="py-6 text-center text-sm text-muted">{t('loading')}</p>
      ) : groups.length === 0 ? (
        <p className="py-6 text-center text-sm text-muted">
          {(inventory.data ?? []).length === 0
            ? t('selling.dialog.pickerEmpty')
            : available.length === 0
              ? t('selling.dialog.allListed')
              : t('selling.dialog.noResults')}
        </p>
      ) : (
        <div ref={pickerScrollRef} className="max-h-[50vh] overflow-y-auto">
          <div className="relative" style={{ height: pickerVirtualizer.getTotalSize() }}>
            {pickerVirtualizer.getVirtualItems().map((vi) => {
              const group = groups[vi.index];
              const checked = picked.has(groupKey(group));
              return (
                <div
                  key={vi.key}
                  className="absolute left-0 top-0 w-full pb-2"
                  style={{ height: vi.size, transform: `translateY(${vi.start}px)` }}
                >
                  <label
                    className={cn(
                      'flex w-full cursor-pointer items-center gap-3 rounded-md border px-3 py-2 text-left transition-colors hover:bg-surface-muted',
                      checked ? 'border-primary bg-primary-soft/40' : 'border-border bg-surface hover:border-primary'
                    )}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => onToggle(group)}
                      aria-label={group.marketHashName}
                      className="h-3.5 w-3.5 shrink-0 accent-primary"
                    />
                    <ItemThumb src={group.imageUrl} hashName={group.marketHashName} size={40} />
                    <div className="min-w-0 flex-1">
                      <p className="truncate font-mono text-xs text-ink">{group.marketHashName}</p>
                      <span className="mt-0.5 flex flex-wrap items-center gap-1.5">
                        <OperatorChip operator={group.operator} group={group.group} />
                      </span>
                    </div>
                    <span className="flex shrink-0 items-center gap-1.5">
                      {group.locked > 0 && (
                        <span
                          className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
                          title={t('selling.dialog.lockedHint')}
                        >
                          {t('selling.dialog.lockedCount', { count: group.locked })}
                        </span>
                      )}
                      <span
                        className="rounded bg-surface-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted tabular-nums"
                        title={t('selling.dialog.owned')}
                      >
                        {t('selling.dialog.ownedCount', { count: group.count })}
                      </span>
                    </span>
                  </label>
                </div>
              );
            })}
          </div>
        </div>
      )}
    </div>
  );
}
