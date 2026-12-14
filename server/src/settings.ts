import { unityVerifier } from './auth.js';
import { HttpError } from './errors.js';
import { GooglePlayApi, type ServiceAccount } from './google.js';
import type { BaseDeps } from './http.js';
import { defaultProducts, defaultRules, type Product } from './rules.js';
import { SteamApi } from './steam.js';
import { TableStore } from './store.js';

/** Everything the functions use, made once from the app's settings (environment variables). */
export interface AppDeps extends BaseDeps {
  products: Product[];
  steam: SteamApi | null;
  steamSandbox: boolean;
  google: GooglePlayApi | null;
}

let made: AppDeps | null = null;

/** Drops what {@link appDeps} made, so the next call reads the settings again; for the tests. */
export function forgetAppDeps(): void {
  made = null;
}

/** A setting's value, or undefined when it is missing or still the <placeholder> from the example file. */
function setting(env: NodeJS.ProcessEnv, name: string): string | undefined {
  const value = env[name]?.trim();
  return value && !/^<.*>$/.test(value) ? value : undefined;
}

/** The Google service account from its setting, or null when it is not the key file's JSON. */
function serviceAccount(text: string | undefined): ServiceAccount | null {
  if (!text) {
    return null;
  }

  try {
    const account = JSON.parse(text) as Partial<ServiceAccount> | null;
    return account && typeof account.client_email === 'string' && typeof account.private_key === 'string'
      ? { client_email: account.client_email, private_key: account.private_key }
      : null;
  } catch {
    return null;
  }
}

/**
 * The functions' dependencies from the settings; see local.settings.example.json for the names. Steam and Google are
 * left out when their settings are missing, and their routes answer 503 until they are set.
 */
export function appDeps(env: NodeJS.ProcessEnv = process.env): AppDeps {
  if (made) {
    return made;
  }

  const projectId = setting(env, 'UNITY_PROJECT_ID');
  const storage = setting(env, 'GAME_STORAGE');
  if (!projectId || !storage) {
    throw new HttpError(503, 'not-configured', 'UNITY_PROJECT_ID and GAME_STORAGE must be set');
  }

  const steamKey = setting(env, 'STEAM_PUBLISHER_KEY');
  const steamApp = setting(env, 'STEAM_APP_ID');
  const steamSandbox = setting(env, 'STEAM_SANDBOX') !== 'false';
  const packageName = setting(env, 'GOOGLE_PACKAGE_NAME');
  const account = serviceAccount(setting(env, 'GOOGLE_SERVICE_ACCOUNT'));
  made = {
    store: new TableStore(storage),
    rules: defaultRules,
    products: defaultProducts,
    verify: unityVerifier({ projectId, issuer: setting(env, 'UNITY_ISSUER'), jwksUrl: setting(env, 'UNITY_JWKS_URL') }),
    now: () => new Date(),
    steam: steamKey && steamApp ? new SteamApi({ appId: steamApp, publisherKey: steamKey, sandbox: steamSandbox, ticketIdentity: setting(env, 'STEAM_TICKET_IDENTITY') ?? 'skyline-squabble-server' }) : null,
    steamSandbox,
    google: packageName && account ? new GooglePlayApi({ packageName, serviceAccount: account }) : null,
  };
  return made;
}

/** The Steam API, or a 503 while it is not set up. */
export function needSteam(deps: AppDeps): SteamApi {
  if (!deps.steam) {
    throw new HttpError(503, 'steam-not-configured');
  }

  return deps.steam;
}

/** The Google Play API, or a 503 while it is not set up. */
export function needGoogle(deps: AppDeps): GooglePlayApi {
  if (!deps.google) {
    throw new HttpError(503, 'google-not-configured');
  }

  return deps.google;
}
