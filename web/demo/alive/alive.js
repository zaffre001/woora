// Keeps a figure alive without a clip: breath, glances, blinks and small moods that never repeat, and answers to a hand.
// It only sets controls, so hair and clothes follow by their own physics, and it works for any rig that has these controls.
//   const alive = new Alive(figure); every frame: alive.step(seconds); figure.frame(seconds)
const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), ease = t => { t = clamp(t, 0, 1); return t * t * t * (t * (6 * t - 15) + 10) }
/** Up within `rise`, down from `fall` on. All are shares of the whole. */
const swell = (u, rise, fall) => ease(u / rise) * (1 - ease((u - fall) / (1 - fall)))

/** Goes to its aim without overshooting, as fast as `rate` (Hz). Any step of time is safe. */
class Follow {
  at = 0; speed = 0
  to(aim, rate, dt) { const f = 2 * Math.PI * rate, e = Math.exp(-f * dt), d = this.at - aim, k = (this.speed + f * d) * dt; this.speed = (this.speed - f * k) * e; return this.at = aim + (d + k) * e }
}

// what she does now and then. u runs from 0 to 1, side is -1 or 1
const MOODS = {
  curious: { long: 3.4, weight: 4, act: (u, side) => { const k = swell(u, 0.3, 0.6); return { tilt: 6 * side * k, turn: 2.5 * side * k, nod: -1.5 * k, happy: 0.3 * k } } },
  sigh: { long: 3.6, weight: 2, act: u => { const up = swell(u, 0.35, 0.4), down = swell(u, 0.65, 0.75); return { breath: 0.5 * up, nod: -2.5 * up + 3 * down, lids: 0.35 * down, shrug: 0.12 * up } } },
  smile: { long: 3.2, weight: 4, act: (u, side) => { const k = swell(u, 0.2, 0.65); return { happy: k, tilt: -2.5 * side * k, lids: 0.12 * k } } },
  away: { long: 2.8, weight: 2, act: (u, side) => { const k = swell(u, 0.15, 0.5); return { lookX: 0.8 * side * k, lookY: 0.3 * k, turn: 5 * side * k, nod: 1.5 * k } } }
}
const POKE = { long: 2.6, act: (u, side) => { const start = ease(u / 0.06) * (1 - ease((u - 0.12) / 0.14)), shy = swell(Math.max(0, u - 0.12), 0.2, 0.6); return { lids: start, turn: -5 * side * start - 4 * side * shy, nod: -3 * start + 2 * shy, tilt: 4 * side * shy, happy: shy, lookX: 0.5 * side * shy } } }

export class Alive {
  /** head: the middle of the face in picture pixels, reach: how far from it a place must be for the widest look. calm: 0 for a figure that hardly moves by itself, 1 for the usual. random can be replaced to get the same again. */
  constructor(figure, { head = [625, 400], reach = 520, calm = 1, random = Math.random } = {}) {
    Object.assign(this, { figure, head, reach, calm, random, time: 0, mood: null, poked: null, seen: null, hand: null, rubbed: -9, side: 1, gust: 100 * random() })
    this.has = new Set(figure.controls.map(c => c.name)); this.limit = Object.fromEntries(figure.controls.map(c => [c.name, c])); this.f = Object.fromEntries(['x', 'y', 'headX', 'headY', 'tilt', 'rub', 'pull', 'body', 'turn', 'nod', 'happy', 'lids', 'breath', 'shrug'].map(n => [n, new Follow()]))
    this.aim = [0, 0]; this.nextLook = 0.6; this.blinkAt = 1.4; this.blinked = -9; this.nextMood = 1.2; this.first = true; this.breath = 0; this.pace = 4.1
  }
  between(a, b) { return a + (b - a) * this.random() }
  /** Something to look at, in picture pixels: where the pointer is. It is forgotten after a while. */
  see(x, y) { this.seen = [clamp((x - this.head[0]) / this.reach, -1, 1), clamp((y - this.head[1]) / this.reach, -1, 1)]; this.seenAt = this.time }
  /** A hand moves over her head. Call it again for as long as it does. */
  rub(x) { this.rubbed = this.time; this.side = Math.sign(x - this.head[0]) || 1; this.mood = null }
  /** A finger touches her cheek. */
  poke(x) { this.poked = { at: this.time, side: Math.sign(x - this.head[0]) || 1 }; this.mood = null }
  /** A hand holds her hair at a place, or null when it lets go. */
  hold(place) { if (this.hand && !place) this.blink(); this.hand = place; if (place) this.mood = null }
  blink() { if (this.time - this.blinked > 0.4) this.blinked = this.time }
  set(name, value) { if (!this.has.has(name)) return; const c = this.limit[name]; this.figure.set(name, clamp(value, c.min, c.max)) }

  step(seconds) {
    const dt = clamp(seconds, 0, 0.1), t = this.time += dt, f = this.f, busy = this.hand || this.poked || t - this.rubbed < 0.8, out = { tilt: 0, turn: 0, nod: 0, happy: 0, lids: 0, lookX: 0, lookY: 0, breath: 0, shrug: 0 }
    const add = (act, k = 1) => { for (const n in act) out[n] += k * act[n] }

    // where she looks: at a hand or the pointer, else about. Mostly near the middle, as people do
    const watching = this.seen && t - this.seenAt < 4
    if (this.hand) this.look([clamp((this.hand[0] - this.head[0]) / this.reach, -1, 1), clamp((this.hand[1] - this.head[1]) / this.reach, -1, 1)])
    else if (watching) this.look(this.seen)
    else if (t > this.nextLook) { const wide = this.random() < 0.3 ? 0.8 : 0.3; this.look([this.between(-wide, wide) * this.calm, this.between(-0.35, 0.4) * wide * this.calm]); this.nextLook = t + this.between(1.4, 4.2) }

    // moods come and go, with rests between them
    if (!this.mood && !busy && t > this.nextMood && this.calm > 0) {
      const names = Object.keys(MOODS).filter(n => n !== this.last && !(watching && n === 'away')); let r = this.random() * names.reduce((s, n) => s + MOODS[n].weight, 0), name = this.first ? 'smile' : names.find(n => (r -= MOODS[n].weight) < 0) ?? names[0]
      this.first = false; this.last = name; this.mood = { ...MOODS[name], name, at: t, side: this.random() < 0.5 ? -1 : 1 }
    }
    if (this.mood) { const u = (t - this.mood.at) / this.mood.long; if (u >= 1) { this.mood = null; this.nextMood = t + this.between(4, 9) } else add(this.mood.act(u, this.mood.side), this.calm) }
    if (this.poked) { const u = (t - this.poked.at) / POKE.long; if (u >= 1) { this.poked = null; this.nextMood = t + this.between(3, 6) } else add(POKE.act(u, this.poked.side)) }
    const rub = f.rub.to(t - this.rubbed < 0.45 ? 1 : 0, t - this.rubbed < 0.45 ? 1.4 : 0.6, dt); add({ happy: 1, lids: 1.05, nod: 3.5, tilt: 4.5 * this.side }, rub)
    const pull = f.pull.to(this.hand ? 1 : 0, 1.5, dt); add({ tilt: 5 * Math.sign(f.x.at || 1), nod: 1 }, pull)

    // a mood that a hand breaks off must not end with a jerk
    for (const [n, rate] of [['turn', 2.5], ['nod', 2.5], ['happy', 2.5], ['lids', 5], ['breath', 2], ['shrug', 2]]) out[n] = f[n].to(out[n], rate, dt)

    // the eyes jump, the head comes after them, and then the eyes need not be turned so far
    const x = f.x.to(this.aim[0], 5, dt), y = f.y.to(this.aim[1], 5, dt), hx = f.headX.to(this.aim[0], 0.75, dt), hy = f.headY.to(this.aim[1], 0.75, dt), drift = (a, b) => Math.sin(a * t + this.gust) * 0.6 + Math.sin(b * t + 2 * this.gust) * 0.4
    if (t > this.blinkAt) { this.blink(); this.blinkAt = t + (this.random() < 0.15 ? 0.45 : this.between(1.8, 5.5)) }
    const b = t - this.blinked, shut = b < 0.09 ? ease(b / 0.09) : b < 0.13 ? 1 : 1 - ease((b - 0.13) / 0.2)
    this.breath += dt / this.pace; if (this.breath >= 1) { this.breath -= 1; this.pace = this.between(3.6, 4.8) }
    const air = this.breath < 0.36 ? ease(this.breath / 0.36) : this.breath < 0.44 ? 1 : 1 - ease((this.breath - 0.44) / 0.46), turn = 8 * hx + out.turn + 0.6 * this.calm * drift(0.43, 0.71)
    this.set('lookX', 1.5 * x - 0.8 * hx + out.lookX); this.set('lookY', 1.5 * y - 0.7 * hy + out.lookY); this.set('headTurn', turn); this.set('headNod', 4.5 * hy + out.nod + 0.4 * this.calm * drift(0.37, 0.83) - 0.5 * air)
    this.set('headTilt', f.tilt.to(out.tilt + 1.5 * hx, 1.6, dt) + 0.6 * this.calm * drift(0.29, 0.53)); this.set('blink', Math.max(shut, out.lids)); this.set('happy', out.happy); this.set('breath', 0.75 * air + out.breath); this.set('shrug', out.shrug)
    this.figure.set('chest.turn', f.body.to(0.22 * turn, 0.6, dt)); this.figure.set('wind', this.calm * (0.2 + 0.55 * drift(0.61, 1.37)))
  }
  look(aim) { if (Math.hypot(aim[0] - this.aim[0], aim[1] - this.aim[1]) > 0.5 && this.random() < 0.5) this.blink(); this.aim = aim }
}
