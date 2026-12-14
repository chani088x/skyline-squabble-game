import { describe, expect, it } from 'vitest';
import { HttpError } from '../src/errors.js';
import { applyDelta, applyGrants, emptyDelta, emptyProfile, finishTraining, importDeviceSave, publicProfile, readProfile, revokeGrants } from '../src/profile.js';
import { MemoryStore } from '../src/store.js';
import { Alice, Clock, TestRules, kind } from './helpers.js';

const Limits = TestRules.import;

function setup(): { store: MemoryStore; clock: Clock } {
  return { store: new MemoryStore(), clock: new Clock() };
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

describe('importDeviceSave', () => {
  it('test_import_within_the_limits_is_added_as_it_is', async () => {
    const { store, clock } = setup();
    const save = { experience: Limits.experienceMost - 1, wins: 4, losses: 3, draws: 1, achievements: [2, 1] };
    const profile = await importDeviceSave(store, TestRules, Alice, save, clock.now());
    expect(profile.experience).toBe(save.experience);
    expect([profile.wins, profile.losses, profile.draws]).toEqual([4, 3, 1]);
    expect(profile.achievements).toEqual([2, 1, 0, 0, 0, 0, 0, 0]);
    expect(profile.imported).toBe(true);
  });

  it('test_import_above_the_limits_is_cut_to_them', async () => {
    const { store, clock } = setup();
    const save = { experience: Limits.experienceMost * 50, wins: Limits.recordMost + 1, losses: -5, draws: 0, achievements: [Limits.achievementMost + 1] };
    const profile = await importDeviceSave(store, TestRules, Alice, save, clock.now());
    expect(profile.experience).toBe(Limits.experienceMost);
    expect(profile.wins).toBe(Limits.recordMost);
    expect(profile.losses).toBe(0);
    expect(profile.achievements[0]).toBe(Limits.achievementMost);
  });

  it('test_second_import_is_refused_and_adds_nothing', async () => {
    const { store, clock } = setup();
    const save = { experience: 100, wins: 1, losses: 0, draws: 0, achievements: [] };
    await importDeviceSave(store, TestRules, Alice, save, clock.now());
    expect(await refusal(() => importDeviceSave(store, TestRules, Alice, save, clock.now()))).toEqual({ status: 409, code: 'already-imported' });
    expect((await readProfile(store, TestRules, Alice, clock.now())).experience).toBe(100);
  });

  it('test_import_is_added_to_what_the_server_already_has', async () => {
    const { store, clock } = setup();
    await finishTraining(store, TestRules, Alice, clock.now());
    const profile = await importDeviceSave(store, TestRules, Alice, { experience: 100, wins: 0, losses: 0, draws: 0, achievements: [1] }, clock.now());
    expect(profile.experience).toBe(100);
    expect(profile.achievements[kind('TrainingFinished')]).toBe(1);
    expect(profile.achievements[0]).toBe(1);
  });

  it.each([
    ['not an object', 'save'],
    ['nothing', null],
    ['a number as text', { experience: '100', wins: 0, losses: 0, draws: 0, achievements: [] }],
    ['a fraction', { experience: 1.5, wins: 0, losses: 0, draws: 0, achievements: [] }],
    ['a missing number', { experience: 1, wins: 0, losses: 0, achievements: [] }],
    ['achievements that are not a list', { experience: 1, wins: 0, losses: 0, draws: 0, achievements: 3 }],
    ['more achievements than there are kinds', { experience: 1, wins: 0, losses: 0, draws: 0, achievements: [1, 1, 1, 1, 1, 1, 1, 1, 1] }],
    ['an achievement that is not a number', { experience: 1, wins: 0, losses: 0, draws: 0, achievements: ['1'] }],
  ])('test_import_with_%s_is_refused', async (_name, save) => {
    const { store, clock } = setup();
    expect(await refusal(() => importDeviceSave(store, TestRules, Alice, save, clock.now()))).toEqual({ status: 400, code: 'bad-import' });
    expect((await readProfile(store, TestRules, Alice, clock.now())).imported).toBe(false);
  });
});

describe('finishTraining', () => {
  it('test_training_finished_twice_counts_once', async () => {
    const { store, clock } = setup();
    await finishTraining(store, TestRules, Alice, clock.now());
    const profile = await finishTraining(store, TestRules, Alice, clock.now());
    expect(profile.achievements[kind('TrainingFinished')]).toBe(1);
  });
});

describe('applyDelta', () => {
  it('test_numbers_stop_at_the_game_limits', () => {
    const profile = emptyProfile(TestRules, Alice, new Clock().now());
    const delta = emptyDelta(TestRules);
    delta.experience = TestRules.experience.most + 1;
    delta.wins = TestRules.maxRecord + 1;
    delta.losses = TestRules.maxRecord + 1;
    delta.draws = TestRules.maxRecord + 1;
    delta.achievements[0] = TestRules.achievementMaxCount + 1;
    applyDelta(TestRules, profile, delta);
    expect(profile.experience).toBe(TestRules.experience.most);
    expect([profile.wins, profile.losses, profile.draws]).toEqual([TestRules.maxRecord, TestRules.maxRecord, TestRules.maxRecord]);
    expect(profile.achievements[0]).toBe(TestRules.achievementMaxCount);
  });
});

describe('grants', () => {
  it('test_entitlement_given_twice_is_held_once', () => {
    const profile = emptyProfile(TestRules, Alice, new Clock().now());
    applyGrants(profile, { entitlements: ['skin-gold'] });
    applyGrants(profile, { entitlements: ['skin-gold'] });
    expect(profile.entitlements).toEqual(['skin-gold']);
  });

  it('test_currency_adds_up_and_a_refund_takes_it_back', () => {
    const profile = emptyProfile(TestRules, Alice, new Clock().now());
    applyGrants(profile, { currency: { coins: 100 } });
    applyGrants(profile, { currency: { coins: 100 } });
    revokeGrants(profile, { currency: { coins: 100 } });
    expect(profile.currency['coins']).toBe(100);
  });

  it('test_refund_of_spent_currency_stops_at_nothing', () => {
    const profile = emptyProfile(TestRules, Alice, new Clock().now());
    applyGrants(profile, { currency: { coins: 30 } });
    revokeGrants(profile, { currency: { coins: 100 }, entitlements: ['skin-gold'] });
    expect(profile.currency['coins']).toBe(0);
    expect(profile.entitlements).toEqual([]);
  });
});

describe('publicProfile', () => {
  it('test_game_is_not_shown_the_dispute_count', () => {
    const profile = emptyProfile(TestRules, Alice, new Clock().now());
    profile.disputes = 3;
    expect('disputes' in publicProfile(profile)).toBe(false);
    expect(publicProfile(profile).playerId).toBe(Alice);
  });
});
