import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash, timingSafeEqual } from 'node:crypto';
import { ActiveSessions, serve } from '../src/usage/online.mjs';

const first = 'a'.repeat(32);
const second = 'b'.repeat(32);
const key = 'f'.repeat(64);
const sha = value => createHash('sha256').update(value).digest('hex');
const owner = { authorization: 'Bearer ' + key };

function fixture() {
  let now = 0;
  const buckets = new Map();
  const updates = [];
  const env = {
    OWNER_SHA256: sha(key),
    LIMIT: { limit: async () => ({ success: true }) },
    PRESENCE: {
      getByName(name) {
        if (!buckets.has(name)) buckets.set(name, new ActiveSessions());
        const sessions = buckets.get(name);
        return {
          update: (id, leaving) => {
            updates.push(id);
            sessions.update(id, leaving, now);
          },
          size: () => sessions.count(now)
        };
      }
    }
  };
  const http = (path, method, headers, body) =>
    serve(new Request('https://counter.invalid/v1/' + path, { method, headers, body }), env, timingSafeEqual);
  const post = (id, path = 'live', headers = {}) => http(path, 'POST', {
    'content-length': String(id.length), 'content-type': 'text/plain', ...headers
  }, id);
  const count = async () => (await (await http('online', 'GET', owner)).json()).online;
  return { env, http, post, count, updates, advance: ms => { now += ms; } };
}

test('repeated activity, leave, resume and exact expiration across buckets', async () => {
  const { post, count, advance, updates } = fixture();
  assert.equal(await count(), 0);
  assert.equal((await post(first)).status, 204);
  await post(second);
  assert.equal(await count(), 2);
  assert.deepEqual(updates, [sha(first), sha(second)]);
  advance(30000);
  await post(first);
  assert.equal(await count(), 2);
  advance(59999);
  assert.equal(await count(), 2);
  advance(1);
  assert.equal(await count(), 1);
  await post(first, 'live/leave');
  await post(first, 'live/leave');
  assert.equal(await count(), 0);
  await post(first);
  advance(90000);
  assert.equal(await count(), 0);
});

test('owner key never doubles as a session and untrusted clients cannot read counts', async () => {
  const { http, env, post } = fixture();
  await post(first);
  for (const token of ['', 'Bearer ' + first, 'Bearer ' + sha(key), 'Bearer ' + 'c'.repeat(64)]) {
    const reply = await http('online', 'GET', { authorization: token });
    assert.equal(reply.status, 401);
    assert.equal(await reply.text(), '');
  }
  const reply = await http('online', 'GET', owner);
  assert.match(reply.headers.get('cache-control'), /no-store/);
  assert.deepEqual(await reply.json(), { online: 1 });
  delete env.OWNER_SHA256;
  assert.equal((await http('online', 'GET', owner)).status, 401);
});

test('reject invalid bodies, paths, methods, browser forms and rate-limited requests', async () => {
  const { http, post, env, updates } = fixture();
  for (const id of ['', 'Z'.repeat(32), 'a'.repeat(31), 'b'.repeat(33), 'f'.repeat(31) + '\n'])
    assert.equal((await post(id)).status, 400);
  for (const headers of [{origin:'https://example.com'}, {'content-type':'application/json'},
    {'content-length':'0'}, {'content-encoding':'gzip'}])
    assert.equal((await post(first, 'live', headers)).status, 400);
  assert.equal((await post(first, 'live?id=example')).status, 400);
  assert.equal((await post(first, 'other')).status, 404);
  assert.equal((await http('live', 'GET')).status, 405);
  assert.equal((await post(first, 'online')).status, 405);
  env.LIMIT.limit = async () => ({success:false});
  assert.equal((await post(first)).status, 429);
  assert.equal(updates.length, 0);
});

test('unavailable storage is not reported as zero', async () => {
  const f = fixture();
  f.env.PRESENCE.getByName = () => ({size: () => null});
  assert.equal((await f.http('online', 'GET', owner)).status, 503);
});
