import { SignJWT } from 'jose';
import { beforeAll, describe, expect, it } from 'vitest';
import { unityVerifier, type Verifier } from '../src/auth.js';
import { HttpError } from '../src/errors.js';
import { Alice, ProjectId, makeSigner, type Signer } from './helpers.js';

let signer: Signer;
let verify: Verifier;

beforeAll(async () => {
  signer = await makeSigner();
  verify = unityVerifier({ projectId: ProjectId, keys: signer.keys });
});

async function refusal(authorization: string | null): Promise<string> {
  try {
    await verify(authorization);
  } catch (error) {
    expect(error).toBeInstanceOf(HttpError);
    expect((error as HttpError).status).toBe(401);
    return (error as HttpError).code;
  }

  return 'accepted';
}

describe('unityVerifier', () => {
  it('test_token_from_unity_for_this_project_gives_the_player_id', async () => {
    expect(await verify('Bearer ' + (await signer.token(Alice)))).toBe(Alice);
  });

  it('test_request_without_a_bearer_token_is_refused', async () => {
    expect(await refusal(null)).toBe('no-token');
    expect(await refusal('')).toBe('no-token');
    expect(await refusal('Basic abcdefghijklmnopqrstuvwxyz')).toBe('no-token');
    expect(await refusal(await signer.token(Alice))).toBe('no-token');
  });

  it('test_token_signed_with_another_key_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token(Alice, { forged: true })))).toBe('bad-token');
  });

  it('test_token_that_has_ended_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token(Alice, { expiresIn: -60 })))).toBe('bad-token');
  });

  it('test_token_not_valid_yet_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token(Alice, { notBefore: 600 })))).toBe('bad-token');
  });

  it('test_token_without_a_not_before_claim_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token(Alice, { notBefore: undefined })))).toBe('bad-token');
  });

  it('test_token_from_another_issuer_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token(Alice, { issuer: 'https://example.com' })))).toBe('bad-token');
  });

  it('test_token_for_another_project_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token(Alice, { projectId: 'another-project' })))).toBe('wrong-project');
  });

  it('test_unsigned_token_is_refused', async () => {
    const encode = (value: unknown): string => Buffer.from(JSON.stringify(value)).toString('base64url');
    const seconds = Math.floor(Date.now() / 1000);
    const unsigned = encode({ alg: 'none', typ: 'JWT' }) + '.' + encode({ sub: Alice, project_id: ProjectId, iss: 'https://player-auth.services.api.unity.com', exp: seconds + 600, nbf: seconds - 5 }) + '.';
    expect(await refusal('Bearer ' + unsigned)).toBe('bad-token');
  });

  it('test_token_signed_with_a_shared_secret_is_refused', async () => {
    const seconds = Math.floor(Date.now() / 1000);
    const token = await new SignJWT({ project_id: ProjectId })
      .setProtectedHeader({ alg: 'HS256', kid: 'test-key' })
      .setIssuer('https://player-auth.services.api.unity.com')
      .setSubject(Alice)
      .setNotBefore(seconds - 5)
      .setExpirationTime(seconds + 600)
      .sign(new TextEncoder().encode('a-secret-that-is-long-enough-for-hs256'));
    expect(await refusal('Bearer ' + token)).toBe('bad-token');
  });

  it('test_player_id_with_characters_a_table_key_cannot_hold_is_refused', async () => {
    expect(await refusal('Bearer ' + (await signer.token('alice/../bob')))).toBe('bad-player');
  });

  it('test_verifier_without_a_project_id_is_not_made', () => {
    expect(() => unityVerifier({ projectId: '', keys: signer.keys })).toThrow();
  });
});
