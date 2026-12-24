import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { LoginCodeResponse } from '../../api/generated/model';
import { capture, fail, respond } from '../../test/http';
import { renderWithClient } from '../../test/renderWithClient';
import { server } from '../../test/server';
import { LoginCode } from './LoginCode';

afterEach(cleanup);

const LOGIN_CODE = '/api/steam/login-code';

// Answers once the test says so, so the state before the code arrives can be looked at.
const deferred = () => {
  let resolve!: (body: LoginCodeResponse) => void;
  const response = new Promise<Response>((r) => (resolve = (body) => r(HttpResponse.json(body))));
  return { response, resolve };
};

describe('LoginCode', () => {
  it('keeps the code hidden until revealed, then copies it', async () => {
    const requests = capture(LOGIN_CODE, 'get', { code: 'ABCDE', secondsRemaining: 20 });
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } });
    renderWithClient(<LoginCode />);

    expect(screen.queryByText('ABCDE')).not.toBeInTheDocument();
    expect(requests).toHaveLength(0);

    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));

    expect(await screen.findByText('ABCDE')).toBeInTheDocument();
    expect(await screen.findByText(/New code in \d+s/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Copy' }));

    expect(writeText).toHaveBeenCalledWith('ABCDE');
    expect(await screen.findByText('Copied')).toBeInTheDocument();
  });

  it('shows a spinner while the first code is being fetched', async () => {
    const code = deferred();
    server.use(http.get(LOGIN_CODE, () => code.response));
    renderWithClient(<LoginCode />);

    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));

    expect(screen.getByRole('status')).toBeInTheDocument();
    expect(screen.getByText('Loading code…')).toBeInTheDocument();
    expect(screen.queryByText('ABCDE')).not.toBeInTheDocument();

    code.resolve({ code: 'ABCDE', secondsRemaining: 20 });

    expect(await screen.findByText('ABCDE')).toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('shows an error when the code cannot be generated', async () => {
    fail(LOGIN_CODE, 'nope');
    renderWithClient(<LoginCode />);

    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));

    expect(await screen.findByText("Couldn't generate a login code.")).toBeInTheDocument();
  });

  it('refetches a fresh window on every reveal instead of replaying the cached countdown', async () => {
    const second = deferred();
    let calls = 0;
    server.use(
      http.get(LOGIN_CODE, () =>
        calls++ === 0 ? HttpResponse.json({ code: 'AAAAA', secondsRemaining: 20 }) : second.response
      )
    );

    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const wrap = () => (
      <QueryClientProvider client={client}>
        <LoginCode />
      </QueryClientProvider>
    );

    const first = render(wrap());
    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));
    expect(await screen.findByText('AAAAA')).toBeInTheDocument();
    first.unmount();

    render(wrap());
    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));

    // Second window still loading — the stale code must never flash, only the spinner.
    expect(screen.queryByText('AAAAA')).not.toBeInTheDocument();
    expect(screen.getByRole('status')).toBeInTheDocument();

    second.resolve({ code: 'BBBBB', secondsRemaining: 8 });
    expect(await screen.findByText('BBBBB')).toBeInTheDocument();
    expect(calls).toBe(2);
  });

  it('drains the bar with one linear CSS transform transition over the remaining window, not per-frame JS', async () => {
    respond(LOGIN_CODE, { code: 'ABCDE', secondsRemaining: 18 });
    renderWithClient(<LoginCode />);

    await userEvent.click(screen.getByRole('button', { name: 'Reveal code' }));
    await screen.findByText('ABCDE');

    const bar = screen.getByTestId('login-code-bar');
    expect(bar.style.transitionProperty).toBe('transform');
    expect(bar.style.transitionTimingFunction).toBe('linear');
    expect(bar.style.transitionDuration).toBe('18s');
    expect(bar.style.transform).toBe('scaleX(0)');
  });
});
