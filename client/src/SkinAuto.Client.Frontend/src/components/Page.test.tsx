import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { Page } from './Page';

afterEach(cleanup);

function renderPage() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={queryClient}>
      <Page title="Title" description="Desc" actions={<button type="button">act</button>}>
        <p>body content</p>
      </Page>
    </QueryClientProvider>
  );
}

describe('Page', () => {
  it('renders title, description, actions and children', () => {
    renderPage();

    expect(screen.getByText('Title')).toBeInTheDocument();
    expect(screen.getByText('Desc')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'act' })).toBeInTheDocument();
    expect(screen.getByText('body content')).toBeInTheDocument();
  });
});
