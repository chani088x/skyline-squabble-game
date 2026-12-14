import type { HttpResponseInit } from '@azure/functions';
import { beforeAll, describe, expect, it } from 'vitest';
import { banPlayer } from '../src/bans.js';
import { HttpError } from '../src/errors.js';
import { manageRoute, playerRoute } from '../src/http.js';
import { grantPurchase, recordPurchase } from '../src/purchases.js';
import * as routes from '../src/routes.js';
import { Alice, Bob, Coins, Example, RoundA, TestRules, kind, makeDeps, makeSigner, quietContext, report, request, type RequestOptions, type Signer, type TestDeps } from './helpers.js';

const Xp = TestRules.experience;
const SecondsInADay = 24 * 60 * 60;
const CoinsGiven = Coins.grants.currency?.['coins'] ?? 0;

let signer: Signer;

beforeAll(async () => {
  signer = await makeSigner();
});

interface Answer {
  status: number | undefined;
  body: Record<string, unknown>;
  headers: Record<string, string>;
  logged: unknown[];
}

function answerOf(response: HttpResponseInit, logged: unknown[]): Answer {
  return { status: response.status, body: response.jsonBody as Record<string, unknown>, headers: response.headers as Record<string, string>, logged };
}

async function asPlayer(deps: TestDeps, handler: routes.PlayerHandler, method: 'GET' | 'POST', playerId: string | null, options: RequestOptions = {}): Promise<Answer> {
  const { context, logged } = quietContext();
  const token = playerId === null ? undefined : await signer.token(playerId);
  return answerOf(await playerRoute(() => deps, handler)(request(method, { ...options, ...(token === undefined ? {} : { token }) }), context), logged);
}

async function asManager(deps: TestDeps, handler: routes.ManageHandler, method: 'GET' | 'POST', options: RequestOptions = {}): Promise<Answer> {
  const { context, logged } = quietContext();
  return answerOf(await manageRoute(() => deps, handler)(request(method, options), context), logged);
}

describe('playerRoute', () => {
  it('test_request_with_a_good_token_gets_its_own_profile', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.getProfile, 'GET', Alice);
    expect(answer.status).toBe(200);
    expect((answer.body['profile'] as Record<string, unknown>)['playerId']).toBe(Alice);
    expect('disputes' in (answer.body['profile'] as Record<string, unknown>)).toBe(false);
    expect(answer.headers['Cache-Control']).toBe('no-store');
  });

  it('test_request_without_a_token_never_reaches_the_handler', async () => {
    const deps = makeDeps(signer);
    let reached = false;
    const answer = await asPlayer(deps, async () => { reached = true; return {}; }, 'POST', null, { body: {} });
    expect(answer.status).toBe(401);
    expect(answer.body).toEqual({ error: 'no-token' });
    expect(reached).toBe(false);
  });

  it('test_banned_player_is_refused_until_the_ban_ends', async () => {
    const deps = makeDeps(signer);
    const until = new Date(deps.now().getTime() + (SecondsInADay * 1000));
    await banPlayer(deps.store, Alice, 'cheating', until, 'tester', deps.now());

    let reached = false;
    const refused = await asPlayer(deps, async () => { reached = true; return {}; }, 'GET', Alice);
    expect(refused.status).toBe(403);
    expect(refused.body).toEqual({ error: 'banned', until: until.toISOString() });
    expect(reached).toBe(false);
    expect((await asPlayer(deps, routes.getProfile, 'GET', Bob)).status).toBe(200);

    deps.clock.advance(SecondsInADay + 1);
    expect((await asPlayer(deps, routes.getProfile, 'GET', Alice)).status).toBe(200);
  });

  it('test_ban_with_no_end_does_not_run_out', async () => {
    const deps = makeDeps(signer);
    await banPlayer(deps.store, Alice, 'cheating', null, 'tester', deps.now());
    deps.clock.advance(SecondsInADay * 3650);
    expect((await asPlayer(deps, routes.getProfile, 'GET', Alice)).body).toEqual({ error: 'banned', until: null });
  });

  it('test_body_over_the_limit_is_refused', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.importSave, 'POST', Alice, { raw: '{"padding":"' + 'x'.repeat(TestRules.requestBodyMost) + '"}' });
    expect(answer.status).toBe(413);
    expect(answer.body).toEqual({ error: 'too-big' });
  });

  it('test_body_that_says_it_is_over_the_limit_is_refused_unread', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.importSave, 'POST', Alice, { raw: '{}', headers: { 'content-length': String(TestRules.requestBodyMost + 1) } });
    expect(answer.status).toBe(413);
    expect(answer.body).toEqual({ error: 'too-big' });
  });

  it('test_body_that_is_not_json_is_refused', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.importSave, 'POST', Alice, { raw: '{experience: 1' });
    expect(answer.status).toBe(400);
    expect(answer.body).toEqual({ error: 'bad-json' });
  });

  it('test_unexpected_error_is_logged_and_tells_the_game_nothing', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, async () => { throw new Error('connection string AccountKey=secret'); }, 'GET', Alice);
    expect(answer.status).toBe(500);
    expect(answer.body).toEqual({ error: 'server' });
    expect(answer.logged.some((each) => each instanceof Error && each.message.includes('AccountKey'))).toBe(true);
  });

  it('test_refusal_carries_its_code_and_details', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, async () => { throw new HttpError(502, 'steam-failed', 'Steam refused', { steamCode: 7 }); }, 'GET', Alice);
    expect(answer.status).toBe(502);
    expect(answer.body).toEqual({ error: 'steam-failed', steamCode: 7 });
  });

  it('test_server_that_is_not_set_up_answers_503', async () => {
    const { context } = quietContext();
    const handler = playerRoute(() => { throw new HttpError(503, 'not-configured'); }, routes.getProfile);
    const response = await handler(request('GET', { token: await signer.token(Alice) }), context);
    expect(response.status).toBe(503);
    expect(response.jsonBody).toEqual({ error: 'not-configured' });
  });
});

describe('player routes', () => {
  it('test_two_players_report_a_round_and_see_it_on_their_profiles', async () => {
    const deps = makeDeps(signer);
    const body = report([Alice, Bob], 0, [{ hits: 1 }]);
    expect((await asPlayer(deps, routes.postRound, 'POST', Alice, { body, params: { roundId: RoundA } })).body).toEqual({ state: 'open', rewarded: false });
    expect((await asPlayer(deps, routes.postRound, 'POST', Bob, { body, params: { roundId: RoundA } })).body).toEqual({ state: 'agreed', rewarded: true });
    const profile = (await asPlayer(deps, routes.getProfile, 'GET', Alice)).body['profile'] as Record<string, unknown>;
    expect(profile['experience']).toBe(Xp.forPlaying + Xp.forWinning + Xp.perHit);
    expect(profile['wins']).toBe(1);
  });

  it('test_round_reported_for_someone_else_is_refused', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.postRound, 'POST', Alice, { body: report([Bob, 'CarolCCCCCCCCCCCCCCCCCCCCCCC'], 0), params: { roundId: RoundA } });
    expect(answer.status).toBe(403);
    expect(answer.body).toEqual({ error: 'not-in-round' });
  });

  it('test_round_id_that_is_not_one_is_refused', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.postRound, 'POST', Alice, { body: report([Alice, Bob], 0), params: { roundId: 'r/1' } });
    expect(answer.status).toBe(400);
    expect(answer.body).toEqual({ error: 'bad-round-id' });
  });

  it('test_solo_round_answers_with_the_new_profile', async () => {
    const deps = makeDeps(signer);
    const answer = await asPlayer(deps, routes.postSoloRound, 'POST', Alice, { body: report([Alice, null], 0), params: { roundId: RoundA } });
    expect((answer.body['profile'] as Record<string, unknown>)['experience']).toBe(Xp.forPlaying + Xp.forWinning);
  });

  it('test_import_and_training_answer_with_the_new_profile', async () => {
    const deps = makeDeps(signer);
    const imported = await asPlayer(deps, routes.importSave, 'POST', Alice, { body: { experience: 50, wins: 1, losses: 0, draws: 0, achievements: [] } });
    expect((imported.body['profile'] as Record<string, unknown>)['experience']).toBe(50);
    const trained = await asPlayer(deps, routes.postTrainingFinished, 'POST', Alice);
    expect(((trained.body['profile'] as Record<string, unknown>)['achievements'] as number[])[kind('TrainingFinished')]).toBe(1);
    expect((await asPlayer(deps, routes.importSave, 'POST', Alice, { body: { experience: 50, wins: 1, losses: 0, draws: 0, achievements: [] } })).status).toBe(409);
  });

  it('test_shop_routes_answer_503_until_the_shop_is_set_up', async () => {
    const deps = makeDeps(signer);
    for (const handler of [routes.postSteamLink, routes.postSteamPurchase, routes.postSteamFinalize]) {
      const answer = await asPlayer(deps, handler, 'POST', Alice, { body: {} });
      expect(answer.status).toBe(503);
      expect(answer.body).toEqual({ error: 'steam-not-configured' });
    }

    const google = await asPlayer(deps, routes.postGoogleVerify, 'POST', Alice, { body: {} });
    expect(google.status).toBe(503);
    expect(google.body).toEqual({ error: 'google-not-configured' });
  });

  it('test_example_product_is_listed_only_on_the_sandbox', async () => {
    const sandbox = makeDeps(signer, { steamSandbox: true });
    const live = makeDeps(signer, { steamSandbox: false });
    const ids = async (deps: TestDeps): Promise<string[]> => (((await asPlayer(deps, routes.getProducts, 'GET', Alice)).body['products'] as Array<{ id: string }>).map((each) => each.id));
    expect(await ids(sandbox)).toContain(Example.id);
    expect(await ids(live)).not.toContain(Example.id);
    expect(await ids(live)).toContain(Coins.id);
  });
});

describe('manage routes', () => {
  it('test_ban_for_some_days_refuses_the_player_and_unban_lets_them_back', async () => {
    const deps = makeDeps(signer);
    const days = 2;
    const banned = await asManager(deps, routes.postBan, 'POST', { body: { playerId: Alice, reason: 'reports never match', days, by: 'tester' } });
    expect(banned.status).toBe(200);
    const until = new Date(deps.now().getTime() + (days * SecondsInADay * 1000)).toISOString();
    expect((banned.body['ban'] as Record<string, unknown>)['until']).toBe(until);
    expect((await asPlayer(deps, routes.getProfile, 'GET', Alice)).body).toEqual({ error: 'banned', until });

    expect((await asManager(deps, routes.postUnban, 'POST', { body: { playerId: Alice } })).status).toBe(200);
    expect((await asPlayer(deps, routes.getProfile, 'GET', Alice)).status).toBe(200);
  });

  it('test_ban_with_neither_days_nor_an_end_has_no_end', async () => {
    const deps = makeDeps(signer);
    const banned = await asManager(deps, routes.postBan, 'POST', { body: { playerId: Alice, reason: 'cheating' } });
    expect((banned.body['ban'] as Record<string, unknown>)['until']).toBeNull();
  });

  it.each([
    ['no player', { reason: 'cheating' }, 'bad-player'],
    ['a player ID a table key cannot hold', { playerId: 'a/b', reason: 'cheating' }, 'bad-player'],
    ['no reason', { playerId: Alice }, 'bad-reason'],
    ['an end that is not a time', { playerId: Alice, reason: 'cheating', until: 'tomorrow' }, 'bad-until'],
    ['an end in the past', { playerId: Alice, reason: 'cheating', until: '2020-01-01T00:00:00Z' }, 'bad-until'],
    ['an end that is a number', { playerId: Alice, reason: 'cheating', until: 5 }, 'bad-until'],
  ])('test_ban_with_%s_is_refused', async (_name, body, code) => {
    const deps = makeDeps(signer);
    const answer = await asManager(deps, routes.postBan, 'POST', { body });
    expect(answer.status).toBe(400);
    expect(answer.body).toEqual({ error: code });
    expect((await asPlayer(deps, routes.getProfile, 'GET', Alice)).status).toBe(200);
  });

  it('test_look_at_a_player_shows_disputes_the_ban_and_purchases', async () => {
    const deps = makeDeps(signer);
    await asPlayer(deps, routes.postRound, 'POST', Alice, { body: report([Alice, Bob], 0), params: { roundId: RoundA } });
    await asPlayer(deps, routes.postRound, 'POST', Bob, { body: report([Alice, Bob], 1), params: { roundId: RoundA } });
    await asManager(deps, routes.postBan, 'POST', { body: { playerId: Alice, reason: 'cheating' } });

    const answer = await asManager(deps, routes.getPlayer, 'GET', { params: { playerId: Alice } });
    expect((answer.body['profile'] as Record<string, unknown>)['disputes']).toBe(1);
    expect((answer.body['ban'] as Record<string, unknown>)['reason']).toBe('cheating');
    expect(answer.body['purchases']).toEqual([]);

    expect((await asManager(deps, routes.getDisputes, 'GET')).body).toEqual({ rounds: [{ roundId: RoundA }] });
    const round = (await asManager(deps, routes.getRound, 'GET', { params: { roundId: RoundA } })).body['round'] as { state: string; reports: Record<string, string> };
    expect(round.state).toBe('disputed');
    expect(Object.keys(round.reports).sort()).toEqual([Alice, Bob].sort());
    expect((await asManager(deps, routes.getRound, 'GET', { params: { roundId: 'no-such-round' } })).status).toBe(404);
  });

  it('test_void_takes_back_what_an_order_gave', async () => {
    const deps = makeDeps(signer);
    const orderId = '4242424242';
    await recordPurchase(deps.store, { platform: 'steam', orderId, productId: Coins.id, playerId: Alice, state: 'pending', amount: 99, currency: 'USD', createdAt: deps.now().toISOString(), grantedAt: null, note: null });
    await grantPurchase(deps.store, deps.rules, deps.products, Alice, 'steam', orderId, deps.now());
    const before = (await asPlayer(deps, routes.getProfile, 'GET', Alice)).body['profile'] as { currency: Record<string, number> };
    expect(before.currency['coins']).toBe(CoinsGiven);

    expect((await asManager(deps, routes.postVoid, 'POST', { body: { platform: 'steam', orderId } })).body).toEqual({ platform: 'steam', orderId, voided: true });
    const after = (await asPlayer(deps, routes.getProfile, 'GET', Alice)).body['profile'] as { currency: Record<string, number> };
    expect(after.currency['coins']).toBe(0);

    expect((await asManager(deps, routes.postVoid, 'POST', { body: { platform: 'steam', orderId: '999' } })).status).toBe(404);
    expect((await asManager(deps, routes.postVoid, 'POST', { body: { platform: 'epic', orderId } })).status).toBe(400);
  });
});
