import { createHash } from 'node:crypto';
import { SignJWT, importPKCS8 } from 'jose';
import { HttpError, badRequest } from './errors.js';
import type { Profile } from './profile.js';
import { grantPurchase, recordPurchase, voidOrder } from './purchases.js';
import type { Product, Rules } from './rules.js';
import { Tables, type Store } from './store.js';
import type { Fetch } from './steam.js';

const TokenUrl = 'https://oauth2.googleapis.com/token';
const Scope = 'https://www.googleapis.com/auth/androidpublisher';
const Publisher = 'https://androidpublisher.googleapis.com/androidpublisher/v3/applications/';

/** The most pages of voided purchases one sweep reads; the next sweep goes on from where this one stopped. */
const MostVoidedPages = 50;

/** The fields of a Google Cloud service account key the server needs. */
export interface ServiceAccount {
  client_email: string;
  private_key: string;
}

export interface GoogleSettings {
  packageName: string;

  /** The service account allowed to read the app's purchases in Play Console. A secret: server settings only. */
  serviceAccount: ServiceAccount;
}

/** A one-time product purchase as the Play Developer API gives it (purchases.products.get). */
export interface ProductPurchase {
  purchaseState?: number;
  consumptionState?: number;
  acknowledgementState?: number;
  orderId?: string;
  obfuscatedExternalAccountId?: string;
  purchaseTimeMillis?: string;
}

/**
 * The name the game gives Google Play for the player when it starts a purchase (BillingFlowParams
 * setObfuscatedAccountId): the SHA-256 of the Unity Player ID, 64 hex characters. A purchase token sent in by another
 * account is refused.
 */
export function accountTag(playerId: string): string {
  return createHash('sha256').update(playerId, 'utf8').digest('hex');
}

/** The calls to Google Play the server makes, signed in as the service account. */
export class GooglePlayApi {
  private token: { value: string; until: number } | null = null;

  constructor(
    private readonly settings: GoogleSettings,
    private readonly fetchFn: Fetch = fetch,
    private readonly now: () => Date = () => new Date(),
  ) {}

  private product(productId: string, purchaseToken: string): string {
    return Publisher + encodeURIComponent(this.settings.packageName) + '/purchases/products/' + encodeURIComponent(productId) + '/tokens/' + encodeURIComponent(purchaseToken);
  }

  async getProductPurchase(productId: string, purchaseToken: string): Promise<ProductPurchase> {
    return (await this.call('GET', this.product(productId, purchaseToken))) as ProductPurchase;
  }

  /** Tells Google the purchase was given; unacknowledged purchases are refunded after three days. */
  async acknowledge(productId: string, purchaseToken: string): Promise<void> {
    await this.call('POST', this.product(productId, purchaseToken) + ':acknowledge');
  }

  /** Uses up a consumable purchase so it can be bought again (this acknowledges it too). */
  async consume(productId: string, purchaseToken: string): Promise<void> {
    await this.call('POST', this.product(productId, purchaseToken) + ':consume');
  }

  /** Purchases refunded, charged back or cancelled since a time (purchases.voidedpurchases.list), every page. */
  async voidedSince(startMillis: number): Promise<Array<{ orderId: string; voidedTimeMillis: string }>> {
    const base = Publisher + encodeURIComponent(this.settings.packageName) + '/purchases/voidedpurchases?startTime=' + startMillis;
    const voided: Array<{ orderId: string; voidedTimeMillis: string }> = [];
    let page: string | undefined;
    for (let pages = 0; pages < MostVoidedPages; pages++) {
      const answer = (await this.call('GET', page ? base + '&token=' + encodeURIComponent(page) : base)) as {
        voidedPurchases?: Array<{ orderId?: string; voidedTimeMillis?: string }>;
        tokenPagination?: { nextPageToken?: string };
      };
      for (const each of answer.voidedPurchases ?? []) {
        if (each.orderId) {
          voided.push({ orderId: each.orderId, voidedTimeMillis: each.voidedTimeMillis ?? '0' });
        }
      }

      page = answer.tokenPagination?.nextPageToken;
      if (!page) {
        break;
      }
    }

    return voided;
  }

  private async call(method: 'GET' | 'POST', url: string): Promise<unknown> {
    const response = await this.fetchFn(url, { method, headers: { Authorization: 'Bearer ' + (await this.accessToken()) } });
    if (response.status === 404 || response.status === 400) {
      throw new HttpError(404, 'google-no-such-purchase');
    }

    if (!response.ok) {
      throw new HttpError(502, 'google-failed', 'Google answered ' + response.status);
    }

    const text = await response.text();
    return text ? JSON.parse(text) : {};
  }

  /** An access token for the Play Developer API, signed in with the service account's key; kept until near its end. */
  private async accessToken(): Promise<string> {
    const nowMs = this.now().getTime();
    if (this.token && this.token.until > nowMs) {
      return this.token.value;
    }

    const key = await importPKCS8(this.settings.serviceAccount.private_key, 'RS256');
    const seconds = Math.floor(nowMs / 1000);
    const assertion = await new SignJWT({ scope: Scope })
      .setProtectedHeader({ alg: 'RS256', typ: 'JWT' })
      .setIssuer(this.settings.serviceAccount.client_email)
      .setAudience(TokenUrl)
      .setIssuedAt(seconds)
      .setExpirationTime(seconds + 3600)
      .sign(key);
    const response = await this.fetchFn(TokenUrl, {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion }),
    });
    if (!response.ok) {
      throw new HttpError(502, 'google-sign-in-failed', 'Google answered ' + response.status);
    }

    const answer = (await response.json()) as { access_token?: string; expires_in?: number };
    if (!answer.access_token) {
      throw new HttpError(502, 'google-sign-in-failed');
    }

    this.token = { value: answer.access_token, until: nowMs + (Math.max(60, (answer.expires_in ?? 3600) - 120) * 1000) };
    return this.token.value;
  }
}

export interface GoogleDeps {
  store: Store;
  rules: Rules;
  products: Product[];
  google: GooglePlayApi;
  now: () => Date;
}

/**
 * Checks a Google Play purchase the game sends (C4) and gives the product once: Google must say it is paid, for this
 * product, started by this player's account. Then it is consumed (consumables) or acknowledged, or Google refunds it.
 */
export async function verifyGooglePurchase(deps: GoogleDeps, playerId: string, body: unknown): Promise<{ granted: boolean; profile: Profile | null }> {
  const request = (body ?? {}) as Record<string, unknown>;
  const product = deps.products.find((each) => each.googleProductId === request['productId']);
  if (!product || product.example) {
    throw new HttpError(404, 'no-such-product');
  }

  const purchaseToken = request['purchaseToken'];
  if (typeof purchaseToken !== 'string' || !/^[A-Za-z0-9._:-]{20,4096}$/.test(purchaseToken)) {
    throw badRequest('bad-purchase-token');
  }

  const purchase = await deps.google.getProductPurchase(product.googleProductId, purchaseToken);
  if (purchase.purchaseState !== 0) {
    throw new HttpError(409, purchase.purchaseState === 2 ? 'google-pending' : 'google-not-paid');
  }

  if (purchase.obfuscatedExternalAccountId !== accountTag(playerId)) {
    throw new HttpError(403, 'google-other-account');
  }

  const orderId = purchase.orderId;
  if (!orderId) {
    throw new HttpError(502, 'google-no-order-id');
  }

  const tokenKey = createHash('sha256').update(purchaseToken, 'utf8').digest('hex');
  if (!(await deps.store.insert(Tables.links, 'google-token', tokenKey, { playerId, orderId }))) {
    const owner = await deps.store.get<{ playerId: string }>(Tables.links, 'google-token', tokenKey);
    if (owner?.value.playerId !== playerId) {
      throw new HttpError(409, 'google-token-used');
    }
  }

  const now = deps.now();
  await recordPurchase(deps.store, {
    platform: 'google',
    orderId,
    productId: product.id,
    playerId,
    state: 'pending',
    amount: null,
    currency: null,
    createdAt: now.toISOString(),
    grantedAt: null,
    note: null,
  });
  const result = await grantPurchase(deps.store, deps.rules, deps.products, playerId, 'google', orderId, now);
  if (product.consumable) {
    if (purchase.consumptionState !== 1) {
      await deps.google.consume(product.googleProductId, purchaseToken);
    }
  } else if (purchase.acknowledgementState !== 1) {
    await deps.google.acknowledge(product.googleProductId, purchaseToken);
  }

  return result;
}

/** Takes back what refunded Google purchases gave; the timer calls this. Remembers how far it has looked. */
export async function sweepGoogleVoided(deps: GoogleDeps): Promise<number> {
  const now = deps.now();
  const mark = await deps.store.get<{ since: number }>(Tables.meta, 'google', 'voided');
  const since = mark?.value.since ?? now.getTime() - (30 * 24 * 60 * 60 * 1000);
  let voided = 0;
  let latest = since;
  for (const each of await deps.google.voidedSince(since)) {
    if (await voidOrder(deps.store, deps.rules, deps.products, 'google', each.orderId, now)) {
      voided++;
    }

    latest = Math.max(latest, (Number(each.voidedTimeMillis) || since) + 1);
  }

  await deps.store.upsert(Tables.meta, 'google', 'voided', { since: latest });
  return voided;
}
