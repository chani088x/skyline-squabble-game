import { randomBytes } from 'node:crypto';
import { HttpError, badRequest } from './errors.js';
import { readProfile, updateProfile, type Profile } from './profile.js';
import { failPurchase, findProduct, grantPurchase, readPurchase, recordPurchase } from './purchases.js';
import type { Product, Rules } from './rules.js';
import { Tables, type Store } from './store.js';

/** Steam's partner Web API; the publisher key works only there (partner.steamgames.com, checked 2026-12-07). */
const PartnerApi = 'https://partner.steam-api.com';

export interface SteamSettings {
  appId: string;

  /** The Steamworks publisher Web API key with microtransaction rights. A secret: kept in the server's settings only. */
  publisherKey: string;

  /** True while testing: purchases go to ISteamMicroTxnSandbox and nobody is charged. */
  sandbox: boolean;

  /** The identity string the game passes to GetAuthTicketForWebApi; a ticket made for another is refused. */
  ticketIdentity: string;
}

export type Fetch = typeof fetch;

interface SteamError {
  errorcode?: number;
  errordesc?: string;
}

/** The calls to Steam the server makes. Steam answers JSON when asked with format=json. */
export class SteamApi {
  constructor(
    private readonly settings: SteamSettings,
    private readonly fetchFn: Fetch = fetch,
  ) {}

  private get microTxn(): string {
    return PartnerApi + '/' + (this.settings.sandbox ? 'ISteamMicroTxnSandbox' : 'ISteamMicroTxn');
  }

  /** The Steam ID a Web API auth ticket (hex) belongs to. ISteamUserAuth/AuthenticateUserTicket v1. */
  async authenticateTicket(ticketHex: string): Promise<{ steamId: string; publisherBanned: boolean }> {
    const query = new URLSearchParams({ key: this.settings.publisherKey, appid: this.settings.appId, ticket: ticketHex, identity: this.settings.ticketIdentity, format: 'json' });
    const answer = await this.call('GET', PartnerApi + '/ISteamUserAuth/AuthenticateUserTicket/v1/?' + query.toString());
    const params = (answer['response'] as Record<string, unknown> | undefined)?.['params'] as Record<string, unknown> | undefined;
    if (!params || params['result'] !== 'OK' || typeof params['steamid'] !== 'string') {
      throw new HttpError(403, 'bad-steam-ticket');
    }

    return { steamId: params['steamid'], publisherBanned: params['publisherbanned'] === true };
  }

  /** Starts a purchase: Steam shows it to the player in the overlay to approve. ISteamMicroTxn/InitTxn v3. */
  async initTxn(order: { orderId: string; steamId: string; language: string; currency: string; itemId: number; amount: number; description: string }): Promise<void> {
    const form = new URLSearchParams({
      key: this.settings.publisherKey,
      orderid: order.orderId,
      steamid: order.steamId,
      appid: this.settings.appId,
      itemcount: '1',
      language: order.language,
      currency: order.currency,
      usersession: 'client',
      'itemid[0]': String(order.itemId),
      'qty[0]': '1',
      'amount[0]': String(order.amount),
      'description[0]': order.description.slice(0, 128),
      format: 'json',
    });
    this.check(await this.call('POST', this.microTxn + '/InitTxn/v3/', form));
  }

  /** Takes the money for a purchase the player approved. A success means the items may be given. FinalizeTxn v2. */
  async finalizeTxn(orderId: string): Promise<void> {
    const form = new URLSearchParams({ key: this.settings.publisherKey, orderid: orderId, appid: this.settings.appId, format: 'json' });
    this.check(await this.call('POST', this.microTxn + '/FinalizeTxn/v2/', form));
  }

  /** Where a purchase stands, after a failed or timed-out finalize. QueryTxn v3. */
  async queryTxn(orderId: string): Promise<{ status: string; steamId: string }> {
    const query = new URLSearchParams({ key: this.settings.publisherKey, appid: this.settings.appId, orderid: orderId, format: 'json' });
    const params = this.check(await this.call('GET', this.microTxn + '/QueryTxn/v3/?' + query.toString()));
    return { status: String(params['status'] ?? ''), steamId: String(params['steamid'] ?? '') };
  }

  private async call(method: 'GET' | 'POST', url: string, form?: URLSearchParams): Promise<Record<string, unknown>> {
    const response = await this.fetchFn(url, form ? { method, body: form, headers: { 'Content-Type': 'application/x-www-form-urlencoded' } } : { method });
    if (!response.ok) {
      throw new HttpError(502, 'steam-unreachable', 'Steam answered ' + response.status);
    }

    return (await response.json()) as Record<string, unknown>;
  }

  /** The params of an OK answer; a Failure becomes a 502 with Steam's code. */
  private check(answer: Record<string, unknown>): Record<string, unknown> {
    const response = answer['response'] as Record<string, unknown> | undefined;
    if (response?.['result'] !== 'OK') {
      const error = (response?.['error'] ?? {}) as SteamError;
      throw new HttpError(502, 'steam-failed', error.errordesc ?? 'Steam refused', { steamCode: error.errorcode ?? null });
    }

    return (response['params'] ?? {}) as Record<string, unknown>;
  }
}

export interface SteamDeps {
  store: Store;
  rules: Rules;
  products: Product[];
  steam: SteamApi;
  sandbox: boolean;
  now: () => Date;
}

/**
 * Ties the player's Unity account to their Steam account (C2): the game sends a Web API auth ticket, Steam says
 * whose it is. One Steam account belongs to one player, and a player has one Steam account.
 */
export async function linkSteam(deps: SteamDeps, playerId: string, body: unknown): Promise<Profile> {
  const ticket = (body as Record<string, unknown> | null)?.['ticket'];
  if (typeof ticket !== 'string' || !/^[0-9A-Fa-f]{16,4096}$/.test(ticket)) {
    throw badRequest('bad-ticket');
  }

  const { steamId } = await deps.steam.authenticateTicket(ticket);
  const linked = (await readProfile(deps.store, deps.rules, playerId, deps.now())).steamId;
  if (linked && linked !== steamId) {
    throw new HttpError(409, 'steam-already-linked');
  }

  const inserted = await deps.store.insert(Tables.links, 'steam', steamId, { playerId });
  if (!inserted) {
    const owner = await deps.store.get<{ playerId: string }>(Tables.links, 'steam', steamId);
    if (owner?.value.playerId !== playerId) {
      throw new HttpError(409, 'steam-linked-elsewhere');
    }
  }

  return updateProfile(deps.store, deps.rules, playerId, deps.now(), (profile) => {
    profile.steamId = steamId;
    return profile;
  });
}

/** A new order ID: Steam wants a unique 64-bit number, and the server makes it, not the game. */
export function newOrderId(): string {
  return (randomBytes(8).readBigUInt64BE() & 0x7fffffffffffffffn).toString();
}

/**
 * Starts a Steam purchase (C4): the server prices the product, not the game, and Steam then asks the player to
 * approve it in the overlay. The game sends the order ID back to {@link finalizeSteamPurchase} once Steam says the
 * player approved (MicroTxnAuthorizationResponse_t).
 */
export async function startSteamPurchase(deps: SteamDeps, playerId: string, body: unknown): Promise<{ orderId: string }> {
  const request = (body ?? {}) as Record<string, unknown>;
  const product = findProduct(deps.products, request['productId']);
  if (product.example && !deps.sandbox) {
    throw new HttpError(403, 'example-product');
  }

  const profile = await readProfile(deps.store, deps.rules, playerId, deps.now());
  if (!profile.steamId) {
    throw new HttpError(409, 'steam-not-linked');
  }

  const language = typeof request['language'] === 'string' && /^[a-z]{2}$/.test(request['language']) ? request['language'] : 'en';
  const wanted = typeof request['currency'] === 'string' ? request['currency'] : 'USD';
  const currency = Object.hasOwn(product.prices, wanted) ? wanted : 'USD';
  const amount = Object.hasOwn(product.prices, currency) ? product.prices[currency] : undefined;
  if (typeof amount !== 'number') {
    throw new HttpError(409, 'no-price');
  }

  const orderId = newOrderId();
  const now = deps.now();
  const recorded = await recordPurchase(deps.store, {
    platform: 'steam',
    orderId,
    productId: product.id,
    playerId,
    state: 'pending',
    amount,
    currency,
    createdAt: now.toISOString(),
    grantedAt: null,
    note: null,
  });
  if (!recorded) {
    throw new HttpError(503, 'try-again');
  }

  try {
    await deps.steam.initTxn({ orderId, steamId: profile.steamId, language, currency, itemId: product.steamItemId, amount, description: product.description });
  } catch (error) {
    await failPurchase(deps.store, playerId, 'steam', orderId, error instanceof Error ? error.message : 'InitTxn failed');
    throw error;
  }

  return { orderId };
}

/**
 * Finishes a Steam purchase the player approved: the server takes the money with FinalizeTxn and only then gives the
 * product, once. When the finalize fails (it may have gone through before a timeout) QueryTxn says how it stands.
 */
export async function finalizeSteamPurchase(deps: SteamDeps, playerId: string, body: unknown): Promise<{ granted: boolean; profile: Profile | null }> {
  const orderId = (body as Record<string, unknown> | null)?.['orderId'];
  if (typeof orderId !== 'string' || !/^\d{1,20}$/.test(orderId)) {
    throw badRequest('bad-order-id');
  }

  const purchase = await readPurchase(deps.store, playerId, 'steam', orderId);
  if (purchase.state === 'granted') {
    return { granted: false, profile: null };
  }

  if (purchase.state !== 'pending') {
    throw new HttpError(409, 'order-' + purchase.state);
  }

  try {
    await deps.steam.finalizeTxn(orderId);
  } catch (error) {
    const { status } = await deps.steam.queryTxn(orderId);
    if (status !== 'Succeeded') {
      await failPurchase(deps.store, playerId, 'steam', orderId, 'finalize failed, status ' + status);
      throw error;
    }
  }

  return grantPurchase(deps.store, deps.rules, deps.products, playerId, 'steam', orderId, deps.now());
}
