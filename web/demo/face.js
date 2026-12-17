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

const HEAD = ['yaw', 'pitch', 'roll', 'x', 'y'], KEYS = [...HEAD, 'blinkL', 'blinkR', 'lookX', 'lookY', 'jaw', 'smile', 'brow']
/** Gives the values for figure.set. Until it has seen a face for half a second, and after recenter(), it takes how the person sits as looking straight ahead. */
export class Follower {
  constructor() { this.mirror = true; this.strength = 1; this.filters = {}; for (const k of KEYS) this.filters[k] = k === 'yaw' || k === 'pitch' || k === 'roll' ? new Smooth(1.2, 0.04) : k === 'x' || k === 'y' ? new Smooth(1, 0.1) : new Smooth(k.startsWith('blink') || k === 'jaw' ? 6 : 2, 2); this.recenter() }
  recenter() { this.zero = null; this.seen = 0; this.sum = null }
  /** face: from read(). dt: seconds since the face before. */
  next(face, dt) {
    if (!this.zero) {
      this.sum ??= Object.fromEntries(KEYS.map(k => [k, 0])); this.count = (this.seen ? this.count : 0) + 1; for (const k of KEYS) this.sum[k] += face[k]; this.seen += dt || 1e-3
      this.now = Object.fromEntries(KEYS.map(k => [k, this.sum[k] / this.count])); if (this.seen >= 0.5) this.zero = this.now
    }
    const zero = this.zero ?? this.now, f = {}; for (const k of KEYS) f[k] = this.filters[k].next(face[k], dt)
    for (const k of [...HEAD, 'lookX', 'lookY', 'brow']) f[k] -= zero[k]
    const side = this.mirror ? -1 : 1, g = this.strength, bend = (v, full, most) => most * Math.tanh(g * v / full) // never past what is drawn, and no hard stop
    // each person's open eye has a score of its own, and looking down lowers the lids a little
    const lid = (v, rest) => ramp(v, Math.min(0.45, rest + 0.12), Math.min(0.75, rest + 0.42)); let l = lid(f.blinkL, zero.blinkL), r = lid(f.blinkR, zero.blinkR); if (Math.abs(l - r) < 0.45) l = r = Math.max(l, r) // a wink has to be meant
    const smile = ramp(f.smile, zero.smile + 0.12, zero.smile + 0.65), talk = ramp(f.jaw, Math.max(0.04, zero.jaw + 0.03), 0.5)
    this.grin = smile > (this.grin ? 0.45 : 0.6); const near = this.mirror ? ['R', 'L'] : ['L', 'R'], o = {} // her right is on the left of the screen, where a mirror shows your left
    o.turn = side * bend(f.yaw, 26, 14); o.nod = bend(f.pitch, 18, 10); o.tilt = side * bend(f.roll, 18, 10); o['body.rot'] = side * bend(f.roll, 40, 2.5); o['body.x'] = side * bend(f.x, 12, 60)
    o.lookX = side * bend(f.lookX, 0.45, 1); o.lookY = bend(f.lookY, 0.45, 1); o['lid' + near[0]] = l; o['lid' + near[1]] = r; o['browR.y'] = o['browL.y'] = -5 * clamp(f.brow * 1.6, -0.6, 1)
    o.happy = smile; o.smileMouth = this.grin ? 1 : 0; o.purse = this.grin ? 1 - ramp(smile, 0.5, 0.85) : 0; o.talk = talk
    return o
  }
}
