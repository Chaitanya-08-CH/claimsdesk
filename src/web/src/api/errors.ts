/** Any failed request, with a message that can be shown as it is. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message: string,
    readonly fields: Readonly<Record<string, string>> = {},
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null;

/** Checks the shape instead of trusting it, because a proxy can answer with something else. */
export function readProblem(status: number, body: unknown): ApiError {
  if (!isObject(body) || typeof body.code !== 'string' || typeof body.title !== 'string') {
    return new ApiError(status, 'unexpected', 'Something went wrong. Try again.');
  }
  const fields: Record<string, string> = {};
  if (isObject(body.errors)) {
    for (const [field, messages] of Object.entries(body.errors)) {
      if (Array.isArray(messages) && typeof messages[0] === 'string') fields[field] = messages[0];
    }
  }
  const trace =
    status >= 500 && typeof body.traceId === 'string' ? ` Reference: ${body.traceId}.` : '';
  return new ApiError(status, body.code, body.title + trace, fields);
}

export const messageOf = (error: unknown): string =>
  error instanceof ApiError ? error.message : 'Something went wrong. Try again.';
