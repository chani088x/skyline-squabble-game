/**
 * Runs the server on this machine and talks to it over HTTP (story 119): Azurite stands in for Azure Storage, a small
 * local server stands in for Unity's key set, and the Functions host runs the built code. Nothing here reaches Azure,
 * Unity, Steam or Google. Run it with `npm run build && npm run smoke`.
 */
import { spawn, spawnSync, type ChildProcess } from 'node:child_process';
import { createServer, type Server } from 'node:http';
import path from 'node:path';
import { SignJWT, exportJWK, generateKeyPair } from 'jose';

const Root = path.resolve(import.meta.dirname, '..', '..');
const HostPort = 7089;
const KeysPort = 7098;
const BlobPort = 10100;
const QueuePort = 10101;
const TablePort = 10102;
const Host = 'http://127.0.0.1:' + HostPort;
const Issuer = 'http://127.0.0.1:' + KeysPort;
const ProjectId = 'smoke-project';
const StartSeconds = 120;

/** Azurite's published development account; it works only against a local Azurite. */
const Storage =
  'DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;' +
  'BlobEndpoint=http://127.0.0.1:' + BlobPort + '/devstoreaccount1;QueueEndpoint=http://127.0.0.1:' + QueuePort + '/devstoreaccount1;TableEndpoint=http://127.0.0.1:' + TablePort + '/devstoreaccount1;';

const Functions = [
  'getProfile', 'importSave', 'postRound', 'postSoloRound', 'postTrainingFinished', 'getProducts', 'postSteamLink', 'postSteamPurchase', 'postSteamFinalize',
  'postGoogleVerify', 'manageBan', 'manageUnban', 'managePlayer', 'manageDisputes', 'manageRound', 'manageVoid', 'closeRounds', 'googleVoided',
];

interface Answer {
  status: number;
  body: Record<string, unknown>;
}

interface Running {
  child: ChildProcess;
  output: () => string;
}

const results: Array<{ name: string; passed: boolean; got: string }> = [];

function check(name: string, passed: boolean, got: unknown): void {
  results.push({ name, passed, got: typeof got === 'string' ? got : JSON.stringify(got) });
  console.log((passed ? 'PASS  ' : 'FAIL  ') + name + (passed ? '' : '   got ' + results.at(-1)?.got));
}

function start(command: string, args: string[], env: Record<string, string> = {}): Running {
  let text = '';
  const child = spawn([command, ...args].join(' '), { cwd: Root, env: { ...process.env, ...env }, shell: true, stdio: ['ignore', 'pipe', 'pipe'] });
  child.stdout?.on('data', (chunk: Buffer) => { text += chunk.toString(); });
  child.stderr?.on('data', (chunk: Buffer) => { text += chunk.toString(); });
  return { child, output: () => text };
}

/** Stops a process and everything it started; a plain kill leaves the Functions host's children behind on Windows. */
function stop(running: Running | undefined): void {
  const pid = running?.child.pid;
  if (pid === undefined) {
    return;
  }

  if (process.platform === 'win32') {
    spawnSync('taskkill', ['/PID', String(pid), '/T', '/F'], { stdio: 'ignore' });
  } else {
    running?.child.kill('SIGTERM');
  }
}

async function call(method: 'GET' | 'POST', route: string, options: { token?: string; body?: unknown; raw?: string } = {}): Promise<Answer> {
  const headers: Record<string, string> = {};
  if (options.token) {
    headers['Authorization'] = 'Bearer ' + options.token;
  }

  const text = options.raw ?? (options.body === undefined ? undefined : JSON.stringify(options.body));
  if (text !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  const response = await fetch(Host + '/api/' + route, { method, headers, ...(text === undefined ? {} : { body: text }) });
  const answer = await response.text();
  let body: Record<string, unknown> = {};
  try {
    body = answer ? (JSON.parse(answer) as Record<string, unknown>) : {};
  } catch {
    body = { text: answer.slice(0, 200) };
  }

  return { status: response.status, body };
}

async function waitForHost(running: Running): Promise<void> {
  const until = Date.now() + (StartSeconds * 1000);
  while (Date.now() < until) {
    if (running.child.exitCode !== null) {
      throw new Error('the Functions host stopped:\n' + running.output().slice(-2000));
    }

    try {
      await fetch(Host + '/api/products');
      return;
    } catch {
      await new Promise((resolve) => setTimeout(resolve, 1000));
    }
  }

  throw new Error('the Functions host did not answer in ' + StartSeconds + ' s:\n' + running.output().slice(-2000));
}

function hostEnv(): Record<string, string> {
  return {
    FUNCTIONS_WORKER_RUNTIME: 'node',
    AzureWebJobsStorage: Storage,
    GAME_STORAGE: Storage,
    UNITY_PROJECT_ID: ProjectId,
    UNITY_ISSUER: Issuer,
    UNITY_JWKS_URL: Issuer + '/.well-known/jwks.json',
    STEAM_APP_ID: '',
    STEAM_PUBLISHER_KEY: '',
    GOOGLE_PACKAGE_NAME: '',
    GOOGLE_SERVICE_ACCOUNT: '',
  };
}

function seat(over: Record<string, unknown> = {}): Record<string, unknown> {
  return { hits: 0, largeHits: 0, slaps: 0, perfect: false, ...over };
}

async function main(): Promise<void> {
  const real = await generateKeyPair('RS256');
  const other = await generateKeyPair('RS256');
  const jwk = { ...(await exportJWK(real.publicKey)), kid: 'smoke-key', alg: 'RS256', use: 'sig' };
  const token = (playerId: string, over: { projectId?: string; forged?: boolean } = {}): Promise<string> => {
    const seconds = Math.floor(Date.now() / 1000);
    return new SignJWT({ project_id: over.projectId ?? ProjectId })
      .setProtectedHeader({ alg: 'RS256', kid: 'smoke-key' })
      .setIssuer(Issuer)
      .setSubject(playerId)
      .setNotBefore(seconds - 5)
      .setExpirationTime(seconds + 600)
      .sign(over.forged ? other.privateKey : real.privateKey);
  };

  let keysAsked = 0;
  const keys: Server = createServer((request, response) => {
    if (request.url === '/.well-known/jwks.json') {
      keysAsked++;
      response.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({ keys: [jwk] }));
    } else {
      response.writeHead(404).end();
    }
  });
  await new Promise<void>((resolve) => keys.listen(KeysPort, '127.0.0.1', resolve));

  let azurite: Running | undefined;
  let host: Running | undefined;
  try {
    azurite = start('npx', ['azurite', '--inMemoryPersistence', '--silent', '--skipApiVersionCheck', '--blobPort', String(BlobPort), '--queuePort', String(QueuePort), '--tablePort', String(TablePort)]);
    host = start('npx', ['func', 'start', '--port', String(HostPort)], hostEnv());
    await waitForHost(host);

    const run = Date.now().toString(36);
    const alice = 'SmokeAlice' + run;
    const bob = 'SmokeBob' + run;
    const aliceToken = await token(alice);
    const bobToken = await token(bob);
    const roundId = 'smoke-' + run + '-r1';

    const listed = host.output();
    check('the host loads all ' + Functions.length + ' functions', Functions.every((name) => listed.includes(name)), Functions.filter((name) => !listed.includes(name)));

    check('no token is refused', (await call('GET', 'profile')).status === 401, await call('GET', 'profile'));
    const forged = await call('GET', 'profile', { token: await token(alice, { forged: true }) });
    check('a token signed with another key is refused', forged.status === 401 && forged.body['error'] === 'bad-token', forged);
    const wrongProject = await call('GET', 'profile', { token: await token(alice, { projectId: 'another-project' }) });
    check('a token for another project is refused', wrongProject.status === 401 && wrongProject.body['error'] === 'wrong-project', wrongProject);

    const fresh = await call('GET', 'profile', { token: aliceToken });
    check('a new player has an empty profile', fresh.status === 200 && (fresh.body['profile'] as Record<string, unknown>)['experience'] === 0, fresh);
    check('the key set is fetched once', keysAsked === 1, keysAsked);

    const imported = await call('POST', 'profile/import', { token: aliceToken, body: { experience: 120, wins: 2, losses: 1, draws: 0, achievements: [2, 1] } });
    check('the device save is imported', imported.status === 200 && (imported.body['profile'] as Record<string, unknown>)['experience'] === 120, imported);
    const again = await call('POST', 'profile/import', { token: aliceToken, body: { experience: 120, wins: 2, losses: 1, draws: 0, achievements: [] } });
    check('a second import is refused', again.status === 409 && again.body['error'] === 'already-imported', again);

    const report = { players: [alice, bob], winner: 0, setWinner: null, seats: [seat({ hits: 3, slaps: 2 }), seat({ hits: 1 })] };
    const first = await call('POST', 'rounds/' + roundId, { token: aliceToken, body: report });
    check('the first report leaves the round open', first.status === 200 && first.body['state'] === 'open' && first.body['rewarded'] === false, first);
    const second = await call('POST', 'rounds/' + roundId, { token: bobToken, body: report });
    check('the matching second report rewards the round', second.status === 200 && second.body['state'] === 'agreed' && second.body['rewarded'] === true, second);
    const rewarded = await call('GET', 'profile', { token: aliceToken });
    check('the winner has the round on the profile', (rewarded.body['profile'] as Record<string, unknown>)['experience'] === 120 + 20 + 100 + 30 + 10 && (rewarded.body['profile'] as Record<string, unknown>)['wins'] === 3, rewarded);
    const twice = await call('POST', 'rounds/' + roundId, { token: aliceToken, body: report });
    check('a report after the round ended is refused', twice.status === 409, twice);

    const disputedId = 'smoke-' + run + '-r2';
    await call('POST', 'rounds/' + disputedId, { token: aliceToken, body: { ...report, winner: 0 } });
    const disputed = await call('POST', 'rounds/' + disputedId, { token: bobToken, body: { ...report, winner: 1 } });
    check('reports that differ give nothing', disputed.status === 200 && disputed.body['state'] === 'disputed' && disputed.body['rewarded'] === false, disputed);

    const solo = await call('POST', 'solo/smoke-' + run + '-s1', { token: bobToken, body: { players: [bob, null], winner: 0, setWinner: null, seats: [seat(), seat()], hardAi: true } });
    check('a solo round is rewarded', solo.status === 200 && (solo.body['profile'] as Record<string, unknown>)['wins'] === 1, solo);
    const training = await call('POST', 'training/finished', { token: bobToken });
    check('training finished is kept', training.status === 200 && ((training.body['profile'] as Record<string, unknown>)['achievements'] as number[])[6] === 1, training);

    const products = await call('GET', 'products', { token: aliceToken });
    check('the products are listed', products.status === 200 && Array.isArray(products.body['products']), products);
    const steam = await call('POST', 'steam/link', { token: aliceToken, body: { ticket: 'a11ce0000000000000000000000000aa' } });
    check('the Steam routes answer 503 until Steam is set up', steam.status === 503 && steam.body['error'] === 'steam-not-configured', steam);
    const google = await call('POST', 'google/verify', { token: aliceToken, body: {} });
    check('the Google route answers 503 until Google is set up', google.status === 503 && google.body['error'] === 'google-not-configured', google);

    const big = await call('POST', 'profile/import', { token: bobToken, raw: '{"padding":"' + 'x'.repeat(20000) + '"}' });
    check('a body over the limit is refused', big.status === 413, big);
    const badJson = await call('POST', 'profile/import', { token: bobToken, raw: '{experience' });
    check('a body that is not JSON is refused', badJson.status === 400 && badJson.body['error'] === 'bad-json', badJson);

    const ban = await call('POST', 'manage/ban', { body: { playerId: alice, reason: 'smoke test', days: 1, by: 'smoke' } });
    check('a player is banned', ban.status === 200, ban);
    const banned = await call('GET', 'profile', { token: aliceToken });
    check('a banned player is refused', banned.status === 403 && banned.body['error'] === 'banned' && typeof banned.body['until'] === 'string', banned);
    const look = await call('GET', 'manage/players/' + alice);
    check('a look at a player shows the dispute and the ban', look.status === 200 && (look.body['profile'] as Record<string, unknown>)['disputes'] === 1 && look.body['ban'] !== null, look);
    const disputes = await call('GET', 'manage/disputes');
    check('the disputed round is listed', disputes.status === 200 && (disputes.body['rounds'] as Array<{ roundId: string }>).some((each) => each.roundId === disputedId), disputes);
    const unban = await call('POST', 'manage/unban', { body: { playerId: alice } });
    const back = await call('GET', 'profile', { token: aliceToken });
    check('an unbanned player is let back', unban.status === 200 && back.status === 200, back);

    stop(host);
    host = undefined;
    await new Promise((resolve) => setTimeout(resolve, 3000));

    host = start('npx', ['func', 'start', '--port', String(HostPort), '--enableAuth'], hostEnv());
    await waitForHost(host);
    const locked = await call('POST', 'manage/ban', { body: { playerId: bob, reason: 'no key', days: 1 } });
    check('with keys on, a manage route without the master key is refused', locked.status === 401, locked);
    const lockedLook = await call('GET', 'manage/players/' + bob);
    check('with keys on, a look at a player without the master key is refused', lockedLook.status === 401, lockedLook);
    const open = await call('GET', 'profile', { token: bobToken });
    check('with keys on, a player route needs only the player token, and the refused ban banned nobody', open.status === 200, open);
  } finally {
    stop(host);
    stop(azurite);
    await new Promise<void>((resolve) => keys.close(() => resolve()));
  }

  const failed = results.filter((each) => !each.passed);
  console.log('\n' + (results.length - failed.length) + ' of ' + results.length + ' checks passed');
  process.exitCode = failed.length === 0 ? 0 : 1;
}

main().catch((error: unknown) => {
  console.error(error);
  process.exitCode = 1;
});
