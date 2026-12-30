// The rules: what falls next, what becomes of two alike, the score and the end. Nothing here draws, and nothing is left to chance:
// the same seed and the same drops always give the same game.
import { Sim, WIDTH, HEIGHT } from './sim.js'

export const RADII = [31, 42, 55, 70, 86, 103, 121, 140, 160, 182], LINE = 165, HAND = 80
const FIRST = 5, PAUSE = 32, GRACE = 60, LATE = 120 // only the smallest five are handed out. ticks: between drops, until a new one counts, and over the line until it is over

export class Game {
  constructor(seed) { Object.assign(this, { seed, dice: seed >>> 0 || 1, sim: new Sim(), score: 0, over: false, ready: 0, drops: [], best: 0, danger: 0 }); this.now = this.roll(); this.next = this.roll() }
  roll() { let d = this.dice; d ^= d << 13; d ^= d >>> 17; d ^= d << 5; this.dice = d >>> 0; return this.dice % FIRST }
  get waiting() { return this.sim.tick < this.ready }
  /** Where the one in the hand may be. */
  within(x) { const r = RADII[this.now]; return Math.round(Math.max(r, Math.min(WIDTH - r, x))) }
  /** Lets go of the one in the hand, and gives its body, or null if it is too early. */
  drop(x) {
    if (this.over || this.waiting) return null; x = this.within(x); this.drops.push([this.sim.tick, x]); const off = this.drops.length * 5 % 7 - 3, b = this.sim.add(this.now, x, HAND, RADII[this.now], { vx: 8 * (off || 1) }) // a little to one side, or drops on one spot would stand on each other as a tower
    this.best = Math.max(this.best, this.now); this.now = this.next; this.next = this.roll(); this.ready = this.sim.tick + PAUSE; return b
  }
  /** One tick. Gives what was joined: [{ a, b, into, x, y, points }]. Two of the last kind leave nothing behind. */
  tick() {
    if (this.over) return []; const { sim } = this, joined = [], gone = new Set(); sim.step()
    for (const [a, b] of sim.alike) {
      if (gone.has(a) || gone.has(b) || a.r < a.full || b.r < b.full) continue; gone.add(a); gone.add(b); sim.remove(a); sim.remove(b) // one that still swells waits, so that a chain can be seen
      const kind = a.kind + 1, x = (a.x + b.x) / 2, y = (a.y + b.y) / 2, points = (kind + 1) * kind / 2, last = kind === RADII.length; this.score += last ? 2 * points : points
      const into = last ? null : sim.add(kind, x, y, RADII[kind], { from: 0.68, vx: (a.vx + b.vx) / 2, vy: (a.vy + b.vy) / 2 }); if (into) this.best = Math.max(this.best, kind); joined.push({ a, b, into, x, y, points: last ? 2 * points : points })
    }
    this.danger = 0
    for (const b of sim.bodies) { b.high = b.y - b.r < LINE && sim.tick - b.born > GRACE ? (b.high ?? 0) + 1 : 0; this.danger = Math.max(this.danger, b.high / LATE) }
    if (this.danger >= 1) this.over = true; return joined
  }
}
