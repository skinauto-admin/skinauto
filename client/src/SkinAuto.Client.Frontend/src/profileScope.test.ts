import { afterEach, describe, expect, it } from 'vitest';
import { profileKeyHash, setViewedProfile } from './profileScope';

afterEach(() => setViewedProfile(null));

describe('profileKeyHash', () => {
  it('caches profile data separately per profile', () => {
    setViewedProfile('p1');
    const first = profileKeyHash(['/api/operators']);
    setViewedProfile('p2');

    expect(profileKeyHash(['/api/operators'])).not.toBe(first);
  });

  it('shares account data across profiles', () => {
    setViewedProfile('p1');
    const first = profileKeyHash(['/api/update']);
    setViewedProfile('p2');

    expect(profileKeyHash(['/api/update'])).toBe(first);
  });
});
