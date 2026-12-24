import { hashKey, type QueryKey } from '@tanstack/react-query';

// The account's, not a profile's: one cache entry whichever profile is on screen.
// The generated query keys are the request paths. Spelled out rather than imported: the fetcher reads this module.
const AccountWide = new Set<unknown>(['/api/profiles', '/api/update']);

let viewed: string | null = null;

export const viewedProfile = () => viewed;

// Set by the shell from the profile list before it renders anything profile-scoped.
export function setViewedProfile(id: string | null) {
  viewed = id;
}

// Every profile-scoped query is cached per profile, so switching back shows that profile's last data at once while it
// refreshes - and never another profile's. Partial-key invalidation still matches every profile's copy.
export const profileKeyHash = (queryKey: QueryKey) =>
  hashKey(AccountWide.has(queryKey[0]) ? queryKey : [viewed, ...queryKey]);
