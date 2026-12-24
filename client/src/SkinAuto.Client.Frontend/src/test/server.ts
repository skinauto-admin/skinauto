import { http, HttpResponse } from 'msw';
import { setupServer } from 'msw/node';
import type { UpdateResponse } from '../api/generated/model';

// Neutral answers for the reads that components make on their own - the venue list a row resolves its chip from, the
// update check the shell polls - so a test only spells out the requests its behaviour is about. Anything else unanswered
// fails the test (see setup.ts).
const update: UpdateResponse = { current: '1.0.0', version: null, notes: null };

export const baseline = [
  http.get('/api/update', () => HttpResponse.json(update)),
  http.get('/api/operators', () => HttpResponse.json([])),
  http.get('/api/operators/resolve', () => new HttpResponse(null, { status: 204 })),
  http.get('/api/buying', () => HttpResponse.json([])),
  http.get('/api/buying/item-info', () => HttpResponse.json(null)),
  http.get('/api/selling', () => HttpResponse.json([])),
  http.get('/api/trade-log', () => HttpResponse.json([])),
  http.get('/api/steam/confirmations/pending', () => HttpResponse.json([]))
];

// One server for the whole run. A test adds its handlers with server.use(...), and they are reset to the baseline after
// each test, so nothing a test mocks leaks into the next.
export const server = setupServer(...baseline);
