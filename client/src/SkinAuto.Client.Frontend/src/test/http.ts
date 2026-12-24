import { http, HttpResponse, type JsonBodyType } from 'msw';
import { server } from './server';

type Method = 'get' | 'post' | 'put' | 'delete';

// Answers one route with a body, at the network: the real fetcher, headers and error mapping all run.
export function respond(path: string, body: JsonBodyType, method: Method = 'get') {
  server.use(http[method](path, () => HttpResponse.json(body)));
}

// The server's problem shape, so the message the user sees is the one the app would really extract.
export function fail(path: string, detail: string, status = 500, method: Method = 'get') {
  server.use(http[method](path, () => HttpResponse.json({ title: 'Error', detail }, { status })));
}

// Fails first, then answers - what a Retry button has to recover from.
export function failThenRespond(path: string, detail: string, body: JsonBodyType) {
  let calls = 0;
  server.use(
    http.get(path, () =>
      calls++ === 0 ? HttpResponse.json({ title: 'Error', detail }, { status: 503 }) : HttpResponse.json(body)
    )
  );
}

// Never answers, so the loading state can be looked at.
export function hang(path: string) {
  server.use(http.get(path, () => new Promise<Response>(() => {})));
}

// Records each body sent to a route and answers it.
export function capture(path: string, method: Method, reply: JsonBodyType = null) {
  const bodies: unknown[] = [];
  server.use(
    http[method](path, async ({ request }) => {
      const text = await request.text();
      bodies.push(text ? JSON.parse(text) : undefined);
      return reply === null ? new HttpResponse(null, { status: 204 }) : HttpResponse.json(reply);
    })
  );
  return bodies;
}
