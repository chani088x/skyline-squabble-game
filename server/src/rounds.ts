import { HttpError, badRequest } from './errors.js';
import { applyDelta, emptyDelta, updateProfile, type Delta } from './profile.js';
import { kindIndex, wholeNumber, within, type Rules } from './rules.js';
import { Tables, change, type Store } from './store.js';

/** One seat's numbers in a round, as every player's game saw them. */
export interface SeatStats {
  hits: number;
  largeHits: number;
  slaps: number;

  /** Won without losing any health. */
  perfect: boolean;
}

/**
 * A round's result as one player's game reports it (C5). `players` lists the seats in order, a Unity Player ID for a
 * person and null for an AI seat. `winner` is a seat, or -1 for a draw. `setWinner` is the seat that won the set with
 * this round, or null when the set goes on.
 */
export interface RoundReport {
  players: Array<string | null>;
  winner: number;
  setWinner: number | null;
  seats: SeatStats[];
}

/** A round on the server: who must report, what each reported, and how it ended. */
export interface RoundState {
  players: Array<string | null>;
  deadline: string;
  state: 'open' | 'agreed' | 'disputed' | 'expired';
  reports: Record<string, string>;
  rewarded: string[];
}

/** What a report got back. */
export interface RoundAnswer {
  state: RoundState['state'];
  rewarded: boolean;
}

export interface RoundDeps {
  store: Store;
  rules: Rules;
  now: () => Date;
}

const StateRow = 'state';
const OpenPartition = 'open';

/** A round's ID as the game makes it: the match's ID and the round's number. Letters, digits, - and _ only. */
export function checkRoundId(roundId: unknown): string {
  if (typeof roundId !== 'string' || !/^[A-Za-z0-9_-]{8,80}$/.test(roundId)) {
    throw badRequest('bad-round-id');
  }

  return roundId;
}

/** A report read from a request, or a 400. */
export function readReport(rules: Rules, body: unknown): RoundReport {
  if (typeof body !== 'object' || body === null) {
    throw badRequest('bad-report');
  }

  const raw = body as Record<string, unknown>;
  const players = raw['players'];
  if (!Array.isArray(players) || players.length < 2 || players.length > rules.rounds.maxPlayers) {
    throw badRequest('bad-report', 'players');
  }

  const people = players.filter((player) => player !== null);
  if (people.some((player) => typeof player !== 'string' || !/^[A-Za-z0-9_-]{1,64}$/.test(player))) {
    throw badRequest('bad-report', 'players');
  }

  if (new Set(people).size !== people.length) {
    throw badRequest('bad-report', 'a player twice');
  }

  const winner = wholeNumber(raw['winner']);
  if (winner === undefined || winner < -1 || winner >= players.length) {
    throw badRequest('bad-report', 'winner');
  }

  const setWinner = raw['setWinner'] === null || raw['setWinner'] === undefined ? null : wholeNumber(raw['setWinner']);
  if (setWinner === undefined || (setWinner !== null && (setWinner < 0 || setWinner >= players.length))) {
    throw badRequest('bad-report', 'setWinner');
  }

  const seats = raw['seats'];
  if (!Array.isArray(seats) || seats.length !== players.length) {
    throw badRequest('bad-report', 'seats');
  }

  return {
    players: players as Array<string | null>,
    winner,
    setWinner,
    seats: seats.map((seat) => readSeat(seat)),
  };
}

function readSeat(seat: unknown): SeatStats {
  if (typeof seat !== 'object' || seat === null) {
    throw badRequest('bad-report', 'seat');
  }

  const raw = seat as Record<string, unknown>;
  const count = (name: string): number => {
    const value = wholeNumber(raw[name]);
    if (value === undefined || value < 0 || value > 100000) {
      throw badRequest('bad-report', name);
    }

    return value;
  };

  if (typeof raw['perfect'] !== 'boolean') {
    throw badRequest('bad-report', 'perfect');
  }

  return { hits: count('hits'), largeHits: count('largeHits'), slaps: count('slaps'), perfect: raw['perfect'] };
}

/** A report written the same way whoever sent it, so two reports of one round can be compared as text. */
export function canonical(report: RoundReport): string {
  return JSON.stringify({
    players: report.players,
    winner: report.winner,
    setWinner: report.setWinner,
    seats: report.seats.map((seat) => [seat.hits, seat.largeHits, seat.slaps, seat.perfect]),
  });
}

/**
 * What a round brings the player in `seat`, as the game counts it: playing it, winning it, each throw that hit and
 * each slap that landed (each counted up to the round cap), the record, and the achievement counts.
 */
export function roundDelta(rules: Rules, report: RoundReport, seat: number, hardAi = false): Delta {
  const stats = report.seats[seat];
  if (!stats) {
    throw new Error('no seat ' + seat);
  }

  const cap = rules.roundCountCap;
  const won = report.winner === seat;
  const drawn = report.winner === -1;
  const hits = within(stats.hits, cap);
  const largeHits = within(stats.largeHits, cap);
  const slaps = within(stats.slaps, cap);
  const xp = rules.experience;
  const delta = emptyDelta(rules);
  delta.experience = xp.forPlaying + (won ? xp.forWinning : 0) + (xp.perHit * hits) + (xp.perSlap * slaps);
  delta.wins = won ? 1 : 0;
  delta.draws = drawn ? 1 : 0;
  delta.losses = !won && !drawn ? 1 : 0;
  const add = (kind: string, amount: number): void => {
    const index = kindIndex(rules, kind);
    delta.achievements[index] = (delta.achievements[index] ?? 0) + amount;
  };

  add('RoundsWon', won ? 1 : 0);
  add('SetsWon', report.setWinner === seat ? 1 : 0);
  add('ThrowHits', hits);
  add('Slaps', slaps);
  add('PerfectRounds', won && stats.perfect ? 1 : 0);
  add('LargeThrowHits', largeHits);
  add('HardWins', won && hardAi ? 1 : 0);
  return delta;
}

/**
 * One player's report of an online round. The round is rewarded only when the reports agree: at once when every
 * player has reported, or when its window closes ({@link closeDueRounds}). Rewards go to each player who reported,
 * once; a round whose reports differ gives nothing and is kept for a look.
 */
export async function reportRound(deps: RoundDeps, playerId: string, roundId: string, report: RoundReport): Promise<RoundAnswer> {
  const { store, rules } = deps;
  const people = report.players.filter((player): player is string => player !== null);
  if (!people.includes(playerId)) {
    throw new HttpError(403, 'not-in-round');
  }

  if (people.length < rules.rounds.minPlayers) {
    throw badRequest('too-few-players');
  }

  const now = deps.now();
  const text = canonical(report);
  let refused: HttpError | undefined;
  let finished = false;
  const round = await change<RoundState>(
    store,
    Tables.rounds,
    roundId,
    StateRow,
    () => ({
      players: report.players,
      deadline: new Date(now.getTime() + (rules.rounds.reportWindowSeconds * 1000)).toISOString(),
      state: 'open',
      reports: {},
      rewarded: [],
    }),
    (state) => {
      refused = undefined;
      finished = false;
      if (state.state !== 'open') {
        refused = new HttpError(409, 'round-closed');
        return undefined;
      }

      if (playerId in state.reports) {
        refused = new HttpError(409, 'already-reported');
        return undefined;
      }

      if (JSON.stringify(state.players) !== JSON.stringify(report.players)) {
        refused = new HttpError(409, 'other-players');
        return undefined;
      }

      state.reports[playerId] = text;
      const waiting = state.players.filter((player) => player !== null && !(player in state.reports));
      if (waiting.length === 0) {
        decide(rules, state);
        finished = true;
      }

      return state;
    },
  );

  if (refused) {
    throw refused;
  }

  let given: string[] = [];
  if (finished) {
    await store.remove(Tables.openRounds, OpenPartition, roundId);
    given = await reward(deps, roundId, round);
  } else {
    await store.upsert(Tables.openRounds, OpenPartition, roundId, { deadline: round.deadline });
  }

  return { state: round.state, rewarded: given.includes(playerId) };
}

/** Ends a round: agreed when every report is the same and there are enough of them, disputed when they differ. */
function decide(rules: Rules, state: RoundState): void {
  const texts = Object.values(state.reports);
  const same = texts.every((text) => text === texts[0]);
  if (!same) {
    state.state = 'disputed';
  } else if (texts.length >= rules.rounds.minAgreeingReports) {
    state.state = 'agreed';
    state.rewarded = Object.keys(state.reports);
  } else {
    state.state = 'expired';
  }
}

/** Counts one more rewarded online round for the player today (UTC); false when the day's limit is reached. */
async function countForToday(deps: RoundDeps, playerId: string, now: Date): Promise<boolean> {
  let full = false;
  await change<{ count: number }>(deps.store, Tables.roundDays, playerId, now.toISOString().slice(0, 10), () => ({ count: 0 }), (today) => {
    full = today.count >= deps.rules.rounds.rewardedPerDay;
    if (full) {
      return undefined;
    }

    today.count++;
    return today;
  });
  return !full;
}

/**
 * Gives each player the round marks as rewarded what their seat earned, unless they are at the day's limit; a
 * disputed round is kept for a look. The players it gave to.
 */
async function reward(deps: RoundDeps, roundId: string, round: RoundState): Promise<string[]> {
  if (round.state === 'disputed') {
    await deps.store.upsert(Tables.meta, 'disputed', roundId, { at: deps.now().toISOString() });
    for (const playerId of Object.keys(round.reports)) {
      await updateProfile(deps.store, deps.rules, playerId, deps.now(), (profile) => {
        profile.disputes++;
        return profile;
      });
    }

    return [];
  }

  const agreed = Object.values(round.reports)[0];
  if (round.state !== 'agreed' || agreed === undefined) {
    return [];
  }

  const report = JSON.parse(agreed) as { players: Array<string | null>; winner: number; setWinner: number | null; seats: Array<[number, number, number, boolean]> };
  const full: RoundReport = {
    players: report.players,
    winner: report.winner,
    setWinner: report.setWinner,
    seats: report.seats.map(([hits, largeHits, slaps, perfect]) => ({ hits, largeHits, slaps, perfect })),
  };
  const now = deps.now();
  const given: string[] = [];
  for (const playerId of round.rewarded) {
    if (!(await countForToday(deps, playerId, now))) {
      continue;
    }

    const seat = full.players.indexOf(playerId);
    const delta = roundDelta(deps.rules, full, seat);
    await updateProfile(deps.store, deps.rules, playerId, now, (profile) => applyDelta(deps.rules, profile, delta));
    given.push(playerId);
  }

  return given;
}

/** Ends every round whose report window has closed; the timer calls this. How many it ended. */
export async function closeDueRounds(deps: RoundDeps): Promise<number> {
  const { store, rules } = deps;
  const now = deps.now();
  let closed = 0;
  for (const { row: roundId, value } of await store.list<{ deadline: string }>(Tables.openRounds, OpenPartition)) {
    if (Date.parse(value.deadline) > now.getTime()) {
      continue;
    }

    let finished = false;
    const round = await change<RoundState | null>(store, Tables.rounds, roundId, StateRow, () => null, (state) => {
      finished = false;
      if (!state || state.state !== 'open') {
        return undefined;
      }

      decide(rules, state);
      finished = true;
      return state;
    });

    await store.remove(Tables.openRounds, OpenPartition, roundId);
    if (finished && round) {
      await reward(deps, roundId, round);
      closed++;
    }
  }

  return closed;
}

/** The rounds whose reports differed, for a person to look at. */
export async function disputedRounds(store: Store): Promise<Array<{ roundId: string }>> {
  return (await store.list<{ at: string }>(Tables.meta, 'disputed')).map(({ row }) => ({ roundId: row }));
}
