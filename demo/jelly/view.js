// Shows a game: one woora figure for each body, the one in the hand, and what flies about when two are joined.
import { TICK } from './sim.js'
import { RADII, HAND } from './game.js'
const mix = (a, b, t) => a + (b - a) * t

export class View {
  constructor(stage, kinds, game) { Object.assign(this, { stage, kinds, game, figures: new Map(), ghosts: [], drops: [], texts: [], aim: 450, hand: null }); this.hold() }
  hold() { const g = this.game, f = this.stage.figure(this.kinds[g.now], RADII[g.now]); f.x = f.wasX = this.aim = g.within(this.aim); f.y = HAND; f.age = f.by = 0; this.hand = f }
  /** Lets go. The figure in the hand goes on as it is, still swinging. */
  drop() {
    if (!this.hand) return false; const b = this.game.drop(this.aim); if (!b) return false; this.hand.x = b.x; this.hand.age = 99; this.figures.set(b, this.hand); this.hand = null; return true
  }
  tick() {
    const { game: g, figures } = this, joined = g.tick()
    for (const j of joined) {
      for (const b of [j.a, j.b]) { const f = figures.get(b); figures.delete(b); this.ghosts.push({ f, x: f.x, y: f.y, size: f.size, j, age: 0 }) }
      if (j.into) { const f = this.stage.figure(this.kinds[j.into.kind], j.into.full); f.x = j.x; f.y = j.y; f.age = f.by = 0; figures.set(j.into, f) }
      const n = 8 + 2 * j.a.kind, r = RADII[j.a.kind], colour = this.kinds[j.a.kind].colour
      for (let i = 0; i < n; i++) { const a = 2 * Math.PI * (i + Math.random() / 2) / n, v = r * (4 + 4 * Math.random()); this.drops.push({ x: j.x + r * 0.7 * Math.cos(a), y: j.y + r * 0.7 * Math.sin(a), vx: v * Math.cos(a), vy: v * Math.sin(a) - 200, size: r * (0.07 + 0.09 * Math.random()), age: 0, colour }) }
      this.texts.push({ text: '+' + j.points, x: j.x, y: j.y, age: 0, size: 30 + 3 * j.a.kind })
    }
    for (const b of g.sim.bodies) {
      const f = figures.get(b), t = (g.sim.tick + 71 * b.id) % 230, blink = t < 10 ? 1 - Math.abs(t - 5) / 5 : 0; let by = b.turn - b.wasTurn; if (by > Math.PI) by -= 2 * Math.PI; else if (by < -Math.PI) by += 2 * Math.PI
      f.age++; f.by = by; f.size = b.r; f.tick(b.x - b.wasX, b.y - b.wasY, by, b.turn, b.touch, b.vx / b.r, b.vy / b.r, g.over ? 0 : blink, TICK, g.over); f.size = b.r * (1 + 0.2 * Math.exp(-f.age / 9) * Math.sin(f.age / 3.2)) // a new one swells past its size and comes back
    }
    if (!this.hand && !g.over && !g.waiting) this.hold()
    const h = this.hand; if (h) { const x = g.over ? h.x : mix(h.x, this.aim, 0.35), v = (x - h.x) / TICK / h.kind.radius / h.scale; h.age++; h.size = RADII[g.now] * Math.min(1, 0.3 + h.age / 12); h.tick(x - h.x, 0, 0, 0, [], v, 0, h.age % 170 < 6 ? 1 : 0, TICK); h.wasX = h.x; h.x = x }
    for (const o of this.ghosts) { o.age++; const t = Math.min(1, o.age / 7); o.f.x = mix(o.x, o.j.x, t); o.f.y = mix(o.y, o.j.y, t); o.f.size = o.size * (1 - 0.65 * t * t); if (t === 1) o.f.free() } this.ghosts = this.ghosts.filter(o => o.age < 7)
    for (const d of this.drops) { d.age++; d.x += d.vx * TICK; d.y += d.vy * TICK; d.vy += 1800 * TICK } this.drops = this.drops.filter(d => d.age < 40)
    for (const t of this.texts) { t.age++; t.y -= 1.2 } this.texts = this.texts.filter(t => t.age < 50)
    return joined
  }
  /** share: how far on it is from the last tick to the next. */
  draw(share, over) {
    const all = this.ghosts.map(o => o.f); for (const b of this.game.sim.bodies) { const f = this.figures.get(b); f.x = mix(b.wasX, b.x, share); f.y = mix(b.wasY, b.y, share); f.turn = b.turn - (f.by ?? 0) * (1 - share); all.push(f) }
    if (this.hand) all.push(this.hand); this.stage.draw(all)
    const c = over.canvas, d = devicePixelRatio || 1, w = Math.round(c.clientWidth * d), h = Math.round(c.clientHeight * d); if (c.width !== w || c.height !== h) { c.width = w; c.height = h } over.setTransform(w / this.stage.width, 0, 0, h / this.stage.height, 0, 0); over.clearRect(0, 0, this.stage.width, this.stage.height)
    for (const p of this.drops) { over.globalAlpha = 1 - p.age / 40; over.fillStyle = p.colour; over.beginPath(); over.arc(p.x, p.y, p.size, 0, 7); over.fill() }
    over.textAlign = 'center'; over.lineJoin = 'round'; over.lineWidth = 8; over.strokeStyle = '#12372f'; over.fillStyle = '#fff'; for (const t of this.texts) { over.globalAlpha = Math.min(1, 2 - t.age / 25); over.font = `800 ${t.size}px system-ui, sans-serif`; over.strokeText(t.text, t.x, t.y); over.fillText(t.text, t.x, t.y) } over.globalAlpha = 1
  }
  free() { for (const f of this.figures.values()) f.free(); for (const o of this.ghosts) o.f.free(); this.hand?.free() }
}
