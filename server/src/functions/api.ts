import { app, type HttpMethod } from '@azure/functions';
import { manageRoute, playerRoute } from '../http.js';
import * as routes from '../routes.js';
import { appDeps } from '../settings.js';

/**
 * The server's HTTP routes (story 119), under /api. A player route wants "Authorization: Bearer <Unity ID token>";
 * a manage route wants the app's master key (authLevel "admin"; the "admin/" prefix itself is reserved by Azure).
 */
function player(name: string, method: HttpMethod, route: string, handler: routes.PlayerHandler): void {
  app.http(name, { methods: [method], authLevel: 'anonymous', route, handler: playerRoute(() => appDeps(), handler) });
}

function manage(name: string, method: HttpMethod, route: string, handler: routes.ManageHandler): void {
  app.http(name, { methods: [method], authLevel: 'admin', route: 'manage/' + route, handler: manageRoute(() => appDeps(), handler) });
}

player('getProfile', 'GET', 'profile', routes.getProfile);
player('importSave', 'POST', 'profile/import', routes.importSave);
player('postRound', 'POST', 'rounds/{roundId}', routes.postRound);
player('postSoloRound', 'POST', 'solo/{roundId}', routes.postSoloRound);
player('postTrainingFinished', 'POST', 'training/finished', routes.postTrainingFinished);
player('getProducts', 'GET', 'products', routes.getProducts);
player('postSteamLink', 'POST', 'steam/link', routes.postSteamLink);
player('postSteamPurchase', 'POST', 'steam/purchase', routes.postSteamPurchase);
player('postSteamFinalize', 'POST', 'steam/finalize', routes.postSteamFinalize);
player('postGoogleVerify', 'POST', 'google/verify', routes.postGoogleVerify);

manage('manageBan', 'POST', 'ban', routes.postBan);
manage('manageUnban', 'POST', 'unban', routes.postUnban);
manage('managePlayer', 'GET', 'players/{playerId}', routes.getPlayer);
manage('manageDisputes', 'GET', 'disputes', routes.getDisputes);
manage('manageRound', 'GET', 'rounds/{roundId}', routes.getRound);
manage('manageVoid', 'POST', 'void', routes.postVoid);
