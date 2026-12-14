import { HttpError, badRequest } from './errors.js';
import { kindIndex, wholeNumber, within, type Grants, type Rules } from './rules.js';
import { Tables, change, type Store } from './store.js';

/**
 * A player's progress as the server keeps it (C3): experience, the record, the achievement counts in the order of
 * the game's AchievementKind, what was bought. The device's own save is not trusted; only the server changes this.
 */
export interface Profile {
  playerId: string;
  experience: number;
  wins: number;
  losses: number;
  draws: number;
  achievements: number[];
  entitlements: string[];
  currency: Record<string, number>;
  steamId: string | null;
  imported: boolean;
  disputes: number;
  updatedAt: string;
}

/** What one round, an import or a training run adds to a profile. */
export interface Delta {
  experience: number;
  wins: number;
  losses: number;
  draws: number;
  achievements: number[];
}

const Row = 'profile';

/** A new player's profile: nothing yet. */
export function emptyProfile(rules: Rules, playerId: string, now: Date): Profile {
  return {
    playerId,
    experience: 0,
    wins: 0,
    losses: 0,
    draws: 0,
    achievements: rules.achievementKinds.map(() => 0),
    entitlements: [],
    currency: {},
    steamId: null,
    imported: false,
    disputes: 0,
    updatedAt: now.toISOString(),
  };
}

/** A delta that adds nothing. */
export function emptyDelta(rules: Rules): Delta {
  return { experience: 0, wins: 0, losses: 0, draws: 0, achievements: rules.achievementKinds.map(() => 0) };
}

/** The player's profile, an empty one when they have none yet (it is not written until something changes). */
export async function readProfile(store: Store, rules: Rules, playerId: string, now: Date): Promise<Profile> {
  const found = await store.get<Profile>(Tables.players, playerId, Row);
  return found ? found.value : emptyProfile(rules, playerId, now);
}

/** Changes the player's profile; `edit` returns undefined to leave it as it is. Safe against two requests at once. */
export function updateProfile(store: Store, rules: Rules, playerId: string, now: Date, edit: (profile: Profile) => Profile | undefined): Promise<Profile> {
  return change<Profile>(store, Tables.players, playerId, Row, () => emptyProfile(rules, playerId, now), (profile) => {
    const edited = edit(structuredClone(profile));
    if (edited) {
      edited.updatedAt = now.toISOString();
    }

    return edited;
  });
}

/** A profile with a delta added, every number kept within the game's own limits. */
export function applyDelta(rules: Rules, profile: Profile, delta: Delta): Profile {
  profile.experience = within(profile.experience + delta.experience, rules.experience.most);
  profile.wins = within(profile.wins + delta.wins, rules.maxRecord);
  profile.losses = within(profile.losses + delta.losses, rules.maxRecord);
  profile.draws = within(profile.draws + delta.draws, rules.maxRecord);
  profile.achievements = rules.achievementKinds.map((_, index) =>
    within((profile.achievements[index] ?? 0) + (delta.achievements[index] ?? 0), rules.achievementMaxCount),
  );
  return profile;
}

/** A profile with a product's grants added. */
export function applyGrants(profile: Profile, grants: Grants): Profile {
  for (const entitlement of grants.entitlements ?? []) {
    if (!profile.entitlements.includes(entitlement)) {
      profile.entitlements.push(entitlement);
    }
  }

  for (const [name, amount] of Object.entries(grants.currency ?? {})) {
    profile.currency[name] = (profile.currency[name] ?? 0) + amount;
  }

  return profile;
}

/** A profile with a product's grants taken back, after a refund: currency never below nothing. */
export function revokeGrants(profile: Profile, grants: Grants): Profile {
  profile.entitlements = profile.entitlements.filter((entitlement) => !(grants.entitlements ?? []).includes(entitlement));
  for (const [name, amount] of Object.entries(grants.currency ?? {})) {
    profile.currency[name] = Math.max(0, (profile.currency[name] ?? 0) - amount);
  }

  return profile;
}

/**
 * The one-time move of a device save onto the server: experience, the record and the achievement counts, each cut to
 * the import limits in rules.json before it is added. A second import is refused.
 */
export async function importDeviceSave(store: Store, rules: Rules, playerId: string, body: unknown, now: Date): Promise<Profile> {
  const delta = importDelta(rules, body);
  let already = false;
  const profile = await updateProfile(store, rules, playerId, now, (current) => {
    if (current.imported) {
      already = true;
      return undefined;
    }

    current.imported = true;
    return applyDelta(rules, current, delta);
  });
  if (already) {
    throw new HttpError(409, 'already-imported');
  }

  return profile;
}

/** The device save's numbers as a delta, each cut to the import limits; anything that is not a whole number is refused. */
export function importDelta(rules: Rules, body: unknown): Delta {
  if (typeof body !== 'object' || body === null) {
    throw badRequest('bad-import');
  }

  const save = body as Record<string, unknown>;
  const number = (name: string, most: number): number => {
    const value = wholeNumber(save[name]);
    if (value === undefined) {
      throw badRequest('bad-import', name + ' is not a whole number');
    }

    return within(value, most);
  };

  const counts = save['achievements'];
  if (!Array.isArray(counts) || counts.length > rules.achievementKinds.length) {
    throw badRequest('bad-import', 'achievements');
  }

  return {
    experience: number('experience', rules.import.experienceMost),
    wins: number('wins', rules.import.recordMost),
    losses: number('losses', rules.import.recordMost),
    draws: number('draws', rules.import.recordMost),
    achievements: rules.achievementKinds.map((_, index) => {
      const value = index < counts.length ? wholeNumber(counts[index]) : 0;
      if (value === undefined) {
        throw badRequest('bad-import', 'achievements');
      }

      return within(value, rules.import.achievementMost);
    }),
  };
}

/** Marks the training course finished, once. */
export async function finishTraining(store: Store, rules: Rules, playerId: string, now: Date): Promise<Profile> {
  const index = kindIndex(rules, 'TrainingFinished');
  return updateProfile(store, rules, playerId, now, (profile) => {
    if ((profile.achievements[index] ?? 0) > 0) {
      return undefined;
    }

    profile.achievements[index] = 1;
    return profile;
  });
}

/** What the game is shown of a profile. */
export function publicProfile(profile: Profile): Omit<Profile, 'disputes'> {
  const { disputes: _disputes, ...shown } = profile;
  return shown;
}
