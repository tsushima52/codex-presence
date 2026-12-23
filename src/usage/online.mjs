// Only live, consenting sessions. Restarts intentionally discard the map.
// The next heartbeat repopulates it. No durable storage or event logs.
const lifetime = 90_000;
const shards = 4;
const headers = { 'Cache-Control': 'private, no-store', 'X-Content-Type-Options': 'nosniff' };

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

export async function serve(request, env, equal) {
  const { pathname, search } = new URL(request.url);
  if (search || request.headers.has('origin')) return reply(400);
  const leaving = pathname === '/v1/live/leave';
  const stats = pathname === '/v1/online';
  if (!stats && !leaving && pathname !== '/v1/live') return reply(404);
  if (request.method !== (stats ? 'GET' : 'POST')) return reply(405);
  const bucket = i => env.PRESENCE.getByName('presence-' + i);
  if (stats) {
    if (!await authorized(request, env, equal)) return reply(401);
    const counts = await Promise.all(Array.from({ length: shards }, (_, i) => bucket(i).size()));
    if (counts.some(n => !Number.isSafeInteger(n) || n < 0)) return reply(503);
    return Response.json({ online: counts.reduce((a, b) => a + b, 0) }, { headers });
  }

  // Reject browser forms and oversized or streamed bodies before buffering.
  if (request.headers.get('content-length') !== '32' || request.headers.has('content-encoding') ||
      !/^text\/plain(?:;\s*charset=(?:utf-8|us-ascii))?$/i.test(request.headers.get('content-type') || ''))
    return reply(400);
  const session = await request.text();
  if (session.length !== 32 || !/^[0-9a-f]{32}$/.test(session)) return reply(400);

  // Rate-limit abusive bursts at the edge. The object never receives a network address.
  const source = request.headers.get('cf-connecting-ip') || 'unknown';
  const key = await digest(Math.floor(Date.now() / 60000) + '/' + source);
  if (!(await env.LIMIT.limit({ key })).success) return reply(429);
  const tag = await digest(session);
  await bucket(parseInt(tag[0], 16) % shards).update(tag, leaving);
  return reply(204);
}
