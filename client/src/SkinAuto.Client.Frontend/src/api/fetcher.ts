import { viewedProfile } from '../profileScope';

export const secret = new URLSearchParams(window.location.search).get('s') ?? '';

export async function send(path: string, init?: RequestInit): Promise<Response> {
  const profile = viewedProfile();
  const response = await fetch(path, {
    ...init,
    headers: {
      'Content-Type': 'application/json',
      'X-Local-Secret': secret,
      ...(profile ? { 'X-Profile-Id': profile } : {}),
      ...(init?.headers ?? {})
    }
  });

  if (!response.ok) {
    throw new Error(await problemDetail(response, path));
  }

  return response;
}

// orval types each hook's error from the spec's error responses; whatever the server answers, send() throws an Error.
// eslint-disable-next-line @typescript-eslint/no-unused-vars -- the parameter is orval's contract
export type ErrorType<_E> = Error;

// The mutator every generated hook calls (see orval.config.ts).
export const apiFetch = async <T>(url: string, init?: RequestInit): Promise<T> => {
  const response = await send(url, init);
  return (response.status === 204 ? undefined : await response.json()) as T;
};

async function problemDetail(response: Response, path: string): Promise<string> {
  const fallback = `Request to ${path} failed with ${response.status}`;
  try {
    const problem = (await response.json()) as
      string | { detail?: string; title?: string; errors?: { message?: string }[] };
    if (typeof problem === 'string') {
      return problem || fallback;
    }
    const fieldErrors = problem.errors
      ?.map((e) => e.message)
      .filter(Boolean)
      .join('; ');
    return problem.detail || fieldErrors || problem.title || fallback;
  } catch {
    return fallback;
  }
}
