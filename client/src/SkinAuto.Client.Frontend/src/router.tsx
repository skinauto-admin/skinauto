import { createHashHistory, createRootRoute, createRoute, createRouter } from '@tanstack/react-router';
import { RootLayout } from './components/RootLayout';
import { Steam } from './routes/Steam';
import { Buying } from './routes/Buying';
import { Operators } from './routes/Operators';
import { Selling } from './routes/Selling';
import { Settings } from './routes/Settings';

const rootRoute = createRootRoute({ component: RootLayout });

const buyingRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/',
  component: Buying
});

const sellingRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/selling',
  component: Selling
});

const operatorsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/operators',
  component: Operators
});

const steamRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/steam',
  component: Steam
});

const settingsRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: '/settings',
  component: Settings
});

const routeTree = rootRoute.addChildren([buyingRoute, sellingRoute, operatorsRoute, steamRoute, settingsRoute]);

export const router = createRouter({
  routeTree,
  history: createHashHistory()
});

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router;
  }
}
