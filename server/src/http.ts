import type { HttpRequest, HttpResponseInit, InvocationContext } from '@azure/functions';
import type { Verifier } from './auth.js';
import { activeBan } from './bans.js';
import { HttpError } from './errors.js';
import type { Rules } from './rules.js';
import type { Store } from './store.js';

/** What every player request needs: where the documents are, the rules, the token check and the clock. */
export interface BaseDeps {
  store: Store;
  rules: Rules;
  verify: Verifier;
  now: () => Date;
}

/** One player request after its checks: who sent it, its JSON body, its route values. */
export interface PlayerCall {
  playerId: string;
  body: unknown;
  params: Record<string, string>;
}

/** One manage request: its JSON body and its route values. Who may send it is Azure's check, not this code's. */
export interface ManageCall {
  body: unknown;
  params: Record<string, string>;
}

/** A JSON answer. */
export function json(status: number, body: unknown): HttpResponseInit {
  return { status, jsonBody: body, headers: { 'Cache-Control': 'no-store' } };
}

/** The request's JSON body: nothing for a GET, a 400 for bad JSON, a 413 for one over the limit. */
export async function readBody(request: HttpRequest, most: number): Promise<unknown> {
  if (request.method === 'GET') {
    return undefined;
  }

  const length = Number(request.headers.get('content-length') ?? '0');
  if (length > most) {
    throw new HttpError(413, 'too-big');
  }

  const text = await request.text();
  if (text.length > most) {
    throw new HttpError(413, 'too-big');
  }

  if (!text) {
    return undefined;
  }

  try {
    return JSON.parse(text);
  } catch {
    throw new HttpError(400, 'bad-json');
  }
}

/** An error as the game is told it: the status and the code; anything unexpected is a 500 and is logged. */
export function errorAnswer(error: unknown, context?: InvocationContext): HttpResponseInit {
  if (error instanceof HttpError) {
    return json(error.status, { error: error.code, ...(error.detail ?? {}) });
  }

  context?.error(error);
  return json(500, { error: 'server' });
}

/**
 * A handler for a player's request (every route but the manage ones): the Unity token is checked, a banned player
 * is refused with when the ban ends (C6), the body is read, and errors become their status and code.
 */
export function playerRoute<D extends BaseDeps>(deps: () => D, handle: (deps: D, call: PlayerCall) => Promise<unknown>) {
  return async (request: HttpRequest, context: InvocationContext): Promise<HttpResponseInit> => {
    try {
      const ready = deps();
      const playerId = await ready.verify(request.headers.get('authorization'));
      const ban = await activeBan(ready.store, playerId, ready.now());
      if (ban) {
        return json(403, { error: 'banned', until: ban.until });
      }

      const body = await readBody(request, ready.rules.requestBodyMost);
      return json(200, await handle(ready, { playerId, body, params: request.params }));
    } catch (error) {
      return errorAnswer(error, context);
    }
  };
}

/**
 * A handler for a manage request (bans, a look at a player or a round). There is no player token: these routes are
 * registered with authLevel "admin", so Azure refuses a request without the app's master key before this runs.
 */
export function manageRoute<D extends BaseDeps>(deps: () => D, handle: (deps: D, call: ManageCall) => Promise<unknown>) {
  return async (request: HttpRequest, context: InvocationContext): Promise<HttpResponseInit> => {
    try {
      const ready = deps();
      const body = await readBody(request, ready.rules.requestBodyMost);
      return json(200, await handle(ready, { body, params: request.params }));
    } catch (error) {
      return errorAnswer(error, context);
    }
  };
}
