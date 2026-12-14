import { activeBan, banPlayer, unbanPlayer } from './bans.js';
import { HttpError, badRequest } from './errors.js';
import { verifyGooglePurchase } from './google.js';
import type { ManageCall, PlayerCall } from './http.js';
import { finishTraining, importDeviceSave, publicProfile, readProfile } from './profile.js';
import { voidOrder, type Platform, type Purchase } from './purchases.js';
import { checkRoundId, disputedRounds, readReport, reportRound, type RoundState } from './rounds.js';
import { needGoogle, needSteam, type AppDeps } from './settings.js';
import { reportSoloRound } from './solo.js';
import { finalizeSteamPurchase, linkSteam, startSteamPurchase, type SteamDeps } from './steam.js';
import { Tables } from './store.js';

/** What a player route does once the token, the ban and the body are checked. */
export type PlayerHandler = (deps: AppDeps, call: PlayerCall) => Promise<unknown>;

/** What a manage route does; Azure has already asked for the app's master key. */
export type ManageHandler = (deps: AppDeps, call: ManageCall) => Promise<unknown>;

function steamDeps(deps: AppDeps): SteamDeps {
  return { store: deps.store, rules: deps.rules, products: deps.products, steam: needSteam(deps), sandbox: deps.steamSandbox, now: deps.now };
}

/** GET profile: the caller's progress as the server keeps it (C3). */
export const getProfile: PlayerHandler = async (deps, call) => ({
  profile: publicProfile(await readProfile(deps.store, deps.rules, call.playerId, deps.now())),
});

/** POST profile/import: the one-time move of the device's save onto the server. */
export const importSave: PlayerHandler = async (deps, call) => ({
  profile: publicProfile(await importDeviceSave(deps.store, deps.rules, call.playerId, call.body, deps.now())),
});

/** POST rounds/{roundId}: one player's report of an online round (C5). */
export const postRound: PlayerHandler = async (deps, call) => {
  const roundId = checkRoundId(call.params['roundId']);
  return reportRound(deps, call.playerId, roundId, readReport(deps.rules, call.body));
};

/** POST solo/{roundId}: a round against the AI. */
export const postSoloRound: PlayerHandler = async (deps, call) => {
  const roundId = checkRoundId(call.params['roundId']);
  return { profile: publicProfile(await reportSoloRound(deps, call.playerId, roundId, call.body)) };
};

/** POST training/finished: the training course is done. */
export const postTrainingFinished: PlayerHandler = async (deps, call) => ({
  profile: publicProfile(await finishTraining(deps.store, deps.rules, call.playerId, deps.now())),
});

/** GET products: what is for sale; the example product shows only while Steam is on its sandbox. */
export const getProducts: PlayerHandler = async (deps) => ({
  products: deps.products
    .filter((product) => !product.example || deps.steamSandbox)
    .map((product) => ({ id: product.id, description: product.description, prices: product.prices, consumable: product.consumable, googleProductId: product.googleProductId })),
});

/** POST steam/link: ties the caller to their Steam account with a Web API auth ticket. */
export const postSteamLink: PlayerHandler = async (deps, call) => ({
  profile: publicProfile(await linkSteam(steamDeps(deps), call.playerId, call.body)),
});

/** POST steam/purchase: starts a Steam purchase; Steam then asks the player in the overlay. */
export const postSteamPurchase: PlayerHandler = (deps, call) => startSteamPurchase(steamDeps(deps), call.playerId, call.body);

/** POST steam/finalize: takes the money for an approved Steam purchase and gives the product. */
export const postSteamFinalize: PlayerHandler = async (deps, call) => {
  const result = await finalizeSteamPurchase(steamDeps(deps), call.playerId, call.body);
  return { granted: result.granted, profile: result.profile ? publicProfile(result.profile) : null };
};

/** POST google/verify: checks a Google Play purchase with Google and gives the product. */
export const postGoogleVerify: PlayerHandler = async (deps, call) => {
  const result = await verifyGooglePurchase(
    { store: deps.store, rules: deps.rules, products: deps.products, google: needGoogle(deps), now: deps.now },
    call.playerId,
    call.body,
  );
  return { granted: result.granted, profile: result.profile ? publicProfile(result.profile) : null };
};

function managedPlayer(value: unknown): string {
  if (typeof value !== 'string' || !/^[A-Za-z0-9_-]{1,64}$/.test(value)) {
    throw badRequest('bad-player');
  }

  return value;
}

/**
 * POST manage/ban: bans a player (C6). The body names the player and why, and how long: `until` (an ISO time),
 * `days`, or neither for a ban with no end.
 */
export const postBan: ManageHandler = async (deps, call) => {
  const body = (call.body ?? {}) as Record<string, unknown>;
  const playerId = managedPlayer(body['playerId']);
  const reason = body['reason'];
  if (typeof reason !== 'string' || reason.length < 1 || reason.length > 200) {
    throw badRequest('bad-reason');
  }

  const now = deps.now();
  let until: Date | null = null;
  if (typeof body['until'] === 'string') {
    until = new Date(body['until']);
  } else if (typeof body['days'] === 'number' && body['days'] > 0) {
    until = new Date(now.getTime() + (body['days'] * 24 * 60 * 60 * 1000));
  } else if (body['until'] !== undefined && body['until'] !== null) {
    throw badRequest('bad-until');
  }

  if (until && (Number.isNaN(until.getTime()) || until.getTime() <= now.getTime())) {
    throw badRequest('bad-until');
  }

  const by = typeof body['by'] === 'string' ? body['by'].slice(0, 64) : 'manage';
  return { playerId, ban: await banPlayer(deps.store, playerId, reason, until, by, now) };
};

/** POST manage/unban: lifts a player's ban. */
export const postUnban: ManageHandler = async (deps, call) => {
  const playerId = managedPlayer((call.body as Record<string, unknown> | null)?.['playerId']);
  await unbanPlayer(deps.store, playerId);
  return { playerId, ban: null };
};

/** GET manage/players/{playerId}: everything kept about a player: the profile, the ban in force, the purchases. */
export const getPlayer: ManageHandler = async (deps, call) => {
  const playerId = managedPlayer(call.params['playerId']);
  const now = deps.now();
  return {
    profile: await readProfile(deps.store, deps.rules, playerId, now),
    ban: (await activeBan(deps.store, playerId, now)) ?? null,
    purchases: (await deps.store.list<Purchase>(Tables.purchases, playerId)).map(({ value }) => value),
  };
};

/** GET manage/disputes: the rounds whose reports differed. */
export const getDisputes: ManageHandler = async (deps) => ({ rounds: await disputedRounds(deps.store) });

/** GET manage/rounds/{roundId}: a round's reports, to see who said what. */
export const getRound: ManageHandler = async (deps, call) => {
  const roundId = checkRoundId(call.params['roundId']);
  const found = await deps.store.get<RoundState>(Tables.rounds, roundId, 'state');
  if (!found) {
    throw new HttpError(404, 'no-such-round');
  }

  return { roundId, round: found.value };
};

/** POST manage/void: marks an order refunded and takes its grant back, for a refund the server was not told of. */
export const postVoid: ManageHandler = async (deps, call) => {
  const body = (call.body ?? {}) as Record<string, unknown>;
  const platform = body['platform'];
  const orderId = body['orderId'];
  if ((platform !== 'steam' && platform !== 'google') || typeof orderId !== 'string' || !/^[A-Za-z0-9._-]{1,128}$/.test(orderId)) {
    throw badRequest('bad-order');
  }

  if (!(await voidOrder(deps.store, deps.rules, deps.products, platform as Platform, orderId, deps.now()))) {
    throw new HttpError(404, 'no-such-order');
  }

  return { platform, orderId, voided: true };
};
