import { HttpRequest, InvocationContext } from '@azure/functions';
import { SignJWT, createLocalJWKSet, exportJWK, exportPKCS8, generateKeyPair, type JWTVerifyGetKey } from 'jose';
import { UnityIssuer, unityVerifier } from '../src/auth.js';
import { GooglePlayApi } from '../src/google.js';
import type { Product, Rules } from '../src/rules.js';
import type { SeatStats } from '../src/rounds.js';
import type { AppDeps } from '../src/settings.js';
import { SteamApi, type Fetch } from '../src/steam.js';
import { MemoryStore } from '../src/store.js';

/** The Unity project the test tokens are for. */
export const ProjectId = '11111111-2222-3333-4444-555555555555';

/** Player IDs shaped like Unity's. */
export const Alice = 'AliceAAAAAAAAAAAAAAAAAAAAAAA';
export const Bob = 'BobBBBBBBBBBBBBBBBBBBBBBBBBB';
export const Carol = 'CarolCCCCCCCCCCCCCCCCCCCCCCC';
export const Dave = 'DaveDDDDDDDDDDDDDDDDDDDDDDDD';

export const RoundA = 'match-0001-r1';
export const RoundB = 'match-0001-r2';

/** The rules the tests run with: their own copy, so tuning rules.json does not move what a test expects. */
export const TestRules: Rules = {
  experience: { forPlaying: 20, forWinning: 100, perHit: 10, perSlap: 5, most: 1000 },
  roundCountCap: 30,
  maxRecord: 50,
  achievementMaxCount: 40,
  achievementKinds: ['RoundsWon', 'SetsWon', 'ThrowHits', 'Slaps', 'PerfectRounds', 'LargeThrowHits', 'TrainingFinished', 'HardWins'],
  rounds: { minPlayers: 2, maxPlayers: 4, reportWindowSeconds: 600, minAgreeingReports: 2, rewardedPerDay: 3 },
  solo: { rewarded: true, roundsPerDay: 2 },
  import: { experienceMost: 300, recordMost: 10, achievementMost: 7 },
  requestBodyMost: 512,
};

/** The index of an achievement kind in the test rules' counts. */
export function kind(name: string): number {
  return TestRules.achievementKinds.indexOf(name);
}

export const Coins: Product = {
  id: 'coins-100',
  steamItemId: 2001,
  googleProductId: 'coins_100',
  description: '100 coins',
  prices: { USD: 99, KRW: 1200 },
  consumable: true,
  grants: { currency: { coins: 100 } },
};

export const Skin: Product = {
  id: 'skin-gold',
  steamItemId: 2002,
  googleProductId: 'skin_gold',
  description: 'Gold skin',
  prices: { USD: 299 },
  consumable: false,
  grants: { entitlements: ['skin-gold'] },
};

export const Example: Product = {
  id: 'example-coins',
  example: true,
  steamItemId: 1001,
  googleProductId: 'example_coins',
  description: 'Example',
  prices: { USD: 99 },
  consumable: true,
  grants: { currency: { coins: 100 } },
};

/** A clock the test moves by hand. */
export class Clock {
  constructor(private ms = Date.parse('2026-12-07T10:00:00Z')) {}

  now = (): Date => new Date(this.ms);

  advance(seconds: number): void {
    this.ms += seconds * 1000;
  }
}

export interface TokenOptions {
  projectId?: string;
  issuer?: string;

  /** Seconds from now the token ends; negative for one that has ended. */
  expiresIn?: number;

  /** Seconds from now the token starts to count; undefined leaves the claim out. */
  notBefore?: number | undefined;

  /** Signs with the other key pair: a token Unity never made. */
  forged?: boolean;
}

/** Makes Unity-shaped ID tokens with a key pair of its own, and the key set that checks them. */
export interface Signer {
  keys: JWTVerifyGetKey;
  token(playerId: string, options?: TokenOptions): Promise<string>;
}

export async function makeSigner(): Promise<Signer> {
  const real = await generateKeyPair('RS256');
  const other = await generateKeyPair('RS256');
  const jwk = { ...(await exportJWK(real.publicKey)), kid: 'test-key', alg: 'RS256', use: 'sig' };
  return {
    keys: createLocalJWKSet({ keys: [jwk] }),
    async token(playerId, options = {}) {
      const seconds = Math.floor(Date.now() / 1000);
      const jwt = new SignJWT({ project_id: options.projectId ?? ProjectId })
        .setProtectedHeader({ alg: 'RS256', kid: 'test-key' })
        .setIssuer(options.issuer ?? UnityIssuer)
        .setSubject(playerId)
        .setIssuedAt(seconds)
        .setExpirationTime(seconds + (options.expiresIn ?? 3600));
      if (!('notBefore' in options) || options.notBefore !== undefined) {
        jwt.setNotBefore(seconds + (options.notBefore ?? -5));
      }

      return jwt.sign(options.forged ? other.privateKey : real.privateKey);
    },
  };
}

export interface FakeCall {
  url: string;
  method: string;
  form: URLSearchParams;
  authorization: string | null;
}

/** A fetch that answers from a function and remembers every call. A plain object is sent as a 200 JSON answer. */
export function fakeFetch(answer: (call: FakeCall) => unknown): { fetch: Fetch; calls: FakeCall[] } {
  const calls: FakeCall[] = [];
  const fetchFn = (async (input: string | URL | Request, init?: RequestInit) => {
    const url = String(input);
    const body = init?.body;
    const form = body instanceof URLSearchParams ? body : new URLSearchParams(url.includes('?') ? url.slice(url.indexOf('?') + 1) : '');
    const headers = new Headers(init?.headers);
    const call: FakeCall = { url, method: init?.method ?? 'GET', form, authorization: headers.get('authorization') };
    calls.push(call);
    const result = answer(call);
    return result instanceof Response ? result : new Response(JSON.stringify(result), { status: 200, headers: { 'Content-Type': 'application/json' } });
  }) as Fetch;
  return { fetch: fetchFn, calls };
}

/** Steam's OK answer with these params. */
export function steamOk(params: Record<string, unknown> = {}): unknown {
  return { response: { result: 'OK', params } };
}

/** Steam's Failure answer. */
export function steamFailure(code: number, description: string): unknown {
  return { response: { result: 'Failure', error: { errorcode: code, errordesc: description } } };
}

export const SteamIdAlice = '76561198000000001';
export const SteamIdBob = '76561198000000002';
export const TicketAlice = 'a11ce0000000000000000000000000aa';
export const TicketBob = 'b0b00000000000000000000000000bbb';

export function steamApi(fetchFn: Fetch, sandbox = true): SteamApi {
  return new SteamApi({ appId: '480', publisherKey: 'test-publisher-key', sandbox, ticketIdentity: 'test-identity' }, fetchFn);
}

let servicePem: string | undefined;

export async function googleApi(fetchFn: Fetch, clock: Clock): Promise<GooglePlayApi> {
  if (!servicePem) {
    const pair = await generateKeyPair('RS256', { extractable: true });
    servicePem = await exportPKCS8(pair.privateKey);
  }

  return new GooglePlayApi({ packageName: 'com.example.game', serviceAccount: { client_email: 'server@example.iam.gserviceaccount.com', private_key: servicePem } }, fetchFn, clock.now);
}

export interface TestDeps extends AppDeps {
  store: MemoryStore;
  clock: Clock;
}

/** Everything a route needs, in memory: no Steam and no Google unless the test gives them. */
export function makeDeps(signer: Signer, over: Partial<Omit<AppDeps, 'store'>> = {}): TestDeps {
  const clock = new Clock();
  return {
    store: new MemoryStore(),
    rules: structuredClone(TestRules),
    products: [Coins, Skin, Example],
    verify: unityVerifier({ projectId: ProjectId, keys: signer.keys }),
    now: clock.now,
    steam: null,
    steamSandbox: true,
    google: null,
    clock,
    ...over,
  };
}

/** A round report as a game would send it: one stats entry per seat, nothing happened unless said. */
export function report(players: Array<string | null>, winner: number, seats: Array<Partial<SeatStats>> = [], setWinner: number | null = null): Record<string, unknown> {
  return {
    players,
    winner,
    setWinner,
    seats: players.map((_, index) => ({ hits: 0, largeHits: 0, slaps: 0, perfect: false, ...(seats[index] ?? {}) })),
  };
}

export interface RequestOptions {
  token?: string;
  body?: unknown;
  raw?: string;
  params?: Record<string, string>;
  headers?: Record<string, string>;
}

/** A request as Azure Functions hands it to a handler. */
export function request(method: 'GET' | 'POST', options: RequestOptions = {}): HttpRequest {
  const headers: Record<string, string> = { ...(options.headers ?? {}) };
  if (options.token !== undefined) {
    headers['authorization'] = 'Bearer ' + options.token;
  }

  const text = options.raw ?? (options.body === undefined ? undefined : JSON.stringify(options.body));
  if (text !== undefined) {
    headers['content-type'] = 'application/json';
  }

  return new HttpRequest({
    method,
    url: 'http://localhost/api/test',
    headers,
    params: options.params ?? {},
    ...(text === undefined ? {} : { body: { string: text } }),
  });
}

/** A function context that keeps what was logged instead of printing it. */
export function quietContext(): { context: InvocationContext; logged: unknown[] } {
  const logged: unknown[] = [];
  return { context: new InvocationContext({ functionName: 'test', logHandler: (_level, ...args) => logged.push(...args) }), logged };
}
