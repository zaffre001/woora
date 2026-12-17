// The vtuber part of woora in the browser: a figure follows a face and a voice, and a take of what was seen can be written down.
// Only the build with --vtuber has it. It needs no import: a figure from woora.js is all it takes, through its core and its id.

// the 52 shapes of ARKit, in the order of the core's ShapeNames, after yaw, pitch, roll, x and y
const SHAPES = ['browDownLeft', 'browDownRight', 'browInnerUp', 'browOuterUpLeft', 'browOuterUpRight', 'cheekPuff', 'cheekSquintLeft', 'cheekSquintRight', 'eyeBlinkLeft', 'eyeBlinkRight', 'eyeLookDownLeft', 'eyeLookDownRight', 'eyeLookInLeft', 'eyeLookInRight', 'eyeLookOutLeft', 'eyeLookOutRight', 'eyeLookUpLeft', 'eyeLookUpRight', 'eyeSquintLeft', 'eyeSquintRight', 'eyeWideLeft', 'eyeWideRight', 'jawForward', 'jawLeft', 'jawOpen', 'jawRight', 'mouthClose', 'mouthDimpleLeft', 'mouthDimpleRight', 'mouthFrownLeft', 'mouthFrownRight', 'mouthFunnel', 'mouthLeft', 'mouthLowerDownLeft', 'mouthLowerDownRight', 'mouthPressLeft', 'mouthPressRight', 'mouthPucker', 'mouthRight', 'mouthRollLower', 'mouthRollUpper', 'mouthShrugLower', 'mouthShrugUpper', 'mouthSmileLeft', 'mouthSmileRight', 'mouthStretchLeft', 'mouthStretchRight', 'mouthUpperUpLeft', 'mouthUpperUpRight', 'noseSneerLeft', 'noseSneerRight', 'tongueOut']
const HEAD = ['yaw', 'pitch', 'roll', 'x', 'y'], INDEX = new Map(SHAPES.map((n, i) => [n, i])), NONE = new Float64Array(0)
const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v)), DEG = 180 / Math.PI

/** What MediaPipe's FaceLandmarker found, as the numbers that Follower.see takes: yaw, pitch, roll, x, y, then the 52 shapes (a shape it does not send is 0). Null without a face. Left and right are the person's own. Degrees: yaw to the right of the picture, pitch down and roll clockwise are positive. */
export function read(result) {
  const shapes = result.faceBlendshapes?.[0]?.categories, m = result.facialTransformationMatrixes?.[0]?.data; if (!shapes || !m) return null
  const n = Math.hypot(m[8], m[9], m[10]) || 1, v = new Float64Array(HEAD.length + SHAPES.length)
  v[0] = Math.atan2(m[8], m[10]) * DEG; v[1] = -Math.asin(clamp(m[9] / n, -1, 1)) * DEG; v[2] = Math.atan2(m[4], m[5]) * DEG; v[3] = m[12]; v[4] = -m[13] // the matrix has its columns one after another, y up
  for (const c of shapes) { const i = INDEX.get(c.categoryName); if (i !== undefined) v[HEAD.length + i] = c.score }
  return v
}

/** A figure that follows a face and a voice. mapText: the follow file, such as examples/claude/follow.json. Free it before its figure. */
export class Follower {
  constructor(figure, mapText) {
    if (figure.core.ShapeNames().join() !== SHAPES.join()) throw new Error('the core and vtuber.js name the shapes differently')
    this.core = figure.core; this.id = figure.id; this.core.Follow(this.id, mapText)
  }
  /** values: from read() (or any array of its 57 numbers), or null when nobody is seen. dt: seconds since the picture before. */
  see(values, dt) { this.core.See(this.id, values ? new Float64Array(values) : NONE, dt) }
  /** Puts the follow on the figure, dt seconds later. Called every frame that is drawn, before figure.frame(dt). */
  step(dt) { this.core.StepFollower(this.id, dt) }
  /** Takes how the person sits from now on as looking straight ahead. */
  recenter() { this.core.Recenter(this.id) }
  get mirror() { return this.core.Mirror(this.id) }
  set mirror(on) { this.core.SetMirror(this.id, !!on) }
  get strength() { return this.core.Strength(this.id) }
  set strength(v) { this.core.SetStrength(this.id, v) }
  /** 0 not following, 1 finding out how the person sits, 2 following. */
  get state() { return this.core.State(this.id) }
  /** Starts to listen to the voice, at the sample rate of its audio (AudioContext.sampleRate). */
  listen(sampleRate) { this.core.Listen(this.id, sampleRate) }
  /** The next samples of the voice (Float32Array, -1..1, one channel). Gives [open, form] of the mouth, which the follower already takes into account. */
  sound(samples) { return this.core.Sound(this.id, new Float64Array(samples)) }
  /** The mouth of a voice that was heard elsewhere: open 0..1, form -1 round to 1 wide. It lasts a quarter of a second, so call it all the time. */
  hear(open, form) { this.core.Hear(this.id, open, form) }
  /** The vowels, as learn takes them: as in ah, ee, oo, eh, oh. */
  static vowels = ['a', 'i', 'u', 'e', 'o']
  /** Call after listen. What sound gets from now on is this vowel, until learned is 1. '': learn no more. */
  learn(vowel) { this.core.Learn(this.id, vowel) }
  get learned() { return this.core.Learned(this.id) }
  /** Ends the learning. Gives text: the voice, to be kept for useVoice, and told: for each vowel how well it is told from the others, 1 well to 0.5 hardly. Throws when a vowel is missing. */
  finishVoice() { const text = this.core.FinishVoice(this.id); return { text, told: [...this.core.VoiceTold(this.id)] } }
  /** Call after listen. Text of a voice that was learned before, or '' for none. Throws when it is not one. */
  useVoice(text) { this.core.SetVoice(this.id, text) }
  /** Lets the figure go, and stops listening. The follower cannot be used after this. */
  free() { if (this.id !== null) this.core.Unfollow(this.id); this.id = null }
}

/** Writes down a take in the format of unity-vtuber's Take.cs: what was seen as numbers, and no picture. Call add for every picture of the camera. */
export class Recorder {
  constructor() { this.rows = []; this.time = 0 }
  /** values: from read(), or null. dt: seconds since the picture before. voice: -1 when no voice was heard, else the open mouth 0..1, and form -1..1. */
  add(values, dt, voice = -1, form = 0) {
    if (this.rows.length) this.time += Math.max(1e-4, dt)
    const row = [F(this.time)]; if (values) { for (let i = 0; i < HEAD.length + SHAPES.length; i++) row.push(F(values[i])); row.push(F(voice), F(form)) }
    this.rows.push(`[${row.join(',')}]`)
  }
  /** The take as text, ready to be saved as a .json file. */
  text() {
    const names = [...HEAD, ...SHAPES, 'voice', 'voiceForm'].map(n => JSON.stringify(n)).join(', ')
    return `{ "wooraTake": 1,\n"names": [${names}],\n"frames": [\n${this.rows.join(',\n')}\n] }\n`
  }
}
// four decimals, as Take.Writer does, and never a NaN in the file
const F = v => { const x = Math.round((Number.isFinite(v) ? v : 0) * 1e4) / 1e4; return String(x === 0 ? 0 : x) }
