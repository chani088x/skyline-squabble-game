import { Tables, type Store } from './store.js';

/** A player's ban (C6): why, until when (null for good), who set it and when. */
export interface Ban {
  reason: string;
  until: string | null;
  by: string;
  at: string;
}

const Row = 'ban';

/** The player's ban if one is in force now; a ban whose time is up counts for nothing. */
export async function activeBan(store: Store, playerId: string, now: Date): Promise<Ban | undefined> {
  const found = await store.get<Ban>(Tables.bans, playerId, Row);
  if (!found) {
    return undefined;
  }

  const ban = found.value;
  return ban.until === null || Date.parse(ban.until) > now.getTime() ? ban : undefined;
}

/** Bans a player until a time, or for good when `until` is null. Every request of theirs is refused from then on. */
export async function banPlayer(store: Store, playerId: string, reason: string, until: Date | null, by: string, now: Date): Promise<Ban> {
  const ban: Ban = { reason, until: until ? until.toISOString() : null, by, at: now.toISOString() };
  await store.upsert(Tables.bans, playerId, Row, ban);
  return ban;
}

/** Lifts a player's ban. */
export async function unbanPlayer(store: Store, playerId: string): Promise<void> {
  await store.remove(Tables.bans, playerId, Row);
}
