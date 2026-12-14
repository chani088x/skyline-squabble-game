import { describe, expect, it } from 'vitest';
import { HttpError } from '../src/errors.js';
import { accountTag, sweepGoogleVoided, verifyGooglePurchase, type GoogleDeps, type ProductPurchase } from '../src/google.js';
import { readProfile } from '../src/profile.js';
import { readPurchase } from '../src/purchases.js';
import { MemoryStore } from '../src/store.js';
import { Alice, Bob, Clock, Coins, Example, Skin, TestRules, fakeFetch, googleApi, type FakeCall } from './helpers.js';

const CoinsGiven = Coins.grants.currency?.['coins'] ?? 0;
const TokenOne = 'purchase-token-one.AAAAAAAAAAAAAAAAAAAAAAAA';
const TokenTwo = 'purchase-token-two.BBBBBBBBBBBBBBBBBBBBBBBB';
const OrderOne = 'GPA.1111-2222-3333-44444';
const OrderTwo = 'GPA.5555-6666-7777-88888';

interface Voided {
  orderId: string;
  voidedTimeMillis: string;
}

interface GoogleSide {
  /** What Google knows of each purchase token. */
  purchases: Map<string, ProductPurchase>;

  /** The pages purchases.voidedpurchases.list answers with, in order. */
  voidedPages: Voided[][];
}

interface Setup extends GoogleDeps {
  store: MemoryStore;
  clock: Clock;
  calls: FakeCall[];
  googleSide: GoogleSide;
}

function paid(playerId: string, orderId: string, over: Partial<ProductPurchase> = {}): ProductPurchase {
  return { purchaseState: 0, consumptionState: 0, acknowledgementState: 0, orderId, obfuscatedExternalAccountId: accountTag(playerId), purchaseTimeMillis: '1796637600000', ...over };
}

async function setup(): Promise<Setup> {
  const clock = new Clock();
  const googleSide: GoogleSide = { purchases: new Map(), voidedPages: [[]] };
  const { fetch, calls } = fakeFetch((call) => {
    if (call.url === 'https://oauth2.googleapis.com/token') {
      return { access_token: 'access-token-' + calls.filter((each) => each.url === call.url).length, expires_in: 3600 };
    }

    if (call.url.includes('/purchases/voidedpurchases')) {
      const page = Number(new URL(call.url).searchParams.get('token') ?? '0');
      const next = page + 1 < googleSide.voidedPages.length ? { tokenPagination: { nextPageToken: String(page + 1) } } : {};
      return { voidedPurchases: googleSide.voidedPages[page] ?? [], ...next };
    }

    const match = /\/purchases\/products\/([^/]+)\/tokens\/([^/:]+)(:consume|:acknowledge)?$/.exec(call.url);
    const purchase = match ? googleSide.purchases.get(decodeURIComponent(match[2] ?? '')) : undefined;
    if (!match || !purchase) {
      return new Response('{"error":{"code":404}}', { status: 404 });
    }

    if (match[3] === ':consume') {
      purchase.consumptionState = 1;
      return {};
    }

    if (match[3] === ':acknowledge') {
      purchase.acknowledgementState = 1;
      return {};
    }

    return purchase;
  });
  return { store: new MemoryStore(), rules: structuredClone(TestRules), products: [Coins, Skin, Example], google: await googleApi(fetch, clock), now: clock.now, clock, calls, googleSide };
}

async function refusal(run: () => Promise<unknown>): Promise<{ status: number; code: string }> {
  try {
    await run();
  } catch (error) {
    expect(error).toBeInstanceOf(HttpError);
    return { status: (error as HttpError).status, code: (error as HttpError).code };
  }

  return { status: 200, code: 'accepted' };
}

async function coinsOf(deps: Setup, playerId: string): Promise<number> {
  return (await readProfile(deps.store, deps.rules, playerId, deps.now())).currency['coins'] ?? 0;
}

describe('verifyGooglePurchase', () => {
  it('test_purchase_google_says_is_paid_is_given_and_used_up', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    const result = await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    expect(result.granted).toBe(true);
    expect(result.profile?.currency['coins']).toBe(CoinsGiven);
    expect(deps.googleSide.purchases.get(TokenOne)?.consumptionState).toBe(1);
    expect((await readPurchase(deps.store, Alice, 'google', OrderOne)).state).toBe('granted');

    const get = deps.calls.find((call) => call.url.includes('/purchases/products/') && call.method === 'GET');
    expect(get?.url).toBe('https://androidpublisher.googleapis.com/androidpublisher/v3/applications/com.example.game/purchases/products/' + Coins.googleProductId + '/tokens/' + TokenOne);
    expect(get?.authorization).toBe('Bearer access-token-1');
  });

  it('test_purchase_that_is_kept_is_acknowledged_not_used_up', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    const result = await verifyGooglePurchase(deps, Alice, { productId: Skin.googleProductId, purchaseToken: TokenOne });
    expect(result.profile?.entitlements).toEqual(Skin.grants.entitlements);
    expect(deps.googleSide.purchases.get(TokenOne)?.acknowledgementState).toBe(1);
    expect(deps.googleSide.purchases.get(TokenOne)?.consumptionState).toBe(0);
  });

  it('test_same_purchase_sent_twice_is_given_once', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    expect(await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne })).toEqual({ granted: false, profile: null });
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
  });

  it('test_purchase_made_by_another_account_is_refused', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    expect(await refusal(() => verifyGooglePurchase(deps, Bob, { productId: Coins.googleProductId, purchaseToken: TokenOne }))).toEqual({ status: 403, code: 'google-other-account' });
    expect(await coinsOf(deps, Bob)).toBe(0);
  });

  it('test_purchase_with_no_account_name_is_refused', async () => {
    const deps = await setup();
    const { obfuscatedExternalAccountId: _tag, ...untagged } = paid(Alice, OrderOne);
    deps.googleSide.purchases.set(TokenOne, untagged);
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne }))).toEqual({ status: 403, code: 'google-other-account' });
  });

  it('test_token_already_tied_to_another_player_is_refused', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    deps.googleSide.purchases.set(TokenOne, paid(Bob, OrderOne));
    expect(await refusal(() => verifyGooglePurchase(deps, Bob, { productId: Coins.googleProductId, purchaseToken: TokenOne }))).toEqual({ status: 409, code: 'google-token-used' });
    expect(await coinsOf(deps, Bob)).toBe(0);
  });

  it.each([['still pending', 2, 'google-pending'], ['cancelled', 1, 'google-not-paid']])('test_purchase_%s_is_not_given', async (_name, purchaseState, code) => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne, { purchaseState }));
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne }))).toEqual({ status: 409, code });
    expect(await coinsOf(deps, Alice)).toBe(0);
  });

  it('test_token_google_does_not_know_is_refused', async () => {
    const deps = await setup();
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenTwo }))).toEqual({ status: 404, code: 'google-no-such-purchase' });
  });

  it('test_token_with_characters_a_url_cannot_hold_never_reaches_google', async () => {
    const deps = await setup();
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: 'token/../../other?x=AAAAAAAAAAAAAAAA' }))).toEqual({ status: 400, code: 'bad-purchase-token' });
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId }))).toEqual({ status: 400, code: 'bad-purchase-token' });
    expect(deps.calls.length).toBe(0);
  });

  it('test_example_and_unknown_products_are_not_sold', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: Example.googleProductId, purchaseToken: TokenOne }))).toEqual({ status: 404, code: 'no-such-product' });
    expect(await refusal(() => verifyGooglePurchase(deps, Alice, { productId: 'free_everything', purchaseToken: TokenOne }))).toEqual({ status: 404, code: 'no-such-product' });
  });

  it('test_purchase_given_but_not_used_up_is_used_up_on_the_next_try', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne, { consumptionState: 0 }));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    expect(deps.googleSide.purchases.get(TokenOne)?.consumptionState).toBe(1);
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
  });

  it('test_sign_in_to_google_is_kept_between_calls', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    deps.googleSide.purchases.set(TokenTwo, paid(Alice, OrderTwo));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenTwo });
    const signIns = deps.calls.filter((call) => call.url === 'https://oauth2.googleapis.com/token');
    expect(signIns.length).toBe(1);
    expect(signIns[0]?.form.get('grant_type')).toBe('urn:ietf:params:oauth:grant-type:jwt-bearer');
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven * 2);
  });

  it('test_sign_in_to_google_is_made_again_when_it_has_run_out', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    deps.googleSide.purchases.set(TokenTwo, paid(Alice, OrderTwo));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    deps.clock.advance(3600);
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenTwo });
    expect(deps.calls.filter((call) => call.url === 'https://oauth2.googleapis.com/token').length).toBe(2);
  });
});

describe('sweepGoogleVoided', () => {
  it('test_refunded_purchase_loses_what_it_gave', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    deps.googleSide.purchases.set(TokenTwo, paid(Alice, OrderTwo));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenTwo });

    deps.googleSide.voidedPages = [[{ orderId: OrderOne, voidedTimeMillis: String(deps.now().getTime()) }]];
    expect(await sweepGoogleVoided(deps)).toBe(1);
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
    expect((await readPurchase(deps.store, Alice, 'google', OrderOne)).state).toBe('voided');
  });

  it('test_refunded_purchase_sent_again_is_not_given_again', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    deps.googleSide.voidedPages = [[{ orderId: OrderOne, voidedTimeMillis: String(deps.now().getTime()) }]];
    await sweepGoogleVoided(deps);

    expect(await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne })).toEqual({ granted: false, profile: null });
    expect(await coinsOf(deps, Alice)).toBe(0);
  });

  it('test_sweep_reads_every_page_google_has', async () => {
    const deps = await setup();
    deps.googleSide.purchases.set(TokenOne, paid(Alice, OrderOne));
    deps.googleSide.purchases.set(TokenTwo, paid(Alice, OrderTwo));
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenOne });
    await verifyGooglePurchase(deps, Alice, { productId: Coins.googleProductId, purchaseToken: TokenTwo });

    const at = String(deps.now().getTime());
    deps.googleSide.voidedPages = [[{ orderId: OrderOne, voidedTimeMillis: at }], [{ orderId: OrderTwo, voidedTimeMillis: at }]];
    expect(await sweepGoogleVoided(deps)).toBe(2);
    expect(await coinsOf(deps, Alice)).toBe(0);
  });

  it('test_next_sweep_starts_after_the_last_refund_it_saw', async () => {
    const deps = await setup();
    const seen = deps.now().getTime() - 5000;
    deps.googleSide.voidedPages = [[{ orderId: 'GPA.unknown-order', voidedTimeMillis: String(seen) }]];
    expect(await sweepGoogleVoided(deps)).toBe(0);
    await sweepGoogleVoided(deps);
    const sweeps = deps.calls.filter((call) => call.url.includes('/purchases/voidedpurchases'));
    expect(new URL(sweeps[1]?.url ?? '').searchParams.get('startTime')).toBe(String(seen + 1));
  });
});
