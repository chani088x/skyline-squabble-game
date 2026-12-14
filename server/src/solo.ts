import { HttpError, badRequest } from './errors.js';
import { applyDelta, updateProfile, type Profile } from './profile.js';
import { readReport, roundDelta, type RoundDeps } from './rounds.js';
import { Tables, change } from './store.js';

/**
 * A round against the AI. No one else saw it, so it is taken on the player's word: within the per-round caps, once
 * per round ID, and no more than the day's limit (rules.json, solo). A report has the shape of an online round's,
 * the AI seats null; `hardAi` says the AI was on hard.
 */
export async function reportSoloRound(deps: RoundDeps, playerId: string, roundId: string, body: unknown): Promise<Profile> {
  const { store, rules } = deps;
  if (!rules.solo.rewarded) {
    throw new HttpError(403, 'solo-not-rewarded');
  }

  const report = readReport(rules, body);
  const people = report.players.filter((player) => player !== null);
  if (people.length !== 1 || people[0] !== playerId) {
    throw badRequest('not-solo');
  }

  const hardAi = typeof body === 'object' && body !== null && (body as Record<string, unknown>)['hardAi'] === true;
  const now = deps.now();
  if (!(await store.insert(Tables.soloRounds, playerId, roundId, { at: now.toISOString() }))) {
    throw new HttpError(409, 'already-reported');
  }

  const day = now.toISOString().slice(0, 10);
  let full = false;
  await change<{ count: number }>(store, Tables.soloDays, playerId, day, () => ({ count: 0 }), (today) => {
    full = today.count >= rules.solo.roundsPerDay;
    if (full) {
      return undefined;
    }

    today.count++;
    return today;
  });
  if (full) {
    throw new HttpError(429, 'solo-day-full');
  }

  const delta = roundDelta(rules, report, report.players.indexOf(playerId), hardAi);
  return updateProfile(store, rules, playerId, now, (profile) => applyDelta(rules, profile, delta));
}
