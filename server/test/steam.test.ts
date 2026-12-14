import { describe, expect, it } from 'vitest';
import { HttpError } from '../src/errors.js';
import { readProfile } from '../src/profile.js';
import { readPurchase, voidOrder } from '../src/purchases.js';
import { finalizeSteamPurchase, linkSteam, startSteamPurchase, type SteamDeps } from '../src/steam.js';
import { MemoryStore } from '../src/store.js';
import { Alice, Bob, Clock, Coins, Example, Skin, SteamIdAlice, SteamIdBob, TestRules, TicketAlice, TicketBob, fakeFetch, steamApi, steamFailure, steamOk, type FakeCall } from './helpers.js';

const CoinsGiven = Coins.grants.currency?.['coins'] ?? 0;

interface Steam {
  /** What FinalizeTxn answers; the test changes it. */
  finalize: unknown;

  /** The status QueryTxn reports. */
  status: string;

  /** What InitTxn answers. */
  init: unknown;
}

interface Setup extends SteamDeps {
  store: MemoryStore;
  calls: FakeCall[];
  steamSide: Steam;
}

function setup(sandbox = true): Setup {
  const clock = new Clock();
  const steamSide: Steam = { finalize: steamOk(), status: 'Approved', init: steamOk({ orderid: '1', transid: '2' }) };
  const { fetch, calls } = fakeFetch((call) => {
    if (call.url.includes('AuthenticateUserTicket')) {
      const ticket = call.form.get('ticket');
      const steamId = ticket === TicketAlice ? SteamIdAlice : ticket === TicketBob ? SteamIdBob : null;
      return steamId ? steamOk({ result: 'OK', steamid: steamId, ownersteamid: steamId, vacbanned: false, publisherbanned: false }) : { response: { error: { errorcode: 101, errordesc: 'Invalid ticket' } } };
    }

    if (call.url.includes('InitTxn')) {
      return steamSide.init;
    }

    if (call.url.includes('FinalizeTxn')) {
      return steamSide.finalize;
    }

    if (call.url.includes('QueryTxn')) {
      return steamOk({ orderid: call.form.get('orderid'), status: steamSide.status, steamid: SteamIdAlice });
    }

    return new Response('not found', { status: 404 });
  });
  return { store: new MemoryStore(), rules: structuredClone(TestRules), products: [Coins, Skin, Example], steam: steamApi(fetch, sandbox), sandbox, now: clock.now, calls, steamSide };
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

function callsTo(deps: Setup, method: string): FakeCall[] {
  return deps.calls.filter((call) => call.url.includes(method));
}

describe('linkSteam', () => {
  it('test_ticket_steam_accepts_ties_the_player_to_that_steam_account', async () => {
    const deps = setup();
    const profile = await linkSteam(deps, Alice, { ticket: TicketAlice });
    expect(profile.steamId).toBe(SteamIdAlice);
    const [call] = callsTo(deps, 'AuthenticateUserTicket');
    expect(call?.url.startsWith('https://partner.steam-api.com/ISteamUserAuth/AuthenticateUserTicket/v1/')).toBe(true);
    expect(call?.form.get('identity')).toBe('test-identity');
    expect(call?.form.get('appid')).toBe('480');
  });

  it('test_ticket_steam_refuses_links_nothing', async () => {
    const deps = setup();
    expect(await refusal(() => linkSteam(deps, Alice, { ticket: 'deadbeefdeadbeefdeadbeef' }))).toEqual({ status: 403, code: 'bad-steam-ticket' });
    expect((await readProfile(deps.store, deps.rules, Alice, deps.now())).steamId).toBeNull();
  });

  it('test_ticket_that_is_not_hex_never_reaches_steam', async () => {
    const deps = setup();
    expect(await refusal(() => linkSteam(deps, Alice, { ticket: 'not-a-ticket&key=x' }))).toEqual({ status: 400, code: 'bad-ticket' });
    expect(await refusal(() => linkSteam(deps, Alice, null))).toEqual({ status: 400, code: 'bad-ticket' });
    expect(deps.calls.length).toBe(0);
  });

  it('test_steam_account_of_one_player_cannot_be_linked_by_another', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    expect(await refusal(() => linkSteam(deps, Bob, { ticket: TicketAlice }))).toEqual({ status: 409, code: 'steam-linked-elsewhere' });
    expect((await readProfile(deps.store, deps.rules, Bob, deps.now())).steamId).toBeNull();
  });

  it('test_linking_the_same_steam_account_again_is_fine', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    expect((await linkSteam(deps, Alice, { ticket: TicketAlice })).steamId).toBe(SteamIdAlice);
  });

  it('test_player_with_a_steam_account_cannot_take_a_second', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    expect(await refusal(() => linkSteam(deps, Alice, { ticket: TicketBob }))).toEqual({ status: 409, code: 'steam-already-linked' });
    expect((await readProfile(deps.store, deps.rules, Alice, deps.now())).steamId).toBe(SteamIdAlice);
    expect((await linkSteam(deps, Bob, { ticket: TicketBob })).steamId).toBe(SteamIdBob);
  });
});

describe('startSteamPurchase', () => {
  it('test_purchase_is_priced_by_the_server_and_sent_to_the_sandbox', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    const { orderId } = await startSteamPurchase(deps, Alice, { productId: Coins.id, currency: 'KRW', language: 'ko', amount: 1, price: 1 });
    expect(orderId).toMatch(/^\d{1,19}$/);
    const [call] = callsTo(deps, 'InitTxn');
    expect(call?.url).toBe('https://partner.steam-api.com/ISteamMicroTxnSandbox/InitTxn/v3/');
    expect(call?.method).toBe('POST');
    expect(call?.form.get('orderid')).toBe(orderId);
    expect(call?.form.get('steamid')).toBe(SteamIdAlice);
    expect(call?.form.get('currency')).toBe('KRW');
    expect(call?.form.get('amount[0]')).toBe(String(Coins.prices['KRW']));
    expect(call?.form.get('itemid[0]')).toBe(String(Coins.steamItemId));
    expect(call?.form.get('qty[0]')).toBe('1');
    expect(call?.form.get('language')).toBe('ko');
    expect((await readPurchase(deps.store, Alice, 'steam', orderId)).state).toBe('pending');
    expect(await coinsOf(deps, Alice)).toBe(0);
  });

  it('test_live_purchases_go_to_the_real_interface', async () => {
    const deps = setup(false);
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    await startSteamPurchase(deps, Alice, { productId: Coins.id });
    expect(callsTo(deps, 'InitTxn')[0]?.url).toBe('https://partner.steam-api.com/ISteamMicroTxn/InitTxn/v3/');
  });

  it.each([['a currency the product has no price in', 'EUR'], ['a name every object has', 'toString'], ['a name every object has', 'constructor'], ['no currency', undefined]])('test_purchase_asked_in_%s_is_priced_in_dollars', async (_name, currency) => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    await startSteamPurchase(deps, Alice, { productId: Coins.id, currency });
    const [call] = callsTo(deps, 'InitTxn');
    expect(call?.form.get('currency')).toBe('USD');
    expect(call?.form.get('amount[0]')).toBe(String(Coins.prices['USD']));
  });

  it('test_purchase_without_a_linked_steam_account_is_refused', async () => {
    const deps = setup();
    expect(await refusal(() => startSteamPurchase(deps, Alice, { productId: Coins.id }))).toEqual({ status: 409, code: 'steam-not-linked' });
    expect(callsTo(deps, 'InitTxn').length).toBe(0);
  });

  it('test_product_that_does_not_exist_is_refused', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    expect(await refusal(() => startSteamPurchase(deps, Alice, { productId: 'everything-free' }))).toEqual({ status: 404, code: 'no-such-product' });
    expect(await refusal(() => startSteamPurchase(deps, Alice, null))).toEqual({ status: 404, code: 'no-such-product' });
  });

  it('test_example_product_is_sold_on_the_sandbox_only', async () => {
    const live = setup(false);
    await linkSteam(live, Alice, { ticket: TicketAlice });
    expect(await refusal(() => startSteamPurchase(live, Alice, { productId: Example.id }))).toEqual({ status: 403, code: 'example-product' });

    const sandbox = setup(true);
    await linkSteam(sandbox, Alice, { ticket: TicketAlice });
    expect((await startSteamPurchase(sandbox, Alice, { productId: Example.id })).orderId).toMatch(/^\d+$/);
  });

  it('test_purchase_steam_refuses_to_start_is_marked_failed', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    deps.steamSide.init = steamFailure(7, 'User not allowed to purchase');
    expect(await refusal(() => startSteamPurchase(deps, Alice, { productId: Coins.id }))).toEqual({ status: 502, code: 'steam-failed' });
    const orderId = callsTo(deps, 'InitTxn')[0]?.form.get('orderid') ?? '';
    expect((await readPurchase(deps.store, Alice, 'steam', orderId)).state).toBe('failed');
  });
});

describe('finalizeSteamPurchase', () => {
  async function started(deps: Setup, productId = Coins.id): Promise<string> {
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    return (await startSteamPurchase(deps, Alice, { productId })).orderId;
  }

  it('test_approved_purchase_is_charged_and_then_given', async () => {
    const deps = setup();
    const orderId = await started(deps);
    const result = await finalizeSteamPurchase(deps, Alice, { orderId });
    expect(result.granted).toBe(true);
    expect(result.profile?.currency['coins']).toBe(CoinsGiven);
    expect(callsTo(deps, 'FinalizeTxn')[0]?.url).toBe('https://partner.steam-api.com/ISteamMicroTxnSandbox/FinalizeTxn/v2/');
    expect(callsTo(deps, 'FinalizeTxn')[0]?.form.get('orderid')).toBe(orderId);
    expect((await readPurchase(deps.store, Alice, 'steam', orderId)).state).toBe('granted');
  });

  it('test_finalizing_twice_gives_the_product_once', async () => {
    const deps = setup();
    const orderId = await started(deps);
    await finalizeSteamPurchase(deps, Alice, { orderId });
    expect(await finalizeSteamPurchase(deps, Alice, { orderId })).toEqual({ granted: false, profile: null });
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
    expect(callsTo(deps, 'FinalizeTxn').length).toBe(1);
  });

  it('test_entitlement_bought_is_on_the_profile', async () => {
    const deps = setup();
    const orderId = await started(deps, Skin.id);
    expect((await finalizeSteamPurchase(deps, Alice, { orderId })).profile?.entitlements).toEqual(Skin.grants.entitlements);
  });

  it('test_another_players_order_is_not_found', async () => {
    const deps = setup();
    const orderId = await started(deps);
    expect(await refusal(() => finalizeSteamPurchase(deps, Bob, { orderId }))).toEqual({ status: 404, code: 'no-such-order' });
    expect(await coinsOf(deps, Bob)).toBe(0);
    expect(callsTo(deps, 'FinalizeTxn').length).toBe(0);
  });

  it('test_order_id_that_is_not_a_number_is_refused', async () => {
    const deps = setup();
    expect(await refusal(() => finalizeSteamPurchase(deps, Alice, { orderId: '12&appid=1' }))).toEqual({ status: 400, code: 'bad-order-id' });
    expect(await refusal(() => finalizeSteamPurchase(deps, Alice, {}))).toEqual({ status: 400, code: 'bad-order-id' });
  });

  it('test_purchase_steam_did_not_charge_gives_nothing_and_is_marked_failed', async () => {
    const deps = setup();
    const orderId = await started(deps);
    deps.steamSide.finalize = steamFailure(100, 'Insufficient funds');
    deps.steamSide.status = 'Failed';
    expect(await refusal(() => finalizeSteamPurchase(deps, Alice, { orderId }))).toEqual({ status: 502, code: 'steam-failed' });
    expect(await coinsOf(deps, Alice)).toBe(0);
    expect((await readPurchase(deps.store, Alice, 'steam', orderId)).state).toBe('failed');
    expect(await refusal(() => finalizeSteamPurchase(deps, Alice, { orderId }))).toEqual({ status: 409, code: 'order-failed' });
  });

  it('test_purchase_steam_says_went_through_after_a_failed_finalize_is_given', async () => {
    const deps = setup();
    const orderId = await started(deps);
    deps.steamSide.finalize = new Response('timeout', { status: 504 });
    deps.steamSide.status = 'Succeeded';
    expect((await finalizeSteamPurchase(deps, Alice, { orderId })).granted).toBe(true);
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
    expect(callsTo(deps, 'QueryTxn')[0]?.url.startsWith('https://partner.steam-api.com/ISteamMicroTxnSandbox/QueryTxn/v3/?')).toBe(true);
  });
});

describe('voidOrder', () => {
  it('test_refunded_order_takes_its_grant_back_once', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    const first = (await startSteamPurchase(deps, Alice, { productId: Coins.id })).orderId;
    const second = (await startSteamPurchase(deps, Alice, { productId: Coins.id })).orderId;
    await finalizeSteamPurchase(deps, Alice, { orderId: first });
    await finalizeSteamPurchase(deps, Alice, { orderId: second });

    expect(await voidOrder(deps.store, deps.rules, deps.products, 'steam', first, deps.now())).toBe(true);
    expect(await voidOrder(deps.store, deps.rules, deps.products, 'steam', first, deps.now())).toBe(true);
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
    expect((await readPurchase(deps.store, Alice, 'steam', first)).state).toBe('voided');
    expect((await readPurchase(deps.store, Alice, 'steam', second)).state).toBe('granted');
  });

  it('test_order_voided_before_it_was_given_is_never_given_and_takes_nothing', async () => {
    const deps = setup();
    await linkSteam(deps, Alice, { ticket: TicketAlice });
    const given = (await startSteamPurchase(deps, Alice, { productId: Coins.id })).orderId;
    await finalizeSteamPurchase(deps, Alice, { orderId: given });
    const { orderId } = await startSteamPurchase(deps, Alice, { productId: Coins.id });
    await voidOrder(deps.store, deps.rules, deps.products, 'steam', orderId, deps.now());
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
    expect(await refusal(() => finalizeSteamPurchase(deps, Alice, { orderId }))).toEqual({ status: 409, code: 'order-voided' });
    expect(await coinsOf(deps, Alice)).toBe(CoinsGiven);
  });

  it('test_order_nobody_made_is_not_voided', async () => {
    const deps = setup();
    expect(await voidOrder(deps.store, deps.rules, deps.products, 'steam', '12345', deps.now())).toBe(false);
  });
});
