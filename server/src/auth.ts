import { createRemoteJWKSet, jwtVerify, type JWTVerifyGetKey } from 'jose';
import { HttpError } from './errors.js';

/** Unity Authentication's issuer, as its tokens name it (docs.unity.com, "Client authentication", checked 2026-12-07). */
export const UnityIssuer = 'https://player-auth.services.api.unity.com';

/** Where Unity Authentication publishes the keys its tokens are signed with. */
export const UnityJwksUrl = UnityIssuer + '/.well-known/jwks.json';

/** Unity asks for the key set to be fetched again no more than every eight hours, or a rate limit applies. */
const KeysKeptMs = 8 * 60 * 60 * 1000;

/** Takes a request's Authorization header and gives the Unity Player ID it proves, or throws a 401. */
export type Verifier = (authorization: string | null | undefined) => Promise<string>;

export interface VerifierOptions {
  /** The game's Unity project ID: a token for another project is refused. */
  projectId: string;
  issuer?: string;
  jwksUrl?: string;

  /** Keys to check with instead of fetching them, for the tests. */
  keys?: JWTVerifyGetKey;
}

/**
 * Checks a Unity Authentication ID token the game sends as "Authorization: Bearer ...": signed RS256 with one of
 * Unity's published keys, not expired and already valid, from Unity's issuer, for this game's project. The token's
 * subject is the Player ID.
 */
export function unityVerifier(options: VerifierOptions): Verifier {
  if (!options.projectId) {
    throw new Error('the Unity project ID is not set');
  }

  const keys = options.keys ?? createRemoteJWKSet(new URL(options.jwksUrl ?? UnityJwksUrl), { cacheMaxAge: KeysKeptMs });
  const issuer = options.issuer ?? UnityIssuer;
  return async (authorization) => {
    const match = /^Bearer ([A-Za-z0-9._-]{20,8192})$/.exec(authorization ?? '');
    if (!match?.[1]) {
      throw new HttpError(401, 'no-token');
    }

    let payload;
    try {
      ({ payload } = await jwtVerify(match[1], keys, { algorithms: ['RS256'], issuer, requiredClaims: ['exp', 'nbf', 'sub'] }));
    } catch {
      throw new HttpError(401, 'bad-token');
    }

    if (payload['project_id'] !== options.projectId) {
      throw new HttpError(401, 'wrong-project');
    }

    const playerId = payload.sub;
    if (typeof playerId !== 'string' || !/^[A-Za-z0-9_-]{1,64}$/.test(playerId)) {
      throw new HttpError(401, 'bad-player');
    }

    return playerId;
  };
}
