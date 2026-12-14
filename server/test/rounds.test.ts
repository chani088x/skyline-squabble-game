import { describe, expect, it } from 'vitest';
import { HttpError } from '../src/errors.js';
import { readProfile, type Profile } from '../src/profile.js';
import { checkRoundId, closeDueRounds, disputedRounds, readReport, reportRound, type RoundAnswer, type RoundDeps } from '../src/rounds.js';
import { reportSoloRound } from '../src/solo.js';
import { MemoryStore } from '../src/store.js';
import { Alice, Bob, Carol, Clock, Dave, RoundA, RoundB, TestRules, kind, report } from './helpers.js';

const Xp = TestRules.experience;
const Window = TestRules.rounds.reportWindowSeconds;
const SecondsInADay = 24 * 60 * 60;

interface Setup extends RoundDeps {
  store: MemoryStore;
  clock: Clock;
}

function setup(): Setup {
  const clock = new Clock();
  return { store: new MemoryStore(), rules: structuredClone(TestRules), now: clock.now, clock };
}

function send(deps: Setup, playerId: string, roundId: string, body: Record<string, unknown>): Promise<RoundAnswer> {
  return reportRound(deps, playerId, roundId, readReport(deps.rules, body));
}

function profileOf(deps: Setup, playerId: string): Promise<Profile> {
  return readProfile(deps.store, deps.rules, playerId, deps.now());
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

describe('reportRound', () => {
  it('test_round_is_not_rewarded_until_the_other_player_reports_the_same', async () => {
    const deps = setup();
    const body = report([Alice, Bob], 0, [{ hits: 3, largeHits: 1, slaps: 2, perfect: true }, { hits: 1 }], 0);

    expect(await send(deps, Alice, RoundA, body)).toEqual({ state: 'open', rewarded: false });
    expect((await profileOf(deps, Alice)).experience).toBe(0);

    expect(await send(deps, Bob, RoundA, body)).toEqual({ state: 'agreed', rewarded: true });
    const alice = await profileOf(deps, Alice);
    expect(alice.experience).toBe(Xp.forPlaying + Xp.forWinning + (Xp.perHit * 3) + (Xp.perSlap * 2));
    expect([alice.wins, alice.losses, alice.draws]).toEqual([1, 0, 0]);
    expect(alice.achievements[kind('RoundsWon')]).toBe(1);
    expect(alice.achievements[kind('SetsWon')]).toBe(1);
    expect(alice.achievements[kind('ThrowHits')]).toBe(3);
    expect(alice.achievements[kind('Slaps')]).toBe(2);
    expect(alice.achievements[kind('PerfectRounds')]).toBe(1);
    expect(alice.achievements[kind('LargeThrowHits')]).toBe(1);
    expect(alice.achievements[kind('HardWins')]).toBe(0);

    const bob = await profileOf(deps, Bob);
    expect(bob.experience).toBe(Xp.forPlaying + Xp.perHit);
    expect([bob.wins, bob.losses, bob.draws]).toEqual([0, 1, 0]);
    expect(bob.achievements[kind('RoundsWon')]).toBe(0);
    expect(bob.achievements[kind('SetsWon')]).toBe(0);
  });

  it('test_round_won_after_taking_damage_in_a_set_that_goes_on_counts_no_perfect_round_and_no_set', async () => {
    const deps = setup();
    const body = report([Alice, Bob], 0, [{ perfect: false }], null);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    const alice = await profileOf(deps, Alice);
    expect(alice.achievements[kind('RoundsWon')]).toBe(1);
    expect(alice.achievements[kind('PerfectRounds')]).toBe(0);
    expect(alice.achievements[kind('SetsWon')]).toBe(0);
  });

  it('test_set_won_by_the_other_player_counts_for_them_only', async () => {
    const deps = setup();
    const body = report([Alice, Bob], 0, [{}, { perfect: true }], 1);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    expect((await profileOf(deps, Alice)).achievements[kind('SetsWon')]).toBe(0);
    expect((await profileOf(deps, Bob)).achievements[kind('SetsWon')]).toBe(1);
    expect((await profileOf(deps, Bob)).achievements[kind('PerfectRounds')]).toBe(0);
  });

  it('test_draw_counts_as_a_draw_for_everyone', async () => {
    const deps = setup();
    const body = report([Alice, Bob], -1);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    for (const playerId of [Alice, Bob]) {
      const profile = await profileOf(deps, playerId);
      expect([profile.wins, profile.losses, profile.draws]).toEqual([0, 0, 1]);
      expect(profile.experience).toBe(Xp.forPlaying);
    }
  });

  it('test_ai_seat_winning_is_a_loss_for_the_people', async () => {
    const deps = setup();
    const body = report([Alice, Bob, null], 2);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    expect((await profileOf(deps, Alice)).losses).toBe(1);
    expect((await profileOf(deps, Bob)).losses).toBe(1);
  });

  it('test_reports_that_name_different_winners_give_nothing_and_are_kept', async () => {
    const deps = setup();
    await send(deps, Alice, RoundA, report([Alice, Bob], 0));
    expect(await send(deps, Bob, RoundA, report([Alice, Bob], 1))).toEqual({ state: 'disputed', rewarded: false });
    for (const playerId of [Alice, Bob]) {
      const profile = await profileOf(deps, playerId);
      expect(profile.experience).toBe(0);
      expect(profile.wins).toBe(0);
      expect(profile.disputes).toBe(1);
    }

    expect(await disputedRounds(deps.store)).toEqual([{ roundId: RoundA }]);
  });

  it('test_reports_that_differ_by_one_hit_give_nothing', async () => {
    const deps = setup();
    await send(deps, Alice, RoundA, report([Alice, Bob], 0, [{ hits: 30 }]));
    expect((await send(deps, Bob, RoundA, report([Alice, Bob], 0, [{ hits: 3 }]))).state).toBe('disputed');
    expect((await profileOf(deps, Alice)).experience).toBe(0);
  });

  it('test_counts_above_the_round_cap_earn_only_the_cap', async () => {
    const deps = setup();
    deps.rules.experience.most = 1000000;
    const cap = deps.rules.roundCountCap;
    const body = report([Alice, Bob], 1, [{ hits: cap + 500, largeHits: cap + 500, slaps: cap + 500 }]);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    const alice = await profileOf(deps, Alice);
    expect(alice.experience).toBe(Xp.forPlaying + (Xp.perHit * cap) + (Xp.perSlap * cap));
    expect(alice.achievements[kind('ThrowHits')]).toBe(cap);
    expect(alice.achievements[kind('LargeThrowHits')]).toBe(cap);
    expect(alice.achievements[kind('Slaps')]).toBe(cap);
  });

  it('test_same_player_reporting_twice_is_refused', async () => {
    const deps = setup();
    await send(deps, Alice, RoundA, report([Alice, Bob], 0));
    expect(await refusal(() => send(deps, Alice, RoundA, report([Alice, Bob], 0)))).toEqual({ status: 409, code: 'already-reported' });
    expect(await refusal(() => send(deps, Alice, RoundA, report([Alice, Bob], 1)))).toEqual({ status: 409, code: 'already-reported' });
  });

  it('test_player_who_was_not_in_the_round_cannot_report_it', async () => {
    const deps = setup();
    expect(await refusal(() => send(deps, Carol, RoundA, report([Alice, Bob], 0)))).toEqual({ status: 403, code: 'not-in-round' });
  });

  it('test_report_naming_other_players_than_the_first_is_refused', async () => {
    const deps = setup();
    await send(deps, Alice, RoundA, report([Alice, Bob], 0));
    expect(await refusal(() => send(deps, Bob, RoundA, report([Bob, Alice], 0)))).toEqual({ status: 409, code: 'other-players' });
    expect(await refusal(() => send(deps, Bob, RoundA, report([Alice, Bob, Carol], 0)))).toEqual({ status: 409, code: 'other-players' });
  });

  it('test_round_with_one_person_is_not_an_online_round', async () => {
    const deps = setup();
    expect(await refusal(() => send(deps, Alice, RoundA, report([Alice, null], 0)))).toEqual({ status: 400, code: 'too-few-players' });
  });

  it('test_report_after_the_round_ended_is_refused_and_changes_nothing', async () => {
    const deps = setup();
    const body = report([Alice, Bob, Carol], 0);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    deps.clock.advance(Window + 1);
    await closeDueRounds(deps);
    expect(await refusal(() => send(deps, Carol, RoundA, body))).toEqual({ status: 409, code: 'round-closed' });
    expect((await profileOf(deps, Carol)).experience).toBe(0);
  });

  it('test_rounds_rewarded_in_a_day_stop_at_the_day_limit', async () => {
    const deps = setup();
    const most = deps.rules.rounds.rewardedPerDay;
    const body = report([Alice, Bob], -1);
    for (let index = 0; index < most; index++) {
      await send(deps, Alice, 'day-round-' + index, body);
      expect((await send(deps, Bob, 'day-round-' + index, body)).rewarded).toBe(true);
    }

    await send(deps, Alice, 'day-round-over', body);
    expect(await send(deps, Bob, 'day-round-over', body)).toEqual({ state: 'agreed', rewarded: false });
    expect((await profileOf(deps, Alice)).draws).toBe(most);
    expect((await profileOf(deps, Bob)).draws).toBe(most);

    deps.clock.advance(SecondsInADay);
    await send(deps, Alice, 'next-day-round', body);
    expect((await send(deps, Bob, 'next-day-round', body)).rewarded).toBe(true);
    expect((await profileOf(deps, Alice)).draws).toBe(most + 1);
  });
});

describe('closeDueRounds', () => {
  it('test_round_with_one_report_ends_with_nothing_when_its_window_closes', async () => {
    const deps = setup();
    await send(deps, Alice, RoundA, report([Alice, Bob], 0));
    deps.clock.advance(Window + 1);
    expect(await closeDueRounds(deps)).toBe(1);
    expect((await profileOf(deps, Alice)).experience).toBe(0);
    expect(await refusal(() => send(deps, Bob, RoundA, report([Alice, Bob], 0)))).toEqual({ status: 409, code: 'round-closed' });
  });

  it('test_round_two_of_three_agree_on_rewards_those_two_when_its_window_closes', async () => {
    const deps = setup();
    const body = report([Alice, Bob, Carol], 2);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    deps.clock.advance(Window + 1);
    expect(await closeDueRounds(deps)).toBe(1);
    expect((await profileOf(deps, Alice)).experience).toBe(Xp.forPlaying);
    expect((await profileOf(deps, Bob)).experience).toBe(Xp.forPlaying);
    expect((await profileOf(deps, Carol)).experience).toBe(0);
    expect((await profileOf(deps, Carol)).wins).toBe(0);
  });

  it('test_round_two_of_three_disagree_on_gives_nothing_when_its_window_closes', async () => {
    const deps = setup();
    await send(deps, Alice, RoundA, report([Alice, Bob, Carol], 0));
    await send(deps, Bob, RoundA, report([Alice, Bob, Carol], 1));
    deps.clock.advance(Window + 1);
    await closeDueRounds(deps);
    expect((await profileOf(deps, Alice)).experience).toBe(0);
    expect((await profileOf(deps, Bob)).experience).toBe(0);
    expect(await disputedRounds(deps.store)).toEqual([{ roundId: RoundA }]);
  });

  it('test_round_inside_its_window_stays_open', async () => {
    const deps = setup();
    const body = report([Alice, Bob], 0);
    await send(deps, Alice, RoundA, body);
    deps.clock.advance(Window - 1);
    expect(await closeDueRounds(deps)).toBe(0);
    expect((await send(deps, Bob, RoundA, body)).rewarded).toBe(true);
  });

  it('test_closing_twice_rewards_once', async () => {
    const deps = setup();
    const body = report([Alice, Bob, Carol, Dave], 0);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    await send(deps, Carol, RoundB, report([Carol, Dave], 0));
    deps.clock.advance(Window + 1);
    expect(await closeDueRounds(deps)).toBe(2);
    expect(await closeDueRounds(deps)).toBe(0);
    expect((await profileOf(deps, Alice)).wins).toBe(1);
    expect((await profileOf(deps, Alice)).experience).toBe(Xp.forPlaying + Xp.forWinning);
  });

  it('test_round_everyone_reported_is_not_rewarded_again_by_the_timer', async () => {
    const deps = setup();
    const body = report([Alice, Bob], 0);
    await send(deps, Alice, RoundA, body);
    await send(deps, Bob, RoundA, body);
    deps.clock.advance(Window + 1);
    expect(await closeDueRounds(deps)).toBe(0);
    expect((await profileOf(deps, Alice)).wins).toBe(1);
  });
});

describe('readReport', () => {
  const good = report([Alice, Bob], 0);

  it('test_report_as_the_game_sends_it_is_read', () => {
    expect(readReport(TestRules, good)).toEqual(good);
  });

  it.each([
    ['nothing', null],
    ['text', 'report'],
    ['one seat', report([Alice], 0)],
    ['more seats than a round holds', report([Alice, Bob, Carol, Dave, 'Eve'], 0)],
    ['a player twice', report([Alice, Alice], 0)],
    ['a player that is not text', { ...good, players: [Alice, 7] }],
    ['a player ID a table key cannot hold', { ...good, players: [Alice, 'bob/../x'] }],
    ['a winner past the seats', { ...good, winner: 2 }],
    ['a winner below a draw', { ...good, winner: -2 }],
    ['a winner that is a fraction', { ...good, winner: 0.5 }],
    ['a set winner past the seats', { ...good, setWinner: 2 }],
    ['a set winner that is text', { ...good, setWinner: '0' }],
    ['fewer stats than seats', { ...good, seats: [{ hits: 0, largeHits: 0, slaps: 0, perfect: false }] }],
    ['stats that are not an object', { ...good, seats: [1, 2] }],
    ['a negative count', report([Alice, Bob], 0, [{ hits: -1 }])],
    ['a count that is text', { ...good, seats: [{ hits: '1', largeHits: 0, slaps: 0, perfect: false }, { hits: 0, largeHits: 0, slaps: 0, perfect: false }] }],
    ['perfect that is not yes or no', { ...good, seats: [{ hits: 0, largeHits: 0, slaps: 0, perfect: 1 }, { hits: 0, largeHits: 0, slaps: 0, perfect: false }] }],
  ])('test_report_with_%s_is_refused', (_name, body) => {
    let caught: unknown;
    try {
      readReport(TestRules, body);
    } catch (error) {
      caught = error;
    }

    expect(caught).toBeInstanceOf(HttpError);
    expect((caught as HttpError).status).toBe(400);
    expect((caught as HttpError).code).toBe('bad-report');
  });
});

describe('checkRoundId', () => {
  it('test_round_id_of_letters_digits_dash_and_underscore_is_taken', () => {
    expect(checkRoundId(RoundA)).toBe(RoundA);
  });

  it.each([['short', 'r1'], ['with a slash', 'match/0001/r1'], ['not text', 12345678], ['missing', undefined], ['over 80 characters', 'r'.repeat(81)]])('test_round_id_%s_is_refused', (_name, roundId) => {
    expect(() => checkRoundId(roundId)).toThrow(HttpError);
  });
});

describe('reportSoloRound', () => {
  it('test_solo_win_on_hard_is_rewarded_at_once_and_counts_a_hard_win', async () => {
    const deps = setup();
    const profile = await reportSoloRound(deps, Alice, RoundA, { ...report([Alice, null], 0, [{ hits: 2 }]), hardAi: true });
    expect(profile.experience).toBe(Xp.forPlaying + Xp.forWinning + (Xp.perHit * 2));
    expect(profile.wins).toBe(1);
    expect(profile.achievements[kind('HardWins')]).toBe(1);
  });

  it('test_solo_win_not_on_hard_counts_no_hard_win', async () => {
    const deps = setup();
    const profile = await reportSoloRound(deps, Alice, RoundA, report([Alice, null], 0));
    expect(profile.achievements[kind('HardWins')]).toBe(0);
    expect(profile.achievements[kind('RoundsWon')]).toBe(1);
  });

  it('test_solo_round_sent_twice_is_rewarded_once', async () => {
    const deps = setup();
    await reportSoloRound(deps, Alice, RoundA, report([Alice, null], 0));
    expect(await refusal(() => reportSoloRound(deps, Alice, RoundA, report([Alice, null], 0)))).toEqual({ status: 409, code: 'already-reported' });
    expect((await profileOf(deps, Alice)).wins).toBe(1);
  });

  it('test_solo_rounds_in_a_day_stop_at_the_day_limit', async () => {
    const deps = setup();
    const most = deps.rules.solo.roundsPerDay;
    for (let index = 0; index < most; index++) {
      await reportSoloRound(deps, Alice, 'solo-round-' + index, report([Alice, null], 0));
    }

    expect(await refusal(() => reportSoloRound(deps, Alice, 'solo-round-over', report([Alice, null], 0)))).toEqual({ status: 429, code: 'solo-day-full' });
    expect((await profileOf(deps, Alice)).wins).toBe(most);

    deps.clock.advance(SecondsInADay);
    expect((await reportSoloRound(deps, Alice, 'solo-next-day', report([Alice, null], 0))).wins).toBe(most + 1);
  });

  it('test_round_with_another_person_is_not_solo', async () => {
    const deps = setup();
    expect(await refusal(() => reportSoloRound(deps, Alice, RoundA, report([Alice, Bob], 0)))).toEqual({ status: 400, code: 'not-solo' });
    expect(await refusal(() => reportSoloRound(deps, Alice, RoundA, report([Bob, null], 0)))).toEqual({ status: 400, code: 'not-solo' });
  });

  it('test_solo_rounds_give_nothing_when_the_rules_say_so', async () => {
    const deps = setup();
    deps.rules.solo.rewarded = false;
    expect(await refusal(() => reportSoloRound(deps, Alice, RoundA, report([Alice, null], 0)))).toEqual({ status: 403, code: 'solo-not-rewarded' });
  });
});
