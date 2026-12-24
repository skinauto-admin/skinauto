import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { RouterProvider } from '@tanstack/react-router';
import React from 'react';
import ReactDOM from 'react-dom/client';
import './i18n';
import './index.css';
import { profileKeyHash } from './profileScope';
import { connectRealtime } from './realtime';
import { router } from './router';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 15_000,
      queryKeyHashFn: profileKeyHash,
      // Desktop app: the SPA is effectively always focused, and pushes/intervals drive freshness,
      // so alt-tab focus refetches are just noise.
      refetchOnWindowFocus: false
    }
  }
});
connectRealtime(queryClient);

const container = document.getElementById('root');
if (container) {
  ReactDOM.createRoot(container).render(
    <React.StrictMode>
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    </React.StrictMode>
  );
}
