import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';

const navigate = vi.fn();

vi.mock('@tanstack/react-router', () => ({
  Link: (props: { children?: unknown }) => <a href="#">{props.children as never}</a>,
  useNavigate: () => navigate
}));

import type { ProfileResponse } from '../../api/generated/model';
import { getGetProfilesQueryKey } from '../../api/generated/profiles/profiles';
import { profile as profileFixture } from '../../test/fixtures';
import { capture, fail, hang, respond } from '../../test/http';
import { server } from '../../test/server';
import { ProfileSelector } from './ProfileSelector';

afterEach(() => {
  cleanup();
  navigate.mockReset();
});

const profile = (over: Partial<ProfileResponse> = {}): ProfileResponse =>
  profileFixture({ id: 'p1', createdAt: '2026-01-01T00:00:00Z', ...over });

function renderSelector(profiles: ProfileResponse[]) {
  respond('/api/profiles', profiles);
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const view = render(
    <QueryClientProvider client={queryClient}>
      <ProfileSelector />
    </QueryClientProvider>
  );
  return { ...view, queryClient };
}

const openMenu = async () => userEvent.click(await screen.findByRole('button', { name: 'Switch profile' }));

describe('ProfileSelector', () => {
  it('shows the viewed profile', async () => {
    renderSelector([profile(), profile({ id: 'p2', name: 'Second', viewed: false })]);

    expect(await screen.findByText('Main')).toBeInTheDocument();
  });

  // The only place the user can see that a profile they are not looking at is trading.
  it('marks a profile that is trading while another is on screen', async () => {
    renderSelector([profile(), profile({ id: 'p2', name: 'Second', viewed: false, buying: true })]);

    await openMenu();

    expect(screen.getAllByRole('status', { name: 'Trading' })).toHaveLength(1);
    expect(screen.getAllByRole('status', { name: 'Not trading' }).length).toBeGreaterThan(0);
  });

  it('switches the viewed profile', async () => {
    const views = capture('/api/profiles/p2/view', 'post', profile({ id: 'p2', name: 'Second' }));
    renderSelector([profile(), profile({ id: 'p2', name: 'Second', viewed: false })]);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitemradio', { name: /Second/ }));

    await waitFor(() => expect(views).toHaveLength(1));
  });

  // The viewed flag is what remounts the shell under the new profile's cache, so it flips at once, not after a refetch.
  it('marks the new profile viewed in the cache as soon as the switch succeeds', async () => {
    const views = capture('/api/profiles/p2/view', 'post', profile({ id: 'p2', name: 'Second' }));
    const { queryClient } = renderSelector([profile(), profile({ id: 'p2', name: 'Second', viewed: false })]);
    await openMenu();
    hang('/api/profiles');

    await userEvent.click(screen.getByRole('menuitemradio', { name: /Second/ }));

    await waitFor(() => expect(views).toHaveLength(1));
    await waitFor(() =>
      expect(queryClient.getQueryData<ProfileResponse[]>(getGetProfilesQueryKey())?.find((p) => p.viewed)?.id).toBe(
        'p2'
      )
    );
  });

  // A new profile holds no Steam account, so leaving the user where they were would leave them on a screen with nothing
  // in it.
  it('lands on Steam after adding a profile', async () => {
    respond('/api/profiles', profile({ id: 'p2', name: 'Second' }), 'post');
    respond('/api/profiles/p2/view', profile({ id: 'p2', name: 'Second' }), 'post');
    renderSelector([profile()]);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Add profile' }));
    await userEvent.type(screen.getByLabelText('Profile name'), 'Second');
    await userEvent.click(screen.getByRole('button', { name: 'Create profile' }));

    await waitFor(() => expect(navigate).toHaveBeenCalledWith({ to: '/steam' }));
  });

  it('reports a name the account already uses', async () => {
    fail('/api/profiles', 'You already have a profile called "Main".', 409, 'post');
    renderSelector([profile()]);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Add profile' }));
    await userEvent.type(screen.getByLabelText('Profile name'), 'Main');
    await userEvent.click(screen.getByRole('button', { name: 'Create profile' }));

    expect(await screen.findByText('You already have a profile called "Main".')).toBeInTheDocument();
  });

  // The revocation code goes with the profile, so the delete is gated on typing the name rather than on one click.
  it('refuses to delete until the profile name is typed back', async () => {
    const removals = capture('/api/profiles/p1', 'delete');
    renderSelector([profile(), profile({ id: 'p2', name: 'Second', viewed: false })]);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Delete' }));

    const confirm = screen.getByRole('button', { name: 'Delete profile' });
    expect(confirm).toHaveProperty('disabled', true);
    expect(screen.getByText(/revocation code/)).toBeInTheDocument();

    await userEvent.type(screen.getByLabelText('Type Main to confirm.'), 'Main');
    await userEvent.click(screen.getByRole('button', { name: 'Delete profile' }));

    await waitFor(() => expect(removals).toHaveLength(1));
  });

  it('keeps the dialog open and says why when the profile is still trading', async () => {
    fail('/api/profiles/p1', "Stop this profile's bot before deleting it.", 409, 'delete');
    renderSelector([profile(), profile({ id: 'p2', name: 'Second', viewed: false })]);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Delete' }));
    await userEvent.type(screen.getByLabelText('Type Main to confirm.'), 'Main');
    await userEvent.click(screen.getByRole('button', { name: 'Delete profile' }));

    expect((await screen.findByRole('alert')).textContent).toContain("Stop this profile's bot before deleting it.");
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });

  // The dialogs are keyed by the profile they were opened for, so a delete that closed only once the refetch finished
  // remounted this one against the profile that was left - a second confirmation nobody asked for.
  it('closes the delete dialog as soon as the delete succeeds, not when the list refetches', async () => {
    capture('/api/profiles/p1', 'delete');
    let reads = 0;
    server.use(
      // Every later read hangs, standing in for a refetch that has not come back yet.
      http.get('/api/profiles', () =>
        reads++ === 0
          ? HttpResponse.json([profile(), profile({ id: 'p2', name: 'Second', viewed: false })])
          : new Promise<Response>(() => {})
      )
    );
    const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={queryClient}>
        <ProfileSelector />
      </QueryClientProvider>
    );

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Delete' }));
    await userEvent.type(screen.getByLabelText('Type Main to confirm.'), 'Main');
    await userEvent.click(screen.getByRole('button', { name: 'Delete profile' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('renames the viewed profile', async () => {
    const renames = capture('/api/profiles/p1', 'put', profile({ name: 'Renamed' }));
    renderSelector([profile()]);

    await openMenu();
    await userEvent.click(screen.getByRole('menuitem', { name: 'Rename' }));
    await userEvent.clear(screen.getByLabelText('Profile name'));
    await userEvent.type(screen.getByLabelText('Profile name'), 'Renamed');
    await userEvent.click(screen.getByRole('button', { name: 'Rename' }));

    await waitFor(() => expect(renames).toEqual([{ name: 'Renamed' }]));
  });
});
