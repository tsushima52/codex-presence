import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHash, timingSafeEqual } from 'node:crypto';
import { ActiveSessions, serve } from '../src/usage/online.mjs';

const first = 'a'.repeat(32);
const second = 'b'.repeat(32);
const key = 'f'.repeat(64);
const sha = value => createHash('sha256').update(value).digest('hex');
const owner = { authorization: 'Bearer ' + key };

function fixture(cache, ctx) {
  let now = 0;
  const buckets = new Map();
  const updates = [];
  const env = {
    OWNER_SHA256: sha(key),
    LIMIT: { limit: async () => ({ success: true }) },
    READ_LIMIT: { limit: async () => ({ success: true }) },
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
  const api = version => {
    const http = (path, method, headers, body) =>
      serve(new Request('https://counter.invalid/' + version + '/' + path, { method, headers, body }),
        env, timingSafeEqual, cache, ctx);
    const post = (id, path = 'live', headers = {}) => http(path, 'POST', {
      'content-length': String(id.length), 'content-type': 'text/plain', ...headers
    }, id);
    return { http, post };
  };
  const { http, post } = api('v1');
  const v2 = api('v2');
  const count = async () => (await (await http('online', 'GET', owner)).json()).online;
  return { env, http, post, count, updates, v2, buckets, advance: ms => { now += ms; } };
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

test('public v2 counts only v2 sessions and never relies on the v1 owner credential', async () => {
  const f = fixture();
  const publicCount = async () => {
    const r = await f.v2.http('online', 'GET');
    assert.equal(r.status, 200);
    assert.match(r.headers.get('cache-control'), /no-store/);
    return await r.json();
  };
  await f.post(first);
  assert.deepEqual(await publicCount(), { online: 0 });
  assert.equal((await f.v2.post(first)).status, 204);
  await f.v2.post(second);
  assert.deepEqual(await publicCount(), { online: 2 });
  assert.equal(await f.count(), 1);
  assert.equal((await f.http('online', 'GET')).status, 401);
  assert.deepEqual([...f.buckets.keys()].sort(), [
    'presence-0','presence-1','presence-2','presence-3',
    'presence-v2-0','presence-v2-1','presence-v2-2','presence-v2-3'
  ]);
  assert.deepEqual(f.updates, [sha(first), sha(first), sha(second)]);
  await f.post(first, 'live/leave');
  assert.deepEqual(await publicCount(), { online: 2 });
  assert.equal(await f.count(), 0);
  delete f.env.OWNER_SHA256;
  assert.equal((await f.http('online', 'GET', owner)).status, 401);
  f.advance(30000);
  await f.v2.post(first);
  f.advance(60000);
  assert.deepEqual(await publicCount(), { online: 1 });
  f.advance(30000);
  assert.deepEqual(await publicCount(), { online: 0 });
  await f.v2.post(first);
  assert.equal((await f.v2.post(first, 'live/leave')).status, 204);
  assert.deepEqual(await publicCount(), { online: 0 });
});

test('v2 rejects invalid routes, methods, non-hex sessions, encodings and query strings', async () => {
  const { v2, updates } = fixture();
  for (const path of ['live', 'live/leave']) {
    for (const id of ['', key, first.toUpperCase(), 'a'.repeat(31), 'b'.repeat(33), 'f'.repeat(31) + '\n'])
      assert.equal((await v2.post(id, path)).status, 400);
    for (const extra of [{origin:'https://example.com'}, {'content-type':'application/json'},
      {'content-length':'1'}, {'content-encoding':'gzip'}])
      assert.equal((await v2.post(first, path, extra)).status, 400);
    assert.equal((await v2.post(first, path + '?id=x')).status, 400);
    assert.equal((await v2.http(path, 'GET')).status, 405);
  }
  assert.equal((await v2.post(first, 'online')).status, 405);
  assert.equal((await v2.http('online?x=1', 'GET')).status, 400);
  assert.equal((await v2.http('online', 'GET', {origin:'https://example.com'})).status, 400);
  assert.equal((await v2.http('online/', 'GET')).status, 404);
  assert.equal((await v2.http('live/extra', 'GET')).status, 404);
  assert.equal(updates.length, 0);
});

test('v2 read and write budgets are independent and every limit key is a digest', async () => {
  const f = fixture();
  const reads = [], writes = [];
  f.env.READ_LIMIT.limit = async ({key}) => ({ success: reads.push(key) === 1 });
  f.env.LIMIT.limit = async ({key}) => ({ success: writes.push(key) === 1 });
  const source = { 'cf-connecting-ip': '192.0.2.10' };
  assert.equal((await f.v2.http('online', 'GET', source)).status, 200);
  assert.equal((await f.v2.http('online', 'GET', source)).status, 429);
  assert.equal((await f.v2.post(first, 'live', source)).status, 204);
  assert.equal((await f.v2.post(second, 'live', source)).status, 429);
  assert.equal(await f.count(), 0);
  assert.equal(reads.length, 2);
  assert.equal(writes.length, 2);
  assert.notEqual(reads[0], writes[0]);
  for (const id of [...reads, ...writes]) assert.match(id, /^[0-9a-f]{64}$/);
  delete f.env.READ_LIMIT;
  assert.equal((await f.v2.http('online', 'GET')).status, 503);
  assert.equal(await f.count(), 0);
});

function mockCache() {
  const cache = {
    keys: [], values: [],
    async match(request) {
      cache.keys.push(request);
      return cache.values.at(-1)?.clone();
    },
    async put(request, reply) {
      cache.keys.push(request);
      cache.values.push(reply.clone());
    }
  };
  return cache;
}

test('edge cache uses a fixed bare key, counts zero, expires by four seconds and never serves private data', async t => {
  const start = 1800000000000;
  t.mock.method(Date, 'now', () => start);
  const edge = mockCache();
  const tasks = [];
  const f = fixture(edge, { waitUntil: p => tasks.push(p) });
  await f.post(first);
  assert.equal(await f.count(), 1);
  assert.equal(edge.keys.length, 0);
  const r = await f.v2.http('online', 'GET', { ...owner, cookie: 'a=test', 'accept-language':'en' });
  await Promise.all(tasks);
  assert.deepEqual(await r.json(), { online: 0 });
  assert.equal(r.headers.get('x-count-time'), null);
  assert.equal(tasks.length, 1);
  assert.equal(edge.values[0].headers.get('cache-control'), 'public, max-age=4');
  assert.deepEqual(await edge.values[0].clone().json(), { online: 0 });
  await f.v2.post(second);
  f.env.READ_LIMIT.limit = async () => ({success: false});
  assert.equal((await f.v2.http('online', 'GET')).status, 429);
  assert.equal(edge.keys.length, 2);
  f.env.READ_LIMIT.limit = async () => ({success: true});
  Date.now.mock.mockImplementation(() => start + 3999);
  assert.deepEqual(await (await f.v2.http('online', 'GET')).json(), { online: 0 });
  assert.equal(edge.values.length, 1);
  Date.now.mock.mockImplementation(() => start + 4000);
  assert.deepEqual(await (await f.v2.http('online', 'GET')).json(), { online: 1 });
  await Promise.all(tasks);
  assert.equal(edge.values.length, 2);
  assert.equal((await f.http('online', 'GET')).status, 401);
  await f.post(second);
  assert.equal(await f.count(), 2);
  assert.equal(edge.keys.length, 5);
  for (const req of edge.keys) {
    assert.equal(req.url, 'https://codex-presence-usage.tsushima525252.workers.dev/v2/online');
    assert.equal(req.method, 'GET');
    assert.deepEqual([...req.headers], []);
  }
});

test('cache outages, invalid entries and unhealthy buckets do not leak data or cache errors', async () => {
  const cache = mockCache();
  const f = fixture(cache);
  await f.v2.post(first);
  const stamp = { 'X-Count-Time': String(Date.now()) };
  for (const incoming of [
    Response.json({ online: 9 }, { status: 503, headers: stamp }),
    Response.json({ online: 9, other: 'extra' }, { headers: stamp }),
    Response.json({ online: 9 }),
    Response.json({ online: -1 }, { headers: stamp }),
    new Response('bad json', { headers: stamp })
  ]) {
    cache.match = async () => incoming;
    assert.deepEqual(await (await f.v2.http('online','GET')).json(), { online: 1 });
  }
  cache.match = async () => { throw new Error('cache disabled'); };
  cache.put = async () => { throw new Error('cache unavailable'); };
  assert.deepEqual(await (await f.v2.http('online','GET')).json(), { online: 1 });
  const bad = mockCache();
  const g = fixture(bad);
  for (const n of [null, -1, 0.5, '2', Number.MAX_SAFE_INTEGER]) {
    g.env.PRESENCE.getByName = () => ({size: () => n});
    const error = await g.v2.http('online','GET');
    assert.equal(error.status, 503);
    assert.match(error.headers.get('cache-control'), /no-store/);
    assert.equal(bad.values.length, 0);
  }
});
