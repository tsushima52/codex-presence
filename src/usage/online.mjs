// Only live, consenting sessions. Restarts intentionally discard the map.
// The next heartbeat repopulates it. No durable storage or event logs.
const lifetime = 90_000;
const shards = 4;
const headers = { 'Cache-Control': 'private, no-store', 'X-Content-Type-Options': 'nosniff' };
// No request-specific headers, credentials, query strings or hostnames in the edge key.
const publicKey = 'https://codex-presence-usage.tsushima525252.workers.dev/v2/online';
const cacheSeconds = 4;

export class ActiveSessions {
  #entries = new Map();

  count(now) {
    for (const [digest, expires] of this.#entries) {
      if (expires > now) break;
      this.#entries.delete(digest);
    }
    return this.#entries.size;
  }

  update(digest, leaving, now) {
    this.count(now);
    // Reinsertion keeps the earliest expiry at the head of the map.
    this.#entries.delete(digest);
    if (!leaving) this.#entries.set(digest, now + lifetime);
  }

  nextExpiry() {
    return this.#entries.values().next().value;
  }
}

const reply = status => new Response(null, { status, headers });

async function digest(text) {
  const hash = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text));
  return Array.from(new Uint8Array(hash), b => b.toString(16).padStart(2, '0')).join('');
}

async function authorized(request, env, equal) {
  const auth = request.headers.get('authorization') || '';
  if (!/^Bearer [a-f0-9]{64}$/.test(auth) || !/^[a-f0-9]{64}$/.test(env.OWNER_SHA256 || '')) return false;
  const encoder = new TextEncoder();
  return equal(encoder.encode(await digest(auth.slice(7))), encoder.encode(env.OWNER_SHA256));
}

async function permitted(request, limiter, scope) {
  const source = request.headers.get('cf-connecting-ip') || 'unknown';
  const key = await digest(scope + Math.floor(Date.now() / 60000) + '/' + source);
  return (await limiter.limit({ key })).success;
}

async function total(bucket) {
  const counts = await Promise.all(Array.from({ length: shards }, (_, i) => bucket(i).size()));
  if (counts.some(n => !Number.isSafeInteger(n) || n < 0)) return null;
  const sum = counts.reduce((a, b) => a + b, 0);
  return Number.isSafeInteger(sum) ? sum : null;
}

// Cache only a validated public aggregate. Never return a stored response directly.
async function cachedCount(cache) {
  try {
    const response = await cache.match(new Request(publicKey));
    if (response?.status !== 200) return null;
    const age = Date.now() - Number(response.headers.get('X-Count-Time'));
    if (!Number.isFinite(age) || age < 0 || age >= cacheSeconds * 1000) return null;
    const data = await response.json();
    if (Number.isSafeInteger(data?.online) && data.online >= 0 && Object.keys(data).length === 1)
      return data.online;
  } catch { /* An unavailable or malformed cache entry is a miss. */ }
  return null;
}

async function remember(cache, online, time) {
  try {
    const value = Response.json({ online }, { headers: {
      'Cache-Control': 'public, max-age=' + cacheSeconds,
      'X-Count-Time': String(time)
    } });
    await cache.put(new Request(publicKey), value);
  } catch { /* A cache failure must not discard a valid live count. */ }
}

export async function serve(request, env, equal, cache, ctx) {
  const { pathname, search } = new URL(request.url);
  if (search || request.headers.has('origin')) return reply(400);
  const v2 = pathname.startsWith('/v2/');
  const version = v2 ? '/v2/' : '/v1/';
  const leaving = pathname === version + 'live/leave';
  const stats = pathname === version + 'online';
  if (!stats && !leaving && pathname !== version + 'live') return reply(404);
  if (request.method !== (stats ? 'GET' : 'POST')) return reply(405);
  // Keep the original Durable Object names exclusively for private v1 clients.
  const bucket = i => env.PRESENCE.getByName((v2 ? 'presence-v2-' : 'presence-') + i);
  if (stats) {
    if (!v2) {
      if (!await authorized(request, env, equal)) return reply(401);
    } else {
      // Check the read budget even on edge hits. Polling does not consume write capacity.
      if (!env.READ_LIMIT) return reply(503);
      if (!await permitted(request, env.READ_LIMIT, 'read/')) return reply(429);
      if (cache) {
        const hit = await cachedCount(cache);
        if (hit !== null) return Response.json({ online: hit }, { headers });
      }
    }
    const time = Date.now();
    const online = await total(bucket);
    if (online === null) return reply(503);
    if (v2 && cache) {
      const store = remember(cache, online, time);
      if (ctx) ctx.waitUntil(store);
      else await store;
    }
    return Response.json({ online }, { headers });
  }

  // Reject browser forms and oversized or streamed bodies before buffering.
  if (request.headers.get('content-length') !== '32' || request.headers.has('content-encoding') ||
      !/^text\/plain(?:;\s*charset=(?:utf-8|us-ascii))?$/i.test(request.headers.get('content-type') || ''))
    return reply(400);
  const session = await request.text();
  if (session.length !== 32 || !/^[0-9a-f]{32}$/.test(session)) return reply(400);

  // Rate-limit abusive bursts at the edge. The object never receives a network address.
  if (!await permitted(request, env.LIMIT, '')) return reply(429);
  const tag = await digest(session);
  await bucket(parseInt(tag[0], 16) % shards).update(tag, leaving);
  return reply(204);
}
