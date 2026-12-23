import createClient, { type Middleware } from 'openapi-fetch';
import { ApiError, readProblem } from './errors.ts';
import type { components, paths } from './schema.d.ts';

export type Schemas = components['schemas'];

export const api = createClient<paths>({
  baseUrl: window.location.origin,
  // Looked up on each call, so tests can replace it.
  fetch: (request) => fetch(request),
});

let csrfToken: Promise<string> | null = null;
let lastResponseAt = Date.now();

/** When the server last heard from us, which is when the idle time started. */
export const getLastResponseAt = () => lastResponseAt;

/** A new session needs a new token. */
export const forgetCsrfToken = () => {
  csrfToken = null;
};

async function fetchCsrfToken(): Promise<string> {
  const { token } = await unwrap(api.GET('/api/v1/auth/csrf'));
  return token;
}

const protection: Middleware = {
  async onRequest({ request, schemaPath }) {
    if (request.method !== 'GET' && schemaPath !== '/api/v1/auth/login') {
      csrfToken ??= fetchCsrfToken().catch((error: unknown) => {
        csrfToken = null;
        throw error;
      });
      request.headers.set('X-CSRF-TOKEN', await csrfToken);
    }
    return request;
  },
  onResponse({ response }) {
    if (response.ok) lastResponseAt = Date.now();
  },
};
api.use(protection);

type Reply<T> = { data?: T; error?: unknown; response: Response };

/** Returns the data and response, or throws an ApiError that the page can show. */
export async function unwrapWithResponse<T>(
  call: Promise<Reply<T>>,
): Promise<{ data: T; response: Response }> {
  let reply: Reply<T>;
  try {
    reply = await call;
  } catch (error) {
    if (error instanceof ApiError || (error instanceof DOMException && error.name === 'AbortError'))
      throw error;
    throw new ApiError(0, 'offline', "ClaimsDesk can't be reached. Check your connection.");
  }
  if (!reply.response.ok) {
    const problem = readProblem(reply.response.status, reply.error);
    if (problem.code === 'invalid_csrf') forgetCsrfToken();
    throw problem;
  }
  return { data: reply.data as T, response: reply.response };
}

export async function unwrap<T>(call: Promise<Reply<T>>): Promise<T> {
  return (await unwrapWithResponse(call)).data;
}
