import { queryOptions } from '@tanstack/react-query';
import { getBuyingItemInfo, getGetBuyingItemInfoQueryKey } from '../../api/generated/buying/buying';
import type { BuyItemResponseOperator, InventoryGroupResponse } from '../../api/generated/model';
import { getGetOperatorsResolveQueryKey, getOperatorsResolve } from '../../api/generated/operators/operators';

// Shared by an editor and the draft list beside it, so the row's status and the form read one request, not two.
export const resolveQuery = (link: string) =>
  queryOptions({
    queryKey: getGetOperatorsResolveQueryKey({ link }),
    // 204 for a link no venue claims; null rather than undefined, which a query may not hold.
    queryFn: async ({ signal }) => (await getOperatorsResolve({ link }, { signal })) ?? null,
    enabled: link.length > 0,
    staleTime: 60_000,
    // A venue's refusal of a link is a verdict, not a blip: retrying it three times with backoff only buys the user
    // seven seconds of an empty form before the reason they need appears.
    retry: false
  });

export interface ItemKey {
  operator: BuyItemResponseOperator;
  hashName: string;
  ref: string | null;
}

// The query string drops a missing ref rather than sending "null".
const itemInfoParams = (item: ItemKey) => ({
  operator: item.operator,
  hashName: item.hashName,
  ref: item.ref || undefined
});

export const itemInfoQuery = (item: ItemKey | null) =>
  queryOptions({
    queryKey: getGetBuyingItemInfoQueryKey(item ? itemInfoParams(item) : undefined),
    queryFn: async ({ signal }) => (await getBuyingItemInfo(itemInfoParams(item!), { signal })) ?? null,
    enabled: item !== null,
    staleTime: 60_000
  });

export type InventoryGroup = InventoryGroupResponse;

export const groupKey = (g: Pick<InventoryGroupResponse, 'operator' | 'ref' | 'marketHashName'>) =>
  `${g.operator}|${g.ref ?? ''}|${g.marketHashName}`;
