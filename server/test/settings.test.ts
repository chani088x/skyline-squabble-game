import { beforeEach, describe, expect, it } from 'vitest';
import { HttpError } from '../src/errors.js';
import { defaultProducts, defaultRules } from '../src/rules.js';
import { appDeps, forgetAppDeps, needGoogle, needSteam } from '../src/settings.js';
import { ProjectId } from './helpers.js';

const Base = { UNITY_PROJECT_ID: ProjectId, GAME_STORAGE: 'UseDevelopmentStorage=true' };

function codeOf(run: () => unknown): { status: number; code: string } {
  try {
    run();
  } catch (error) {
    expect(error).toBeInstanceOf(HttpError);
    return { status: (error as HttpError).status, code: (error as HttpError).code };
  }

  return { status: 200, code: 'made' };
}

beforeEach(() => {
  forgetAppDeps();
});

describe('appDeps', () => {
  it('test_server_without_its_settings_answers_not_configured', () => {
    expect(codeOf(() => appDeps({}))).toEqual({ status: 503, code: 'not-configured' });
    expect(codeOf(() => appDeps({ UNITY_PROJECT_ID: ProjectId }))).toEqual({ status: 503, code: 'not-configured' });
    expect(codeOf(() => appDeps({ GAME_STORAGE: Base.GAME_STORAGE }))).toEqual({ status: 503, code: 'not-configured' });
  });

  it('test_server_with_only_the_base_settings_has_no_shop', () => {
    const deps = appDeps(Base);
    expect(deps.steam).toBeNull();
    expect(deps.google).toBeNull();
    expect(deps.steamSandbox).toBe(true);
    expect(codeOf(() => needSteam(deps))).toEqual({ status: 503, code: 'steam-not-configured' });
    expect(codeOf(() => needGoogle(deps))).toEqual({ status: 503, code: 'google-not-configured' });
  });

  it('test_steam_is_on_its_sandbox_unless_the_setting_says_false', () => {
    expect(appDeps({ ...Base, STEAM_APP_ID: '480', STEAM_PUBLISHER_KEY: 'key', STEAM_SANDBOX: 'true' }).steamSandbox).toBe(true);
    forgetAppDeps();
    expect(appDeps({ ...Base, STEAM_APP_ID: '480', STEAM_PUBLISHER_KEY: 'key', STEAM_SANDBOX: 'yes' }).steamSandbox).toBe(true);
    forgetAppDeps();
    const live = appDeps({ ...Base, STEAM_APP_ID: '480', STEAM_PUBLISHER_KEY: 'key', STEAM_SANDBOX: 'false' });
    expect(live.steamSandbox).toBe(false);
    expect(needSteam(live)).toBe(live.steam);
  });

  it('test_placeholder_settings_from_the_example_file_count_as_not_set', () => {
    const deps = appDeps({ ...Base, STEAM_APP_ID: '<Steam App ID>', STEAM_PUBLISHER_KEY: '<Steamworks publisher Web API key - secret>', GOOGLE_PACKAGE_NAME: '<Android package name>', GOOGLE_SERVICE_ACCOUNT: '<service account JSON on one line - secret>' });
    expect(deps.steam).toBeNull();
    expect(deps.google).toBeNull();
    forgetAppDeps();
    expect(codeOf(() => appDeps({ ...Base, UNITY_PROJECT_ID: '<Unity Dashboard > Project Details > Project ID>' }))).toEqual({ status: 503, code: 'not-configured' });
  });

  it('test_google_key_that_is_not_json_leaves_google_off_and_the_rest_working', () => {
    const deps = appDeps({ ...Base, GOOGLE_PACKAGE_NAME: 'com.example.game', GOOGLE_SERVICE_ACCOUNT: '{not json' });
    expect(deps.google).toBeNull();
    forgetAppDeps();
    expect(appDeps({ ...Base, GOOGLE_PACKAGE_NAME: 'com.example.game', GOOGLE_SERVICE_ACCOUNT: '{"client_email":"a@b.c"}' }).google).toBeNull();
    forgetAppDeps();
    const key = JSON.stringify({ client_email: 'a@b.c', private_key: '-----BEGIN PRIVATE KEY-----\nx\n-----END PRIVATE KEY-----\n' });
    expect(appDeps({ ...Base, GOOGLE_PACKAGE_NAME: 'com.example.game', GOOGLE_SERVICE_ACCOUNT: key }).google).not.toBeNull();
  });

  it('test_settings_are_read_once', () => {
    expect(appDeps(Base)).toBe(appDeps({}));
  });
});

describe('shipped rules', () => {
  it('test_rules_file_names_every_achievement_kind_once', () => {
    expect(new Set(defaultRules.achievementKinds).size).toBe(defaultRules.achievementKinds.length);
    for (const name of ['RoundsWon', 'SetsWon', 'ThrowHits', 'Slaps', 'PerfectRounds', 'LargeThrowHits', 'TrainingFinished', 'HardWins']) {
      expect(defaultRules.achievementKinds).toContain(name);
    }
  });

  it('test_rules_file_limits_are_whole_and_above_nothing', () => {
    const numbers = [
      defaultRules.experience.forPlaying, defaultRules.experience.forWinning, defaultRules.experience.perHit, defaultRules.experience.perSlap, defaultRules.experience.most,
      defaultRules.roundCountCap, defaultRules.maxRecord, defaultRules.achievementMaxCount,
      defaultRules.rounds.minPlayers, defaultRules.rounds.maxPlayers, defaultRules.rounds.reportWindowSeconds, defaultRules.rounds.minAgreeingReports, defaultRules.rounds.rewardedPerDay,
      defaultRules.solo.roundsPerDay, defaultRules.import.experienceMost, defaultRules.import.recordMost, defaultRules.import.achievementMost, defaultRules.requestBodyMost,
    ];
    for (const value of numbers) {
      expect(Number.isInteger(value) && value > 0).toBe(true);
    }

    expect(defaultRules.rounds.minAgreeingReports).toBeGreaterThanOrEqual(2);
    expect(defaultRules.rounds.minPlayers).toBeLessThanOrEqual(defaultRules.rounds.maxPlayers);
  });

  it('test_products_file_has_unique_ids_and_a_dollar_price_each', () => {
    expect(new Set(defaultProducts.map((each) => each.id)).size).toBe(defaultProducts.length);
    expect(new Set(defaultProducts.map((each) => each.steamItemId)).size).toBe(defaultProducts.length);
    for (const product of defaultProducts) {
      expect(Number.isInteger(product.prices['USD']) && (product.prices['USD'] ?? 0) > 0).toBe(true);
    }
  });
});
