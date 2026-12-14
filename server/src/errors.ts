/** An error a request ends with: the HTTP status and a short code the game can act on. */
export class HttpError extends Error {
  constructor(
    readonly status: number,
    readonly code: string,
    message?: string,
    readonly detail?: Record<string, unknown>,
  ) {
    super(message ?? code);
    this.name = 'HttpError';
  }
}

/** A request that does not have the shape asked for. */
export function badRequest(code: string, message?: string): HttpError {
  return new HttpError(400, code, message);
}
