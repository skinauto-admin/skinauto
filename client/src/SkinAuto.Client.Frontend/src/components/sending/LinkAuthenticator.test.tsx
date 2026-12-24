import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { getGetSteamStatusQueryKey } from '../../api/generated/steam/steam';
import { capture, fail, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { LinkAuthenticator } from './LinkAuthenticator';

afterEach(cleanup);

const start = async () => {
  await userEvent.click(screen.getByRole('button', { name: 'Enable auto-confirm' }));
  await userEvent.click(screen.getByLabelText('I understand and accept the risk'));
};

describe('LinkAuthenticator', () => {
  it('gates on consent, adds the authenticator, and finalizes', async () => {
    respond('/api/steam/authenticator/add', { channel: 'email', phoneHint: '' }, 'post');
    const finalize = capture('/api/steam/authenticator/finalize', 'post', { finalized: true });
    const { queryClient } = renderWithClient(<LinkAuthenticator />);
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries');

    await start();
    await userEvent.click(screen.getByRole('button', { name: 'Send activation code' }));

    expect(await screen.findByText(/Steam emailed an activation code/)).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Activation code'), '55555');
    await userEvent.click(screen.getByRole('button', { name: 'Activate' }));

    await waitFor(() => expect(finalize).toEqual([{ activationCode: '55555' }]));
    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: getGetSteamStatusQueryKey() }));
  });

  it('requires the consent checkbox before adding', async () => {
    respond('/api/steam/authenticator/add', { channel: 'email', phoneHint: '' }, 'post');
    renderWithClient(<LinkAuthenticator />);

    await userEvent.click(screen.getByRole('button', { name: 'Enable auto-confirm' }));

    expect((screen.getByRole('button', { name: 'Send activation code' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('tells the user to remove an existing authenticator, and goes back to the import option', async () => {
    renderWithClient(<LinkAuthenticator />);

    await userEvent.click(screen.getByRole('button', { name: 'Enable auto-confirm' }));
    expect(screen.getByText(/Remove any existing Steam Guard authenticator first/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Back' }));
    expect(screen.getByRole('button', { name: 'Import .maFile instead' })).toBeInTheDocument();
  });

  it('starts over after going back: consent unticked and the old error gone', async () => {
    fail('/api/steam/authenticator/add', 'This Steam account already has a mobile authenticator.', 500, 'post');
    renderWithClient(<LinkAuthenticator />);

    await start();
    await userEvent.click(screen.getByRole('button', { name: 'Send activation code' }));
    expect(await screen.findByText('This Steam account already has a mobile authenticator.')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Back' }));
    await userEvent.click(screen.getByRole('button', { name: 'Enable auto-confirm' }));

    expect(screen.getByLabelText('I understand and accept the risk')).not.toBeChecked();
    expect(screen.queryByText('This Steam account already has a mobile authenticator.')).not.toBeInTheDocument();
  });

  it('shows a retry hint when finalize needs another code', async () => {
    respond('/api/steam/authenticator/add', { channel: 'sms', phoneHint: '99' }, 'post');
    respond('/api/steam/authenticator/finalize', { finalized: false }, 'post');
    renderWithClient(<LinkAuthenticator />);

    await start();
    await userEvent.click(screen.getByRole('button', { name: 'Send activation code' }));
    expect(await screen.findByText(/Steam texted an activation code/)).toBeInTheDocument();

    await userEvent.type(screen.getByLabelText('Activation code'), '00000');
    await userEvent.click(screen.getByRole('button', { name: 'Activate' }));

    expect(await screen.findByText('That window closed — enter the latest code and try again.')).toBeInTheDocument();
  });
});
