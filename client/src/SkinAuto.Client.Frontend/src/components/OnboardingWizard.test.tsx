import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';
import type { OperatorResponse, OperatorResponseStatus, SettingsResponse } from '../api/generated/model';
import { capture, hang, respond } from '../test/http';
import { renderWithClient } from '../test/renderWithClient';
import { OnboardingWizard } from './OnboardingWizard';
import { operator, settings as settingsFixture } from '../test/fixtures';

afterEach(cleanup);

const settings = (over: Partial<SettingsResponse> = {}): SettingsResponse =>
  settingsFixture({ steamConnected: false, ...over });

const venue = (status: OperatorResponseStatus): OperatorResponse => operator({ status });

function setup(over: Partial<SettingsResponse> = {}, status: OperatorResponseStatus = 'not_set_up') {
  respond('/api/settings', settings(over));
  const operatorReads = capture('/api/operators', 'get', [venue(status)]);
  renderWithClient(<OnboardingWizard />);
  return operatorReads;
}

describe('OnboardingWizard', () => {
  it('stays hidden once Steam and a venue are ready', async () => {
    const operatorReads = setup({ steamConnected: true }, 'ready');

    await waitFor(() => expect(operatorReads).not.toHaveLength(0));
    expect(screen.queryByText('Set up your bot')).not.toBeInTheDocument();
  });

  it('shows both steps independently, in any order', async () => {
    setup();

    expect(await screen.findByText('Set up your bot')).toBeInTheDocument();
    expect(screen.getByText('Steam account')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Generate QR code' })).toBeInTheDocument();
    expect(screen.getByText('A market to trade on')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Open Operators' })).toBeInTheDocument();
  });

  // The second step is a destination now, not an inline key field: one venue can want a key, another a consent step.
  it('marks the venue step done once a venue is ready', async () => {
    setup({}, 'ready');

    expect(await screen.findByText('A market is set up.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Open Operators' })).not.toBeInTheDocument();
  });

  // Start gates on Steam alone, so the wizard must let a Steam-only install finish.
  it('offers Done on Steam alone, with the market step marked optional', async () => {
    setup({ steamConnected: true });

    expect(await screen.findByRole('button', { name: 'Done' })).toBeInTheDocument();
    expect(screen.getByText('Optional')).toBeInTheDocument();
  });

  it('can be skipped, and saves that with the app rather than in the webview', async () => {
    const dismissals = capture('/api/settings/onboarding/dismiss', 'post');
    setup();

    await userEvent.click(await screen.findByRole('button', { name: 'Skip for now' }));

    expect(screen.queryByText('Set up your bot')).not.toBeInTheDocument();
    await waitFor(() => expect(dismissals).toHaveLength(1));
  });

  // The next launch: the app remembers, whatever port the UI is served on this time.
  it('stays hidden once dismissed', async () => {
    const operatorReads = setup({ onboardingDismissed: true });

    await waitFor(() => expect(operatorReads).not.toHaveLength(0));
    expect(screen.queryByText('Set up your bot')).not.toBeInTheDocument();
  });

  it('stays hidden for a set-up venue that needs attention', async () => {
    const operatorReads = setup({ steamConnected: true }, 'needs_attention');

    await waitFor(() => expect(operatorReads).not.toHaveLength(0));
    expect(screen.queryByText('Set up your bot')).not.toBeInTheDocument();
  });

  // market.com can take seconds to answer; until it has, a set-up user must not be shown setup.
  it('waits for the venues before showing', async () => {
    const settingsReads = capture('/api/settings', 'get', settings({ steamConnected: true }));
    hang('/api/operators');
    renderWithClient(<OnboardingWizard />);

    await waitFor(() => expect(settingsReads).not.toHaveLength(0));
    expect(screen.queryByText('Set up your bot')).not.toBeInTheDocument();
  });
});
