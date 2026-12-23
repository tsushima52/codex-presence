import { DurableObject } from 'cloudflare:workers';
import { ActiveSessions, serve } from './online.mjs';

export class PresenceBucket extends DurableObject {
  #sessions = new ActiveSessions();
  #timer;

  // One short-lived timer per nonempty bucket. The state is disposable.
  #schedule() {
    if (this.#timer !== undefined) clearTimeout(this.#timer);
    this.#timer = undefined;
    const next = this.#sessions.nextExpiry();
    if (next === undefined) return;
    this.#timer = setTimeout(() => {
      this.#sessions.count(Date.now());
      this.#schedule();
    }, Math.max(1, next - Date.now()));
  }

  update(tag, leaving) {
    this.#sessions.update(tag, leaving, Date.now());
    this.#schedule();
  }

  size() {
    return this.#sessions.count(Date.now());
  }
}

export default {
  async fetch(request, env) {
    try {
      return await serve(request, env, (a, b) => crypto.subtle.timingSafeEqual(a, b));
    } catch {
      return new Response(null, { status: 503, headers: { 'Cache-Control': 'no-store' } });
    }
  }
};
