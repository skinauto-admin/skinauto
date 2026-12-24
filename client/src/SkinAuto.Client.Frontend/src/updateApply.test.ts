import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { respond } from './test/http';
import { server } from './test/server';
import { useUpdateApply } from './updateApply';

afterEach(() => {
  useUpdateApply.setState({ applying: false });
});

describe('useUpdateApply', () => {
  it('stays applying when the service drops the request, because that is the restart', async () => {
    let requests = 0;
    server.use(
      http.post('/api/update/apply', () => {
        requests++;
        return HttpResponse.error();
      })
    );

    useUpdateApply.getState().apply();
    await vi.waitFor(() => expect(requests).toBe(1));

    await expect(
      vi.waitFor(() => expect(useUpdateApply.getState().applying).toBe(false), { timeout: 100 })
    ).rejects.toThrow();
  });

  it('clears when the service answers that nothing was applied', async () => {
    respond('/api/update/apply', false, 'post');

    useUpdateApply.getState().apply();

    await vi.waitFor(() => expect(useUpdateApply.getState().applying).toBe(false));
  });
});
