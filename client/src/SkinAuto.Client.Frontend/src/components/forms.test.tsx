import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { STEAM_GUARD } from './sending/steamGuard';
import i18n from '../i18n';
import { renderWithClient } from '../test/renderWithClient';
import { server } from '../test/server';
import { capture, fail, respond } from '../test/http';
import { ConnectSteam } from './sending/ConnectSteam';
import { LinkAuthenticator } from './sending/LinkAuthenticator';
import { ProfileNameDialog } from './profiles/ProfileNameDialog';

const t = (key: string, options: Record<string, unknown> = {}) => i18n.t(key, options);

afterEach(cleanup);

async function openPasswordTab() {
  renderWithClient(<ConnectSteam />);
  await userEvent.click(screen.getByRole('tab', { name: t('sending.wizard.login.credentialsTab') }));
}

describe('Steam sign-in with a password', () => {
  it('cannot be submitted until both the account and the password are filled', async () => {
    const sent = capture('/api/steam/login/credentials', 'post', { guards: [] });
    await openPasswordTab();
    const signIn = screen.getByRole('button', { name: t('sending.wizard.login.submit') });

    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.account')), 'trader');
    expect(signIn).toBeDisabled();
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.password')), '{Enter}');

    expect(sent).toHaveLength(0);
  });

  it('sends exactly what was typed', async () => {
    const sent = capture('/api/steam/login/credentials', 'post', { guards: [STEAM_GUARD.emailCode] });
    await openPasswordTab();

    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.account')), 'trader');
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.password')), 'hunter2{Enter}');

    await waitFor(() => expect(sent).toEqual([{ account: 'trader', password: 'hunter2' }]));
  });

  it('shows Steam refusing the password and keeps the form', async () => {
    fail('/api/steam/login/credentials', 'Wrong account name or password.', 400, 'post');
    await openPasswordTab();

    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.account')), 'trader');
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.password')), 'wrong{Enter}');

    expect(await screen.findByText('Wrong account name or password.')).toBeInTheDocument();
    expect(screen.getByLabelText(t('sending.wizard.login.account'))).toHaveValue('trader');
  });

  it('asks for the guard code, refuses an empty one, and sends it on the channel Steam asked for', async () => {
    respond('/api/steam/login/credentials', { guards: [STEAM_GUARD.deviceCode] }, 'post');
    const codes = capture('/api/steam/login/guard-code', 'post');
    respond('/api/steam/login/poll', { completed: false, newChallengeUrl: null, expired: false, refused: null });
    await openPasswordTab();
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.account')), 'trader');
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.password')), 'hunter2{Enter}');

    const verify = await screen.findByRole('button', { name: t('sending.wizard.login.guardSubmit') });
    expect(verify).toBeDisabled();
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.guardCode')), 'F4K3C{Enter}');

    await waitFor(() => expect(codes).toEqual([{ channel: STEAM_GUARD.deviceCode, code: 'F4K3C' }]));
  });

  it('shows a refused guard code and lets the user type another', async () => {
    respond('/api/steam/login/credentials', { guards: [STEAM_GUARD.emailCode] }, 'post');
    fail('/api/steam/login/guard-code', 'That code is not valid.', 400, 'post');
    await openPasswordTab();
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.account')), 'trader');
    await userEvent.type(screen.getByLabelText(t('sending.wizard.login.password')), 'hunter2{Enter}');

    await userEvent.type(await screen.findByLabelText(t('sending.wizard.login.guardCode')), 'WRONG{Enter}');

    expect(await screen.findByText('That code is not valid.')).toBeInTheDocument();
    expect(screen.getByLabelText(t('sending.wizard.login.guardCode'))).toBeEnabled();
  });
});

describe('Linking the authenticator', () => {
  async function reachActivationCode() {
    respond('/api/steam/authenticator/add', { channel: 'sms', phoneHint: '••42' }, 'post');
    renderWithClient(<LinkAuthenticator />);
    await userEvent.click(screen.getByRole('button', { name: t('sending.link.start') }));
    await userEvent.click(screen.getByRole('checkbox', { name: t('sending.wizard.consent.acknowledge') }));
    await userEvent.click(screen.getByRole('button', { name: t('sending.wizard.add.begin') }));
    return screen.findByLabelText(t('sending.wizard.add.activationCode'));
  }

  it('says where the activation code went', async () => {
    await reachActivationCode();

    expect(screen.getByText(t('sending.wizard.add.sms', { hint: '••42' }))).toBeInTheDocument();
  });

  it('cannot finish without an activation code', async () => {
    await reachActivationCode();

    expect(screen.getByRole('button', { name: t('sending.wizard.add.finalize') })).toBeDisabled();
  });

  it('sends the activation code and shows a refusal', async () => {
    const field = await reachActivationCode();
    server.use(
      http.post('/api/steam/authenticator/finalize', async ({ request }) => {
        const body = (await request.json()) as { activationCode: string };
        return body.activationCode === '12345'
          ? HttpResponse.json({ title: 'Error', detail: 'Steam rejected that activation code.' }, { status: 400 })
          : HttpResponse.json({ finalized: true });
      })
    );

    await userEvent.type(field, '12345');
    await userEvent.click(screen.getByRole('button', { name: t('sending.wizard.add.finalize') }));

    expect(await screen.findByText('Steam rejected that activation code.')).toBeInTheDocument();
  });

  it('shows why the authenticator could not be added', async () => {
    fail('/api/steam/authenticator/add', 'This account already has an authenticator.', 409, 'post');
    renderWithClient(<LinkAuthenticator />);
    await userEvent.click(screen.getByRole('button', { name: t('sending.link.start') }));
    await userEvent.click(screen.getByRole('checkbox', { name: t('sending.wizard.consent.acknowledge') }));

    await userEvent.click(screen.getByRole('button', { name: t('sending.wizard.add.begin') }));

    expect(await screen.findByText('This account already has an authenticator.')).toBeInTheDocument();
  });
});

describe('Profile name dialog', () => {
  function renderDialog(over: Partial<React.ComponentProps<typeof ProfileNameDialog>> = {}) {
    const onSubmit = vi.fn();
    render(
      <ProfileNameDialog open title="Add profile" confirmLabel="Add" onSubmit={onSubmit} onClose={() => {}} {...over} />
    );
    return onSubmit;
  }

  it('cannot be submitted blank, even with spaces', async () => {
    const onSubmit = renderDialog();

    await userEvent.type(screen.getByLabelText(t('profiles.nameLabel')), '   {Enter}');

    expect(screen.getByRole('button', { name: 'Add' })).toBeDisabled();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('submits the trimmed name', async () => {
    const onSubmit = renderDialog();

    await userEvent.type(screen.getByLabelText(t('profiles.nameLabel')), '  Alt  {Enter}');

    expect(onSubmit).toHaveBeenCalledWith('Alt');
  });

  it('stops typing at the 40 characters the server allows', async () => {
    renderDialog();

    await userEvent.type(screen.getByLabelText(t('profiles.nameLabel')), 'x'.repeat(45));

    expect(screen.getByLabelText(t('profiles.nameLabel'))).toHaveValue('x'.repeat(40));
  });

  it('starts from the current name when renaming', () => {
    renderDialog({ initialName: 'Main', title: 'Rename', confirmLabel: 'Rename' });

    expect(screen.getByLabelText(t('profiles.nameLabel'))).toHaveValue('Main');
  });

  it('shows the server refusal and does not submit while pending', async () => {
    const onSubmit = renderDialog({
      error: 'You already have a profile called "Main".',
      pending: true,
      initialName: 'Main'
    });

    await userEvent.type(screen.getByLabelText(t('profiles.nameLabel')), '{Enter}');

    expect(screen.getByRole('alert')).toHaveTextContent('You already have a profile called "Main".');
    expect(onSubmit).not.toHaveBeenCalled();
  });
});
