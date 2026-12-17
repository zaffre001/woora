// From what the camera sees of a face to the controls of the figure. No camera and no page in here, so it can be tested alone.

const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v)), ramp = (v, lo, hi) => clamp((v - lo) / (hi - lo), 0, 1), DEG = 180 / Math.PI

/** What MediaPipe's FaceLandmarker found, in plain numbers, or null without a face. Left and right are the person's own. Degrees: yaw to the right of the picture, pitch down and roll clockwise are positive. */
export function read(result) {
  const shapes = result.faceBlendshapes?.[0]?.categories, m = result.facialTransformationMatrixes?.[0]?.data; if (!shapes || !m) return null
  const s = Object.fromEntries(shapes.map(c => [c.categoryName, c.score])), n = Math.hypot(m[8], m[9], m[10]) || 1
  return {
    yaw: Math.atan2(m[8], m[10]) * DEG, pitch: -Math.asin(clamp(m[9] / n, -1, 1)) * DEG, roll: Math.atan2(m[4], m[5]) * DEG, x: m[12], y: -m[13], // the matrix has its columns one after another, y up
    blinkL: s.eyeBlinkLeft, blinkR: s.eyeBlinkRight, lookX: (s.eyeLookOutLeft - s.eyeLookInLeft + s.eyeLookInRight - s.eyeLookOutRight) / 2, lookY: (s.eyeLookDownLeft + s.eyeLookDownRight - s.eyeLookUpLeft - s.eyeLookUpRight) / 2,
    jaw: s.jawOpen, smile: (s.mouthSmileLeft + s.mouthSmileRight) / 2, brow: s.browInnerUp - (s.browDownLeft + s.browDownRight) / 2
  }
}

/** Calm when the value rests, quick when it moves: the 1 euro filter of Casiez, Roussel and Vogel. */
class Smooth {
  constructor(calm, quick) { this.calm = calm; this.quick = quick }
  next(v, dt) {
    if (this.v === undefined || !(dt > 0)) { this.v ??= v; this.speed ??= 0; return this.v }
    const a = hz => 1 / (1 + 1 / (2 * Math.PI * hz * dt)); this.speed += a(1) * ((v - this.v) / dt - this.speed); return this.v += a(this.calm + this.quick * Math.abs(this.speed)) * (v - this.v)
  }
}

/**
 * The lids. People blink every two or three seconds, and a lid that copies the score of every picture flutters. So an eye is either open or shut here: it shuts
 * at one score and opens at a lower one, and what lies between changes nothing. Each change is drawn as the same clean movement, at the rate of the screen.
 */
export class Lids {
  static shut = 0.28; static open = 0.5     // an open eye shuts this far above its own score, and opens once it has lost this share of the way it went
  static settle = 1.5; static most = 0.25   // seconds in which the score of the open eye follows, as when somebody looks down or laughs, and how far at most. Also of one that is only just shut, so that looking down cannot keep it shut
  static wink = 0.1                         // seconds that one eye has to be shut alone, so that a blink that starts unevenly is no wink
  static aside = 15                         // degrees: turned further than this, the far eye is hard to see and does as the near one
  static down = 0.07; static up = 0.14      // seconds that a lid takes
  constructor() { this.now = null; this.peak = [0, 0]; this.is = [false, false]; this.at = [0, 0]; this.falling = [false, false]; this.alone = 0 }
  /** One picture of the camera. v: the scores of the person's own left and right eye, 0 to 1. rest: those of the open eyes. yaw: degrees, as in read(). */
  see(v, rest, yaw, dt) {
    const low = v.map((x, i) => { const r = Math.min(0.5, rest[i]), n = this.now?.[i] ?? r; return this.is[i] && x > r + 1.2 * Lids.shut ? n : clamp(n + (x - n) * Math.min(1, dt / Lids.settle), r, r + Lids.most) }); this.now = low
    const far = v.map((x, i) => (x - low[i]) / Lids.shut), own = far.map((x, i) => this.is[i] ? x > Lids.open * this.peak[i] : x > 1), near = yaw > Lids.aside ? 1 : yaw < -Lids.aside ? 0 : -1
    this.peak = far.map((x, i) => Math.min(1.5, this.is[i] ? Math.max(this.peak[i], x) : Math.max(1, x))) // no higher, so that a screwed up eye need not open wide again
    if (near >= 0) { this.is = [own[near], own[near]]; this.alone = 0; return }
    if (own[0] === own[1]) { this.is = own; this.alone = 0; return }
    if (far[own[0] ? 1 : 0] > Lids.open) { this.is = [true, true]; this.alone = 0; return } // the other one is on its way
    this.alone += dt; if (this.alone >= Lids.wink) this.is = own
  }
  /** Moves the lids on by dt seconds. Gives how far the person's left and right eye are shut. A lid that has begun to fall reaches the bottom, however short the blink. */
  step(dt) {
    return this.at.map((was, i) => {
      if (this.is[i] && was < 1) this.falling[i] = true
      const at = this.at[i] = clamp(was + (this.falling[i] || this.is[i] ? dt / Lids.down : -dt / Lids.up), 0, 1); if (at === 1) this.falling[i] = false
      return at * at * (3 - 2 * at)
    })
  }
}

const HEAD = ['yaw', 'pitch', 'roll', 'x', 'y'], KEYS = [...HEAD, 'lookX', 'lookY', 'jaw', 'smile', 'brow']
/** Gives the values for figure.set. Until it has seen a face for half a second, and after recenter(), it takes how the person sits as looking straight ahead. */
export class Follower {
  constructor() { this.mirror = true; this.strength = 1; this.filters = {}; for (const k of KEYS) this.filters[k] = k === 'yaw' || k === 'pitch' || k === 'roll' ? new Smooth(1.2, 0.04) : k === 'x' || k === 'y' ? new Smooth(1, 0.1) : new Smooth(k === 'jaw' ? 6 : 2, 2); this.lids = new Lids(); this.recenter() }
  recenter() { this.zero = null; this.seen = 0; this.sum = null }
  /** face: from read(). dt: seconds since the face before. */
  next(face, dt) {
    if (!this.zero) {
      this.sum ??= Object.fromEntries(KEYS.map(k => [k, 0])); this.count = (this.seen ? this.count : 0) + 1; for (const k of KEYS) this.sum[k] += face[k]; this.seen += dt || 1e-3
      this.rest = this.count === 1 ? [face.blinkL, face.blinkR] : [Math.min(this.rest[0], face.blinkL), Math.min(this.rest[1], face.blinkR)] // open, even if a blink falls into this half second
      this.now = Object.fromEntries(KEYS.map(k => [k, this.sum[k] / this.count])); if (this.seen >= 0.5) this.zero = this.now
    }
    const zero = this.zero ?? this.now, f = {}; for (const k of KEYS) f[k] = this.filters[k].next(face[k], dt)
    for (const k of [...HEAD, 'lookX', 'lookY', 'brow']) f[k] -= zero[k]
    const side = this.mirror ? -1 : 1, g = this.strength, bend = (v, full, most) => most * Math.tanh(g * v / full) // never past what is drawn, and no hard stop
    // each person's open eye has a score of its own. Not smoothed: that would come late and cut the top off a short blink
    this.lids.see([face.blinkL, face.blinkR], this.rest, f.yaw, dt)
    const smile = ramp(f.smile, zero.smile + 0.12, zero.smile + 0.65), talk = ramp(f.jaw, Math.max(0.04, zero.jaw + 0.03), 0.5)
    this.grin = smile > (this.grin ? 0.45 : 0.6); const o = {}
    o.turn = side * bend(f.yaw, 26, 14); o.nod = bend(f.pitch, 18, 10); o.tilt = side * bend(f.roll, 18, 10); o['body.rot'] = side * bend(f.roll, 40, 2.5); o['body.x'] = side * bend(f.x, 12, 60)
    o.lookX = side * bend(f.lookX, 0.45, 1); o.lookY = bend(f.lookY, 0.45, 1); o['browR.y'] = o['browL.y'] = -5 * clamp(f.brow * 1.6, -0.6, 1)
    o.happy = smile; o.smileMouth = this.grin ? 1 : 0; o.purse = this.grin ? 1 - ramp(smile, 0.5, 0.85) : 0; o.talk = talk
    return o
  }
  /** The lids for figure.set, dt seconds later. To be called for every frame that is drawn, also between two pictures of the camera. */
  blink(dt) { const [l, r] = this.lids.step(dt); return this.mirror ? { lidR: l, lidL: r } : { lidL: l, lidR: r } } // her right is on the left of the screen, where a mirror shows your left
}
