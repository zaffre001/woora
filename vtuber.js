// The vtuber part of woora in the browser: a figure follows a face and a voice, and a take of what was seen can be written down.
// Only the build with --vtuber has it. It needs no import: a figure from woora.js is all it takes, through its core and its id.

// the 52 shapes of ARKit, in the order of the core's ShapeNames, after yaw, pitch, roll, x and y
const SHAPES = ['browDownLeft', 'browDownRight', 'browInnerUp', 'browOuterUpLeft', 'browOuterUpRight', 'cheekPuff', 'cheekSquintLeft', 'cheekSquintRight', 'eyeBlinkLeft', 'eyeBlinkRight', 'eyeLookDownLeft', 'eyeLookDownRight', 'eyeLookInLeft', 'eyeLookInRight', 'eyeLookOutLeft', 'eyeLookOutRight', 'eyeLookUpLeft', 'eyeLookUpRight', 'eyeSquintLeft', 'eyeSquintRight', 'eyeWideLeft', 'eyeWideRight', 'jawForward', 'jawLeft', 'jawOpen', 'jawRight', 'mouthClose', 'mouthDimpleLeft', 'mouthDimpleRight', 'mouthFrownLeft', 'mouthFrownRight', 'mouthFunnel', 'mouthLeft', 'mouthLowerDownLeft', 'mouthLowerDownRight', 'mouthPressLeft', 'mouthPressRight', 'mouthPucker', 'mouthRight', 'mouthRollLower', 'mouthRollUpper', 'mouthShrugLower', 'mouthShrugUpper', 'mouthSmileLeft', 'mouthSmileRight', 'mouthStretchLeft', 'mouthStretchRight', 'mouthUpperUpLeft', 'mouthUpperUpRight', 'noseSneerLeft', 'noseSneerRight', 'tongueOut']
const HEAD = ['yaw', 'pitch', 'roll', 'x', 'y'], INDEX = new Map(SHAPES.map((n, i) => [n, i])), NONE = new Float64Array(0)
const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v)), DEG = 180 / Math.PI
// the numbers of a body, in the order of the core's Body.Names
const SPOTS = ['shoulderL', 'shoulderR', 'elbowL', 'elbowR', 'wristL', 'wristR'], FINGERS = ['thumb', 'index', 'middle', 'ring', 'pinky']
const LIMBS = [...SPOTS.flatMap(s => [s + 'X', s + 'Y', s + 'Z']), 'wristLRot', 'wristRRot', 'gripL', 'gripR', 'handLSeen', 'handRSeen', ...FINGERS.map(f => f + 'L'), ...FINGERS.map(f => f + 'R')]
// MediaPipe's pose landmarks, by its own numbering. Its left and right are the person's own, as woora's are.
const POSE = { shoulderL: 11, shoulderR: 12, elbowL: 13, elbowR: 14, wristL: 15, wristR: 16 }
// its hand landmarks: the wrist, then the knuckle and the tip of each finger that curls. And each finger as a chain of joints, thumb first, from where it starts to its tip
const WRIST = 0, PALM = 9, CURL = [[5, 8], [9, 12], [13, 16], [17, 20]], CHAINS = [[1, 2, 3, 4], [0, 5, 6, 7, 8], [0, 9, 10, 11, 12], [0, 13, 14, 15, 16], [0, 17, 18, 19, 20]]
const BENT = [120, 240, 240, 240, 240] // degrees of all its joints together at which a finger is curled into the palm: three joints of a finger, the two outer ones of a thumb

/** How many numbers a face and a body are, for anything that hands them on and has to know a whole one from a piece. */
export const COUNT = { face: HEAD.length + SHAPES.length, body: LIMBS.length }

/** What MediaPipe's FaceLandmarker found, as the numbers that Follower.see takes: yaw, pitch, roll, x, y, then the 52 shapes (a shape it does not send is 0). Null without a face. Left and right are the person's own. Degrees: yaw to the right of the picture, pitch down and roll clockwise are positive. */
export function read(result) {
  const shapes = result.faceBlendshapes?.[0]?.categories, m = result.facialTransformationMatrixes?.[0]?.data; if (!shapes || !m) return null
  const n = Math.hypot(m[8], m[9], m[10]) || 1, v = new Float64Array(HEAD.length + SHAPES.length)
  v[0] = Math.atan2(m[8], m[10]) * DEG; v[1] = -Math.asin(clamp(m[9] / n, -1, 1)) * DEG; v[2] = Math.atan2(m[4], m[5]) * DEG; v[3] = m[12]; v[4] = -m[13] // the matrix has its columns one after another, y up
  for (const c of shapes) { const i = INDEX.get(c.categoryName); if (i !== undefined) v[HEAD.length + i] = c.score }
  return v
}

/**
 * What MediaPipe's PoseLandmarker and HandLandmarker found, as the numbers that Follower.see takes as its body. Null without a pose: the hands alone are no body, since an arm is read from its shoulder.
 * pose: a PoseLandmarkerResult. hands: a HandLandmarkerResult, or null when hands are not tracked; then the fingers stay open and each hand points the way the arm does.
 * aspect: the height of the picture over its width, so that a body is measured in widths both ways and an angle comes out square. Left and right are the person's own.
 */
export function readBody(pose, hands, aspect = 1) {
  const p = pose?.landmarks?.[0]; if (!p || p.length <= POSE.wristR) return null
  const v = new Float64Array(LIMBS.length)
  for (let i = 0; i < SPOTS.length; i++) {
    const m = p[POSE[SPOTS[i]]]
    v[3 * i] = m.x; v[3 * i + 1] = m.y * aspect; v[3 * i + 2] = -m.z   // MediaPipe counts depth away from the camera, woora toward it
  }
  // a hand of its own says more about the fingers than the arm does; without one the hand follows the forearm and stays open
  const at = LIMBS.indexOf('wristLRot'), tips = LIMBS.indexOf('thumbL')
  for (const left of [true, false]) {
    const i = hand(hands, p, left, aspect), h = i < 0 ? null : hands.landmarks[i], k = left ? 0 : 1
    const elbow = p[POSE[left ? 'elbowL' : 'elbowR']], wrist = p[POSE[left ? 'wristL' : 'wristR']]
    const to = h ? { x: h[PALM].x - h[WRIST].x, y: (h[PALM].y - h[WRIST].y) * aspect } : { x: wrist.x - elbow.x, y: (wrist.y - elbow.y) * aspect }
    v[at + k] = Math.atan2(to.x, -to.y) * DEG                          // 0 with the fingers up, clockwise positive, as the core reads it
    v[at + 2 + k] = h ? grip(h, aspect) : 0
    v[at + 4 + k] = h || (wrist.visibility === undefined || wrist.visibility > 0.5) ? 1 : 0
    const world = hands?.worldLandmarks?.[i], f = !h ? null : world?.length === h.length ? fingers(world, 1) : fingers(h, aspect)
    for (let j = 0; j < FINGERS.length; j++) v[tips + FINGERS.length * k + j] = f ? f[j] : 0
  }
  return v
}
// Which hand of a HandLandmarkerResult is of one side, by its place in the result, or -1: of the hands whose wrist lies nearer this side's wrist of the pose than the
// other one, the nearest. MediaPipe's own Left and Right are not used. Its documents disagree on whether they hold for a mirrored picture or for one that is not, and
// it can call both hands the same; the pose knows the person's sides, and a hand's wrist is where the pose's is.
function hand(hands, pose, left, aspect) {
  const all = hands?.landmarks; if (!all?.length) return -1
  const mine = pose[POSE[left ? 'wristL' : 'wristR']], other = pose[POSE[left ? 'wristR' : 'wristL']]
  const far = (h, w) => Math.hypot(h[WRIST].x - w.x, (h[WRIST].y - w.y) * aspect)
  let best = -1, near = Infinity
  all.forEach((h, i) => { const d = far(h, mine); if (d < far(h, other) && d < near) { best = i; near = d } })
  return best
}
// How far the fingers are curled, 0 an open hand to 1 a fist: how far each tip sits from its knuckle, against the palm, which makes it the same at any distance from the camera.
// Measured in widths both ways, as the rest of a body is: MediaPipe gives a share of the width across and of the height down, and in a picture wider than it is
// high the same finger would otherwise read shorter lying across than standing up, so that a hand on its side would seem to open.
function grip(h, aspect = 1) {
  const far = (a, b) => Math.hypot(h[a].x - h[b].x, (h[a].y - h[b].y) * aspect)
  const palm = far(PALM, WRIST) || 1e-4
  let sum = 0
  for (const [mcp, tip] of CURL) sum += clamp((1.1 - far(tip, mcp) / palm) / 0.7, 0, 1)
  return sum / CURL.length
}
// How far each finger is curled, thumb first, 0 straight to 1 curled into the palm: how far it bends at its joints, all together. An angle needs no length, so a short
// finger reads as a long one does, and it is taken in depth, so a finger that curls toward the camera reads as one that curls across it. In MediaPipe's world landmarks,
// which are in metres, or else in the picture's, with the height and the depth on the scale of the width, as MediaPipe gives the depth of a hand.
function fingers(h, aspect) {
  const at = i => [h[i].x, h[i].y * aspect, h[i].z ?? 0], along = (a, b) => { const p = at(a), q = at(b); return [q[0] - p[0], q[1] - p[1], q[2] - p[2]] }
  const turn = (u, v) => { const n = Math.hypot(...u) * Math.hypot(...v); return n > 0 ? Math.acos(clamp((u[0] * v[0] + u[1] * v[1] + u[2] * v[2]) / n, -1, 1)) * DEG : 0 }
  return CHAINS.map((c, f) => { let sum = 0; for (let j = 2; j < c.length; j++) sum += turn(along(c[j - 2], c[j - 1]), along(c[j - 1], c[j])); return clamp(sum / BENT[f], 0, 1) })
}

/** A figure that follows a face and a voice. mapText: the follow file, such as examples/claude/follow.json. Free it before its figure. */
export class Follower {
  constructor(figure, mapText) {
    if (figure.core.ShapeNames().join() !== SHAPES.join()) throw new Error('the core and vtuber.js name the shapes differently')
    if (figure.core.BodyNames().join() !== LIMBS.join()) throw new Error('the core and vtuber.js name a body differently')
    this.core = figure.core; this.id = figure.id; this.core.Follow(this.id, mapText)
  }
  /** values: from read() (or any array of its 57 numbers), or null when no face is seen. dt: seconds since the picture before. body: from readBody(), or null when no body is tracked; a face and a body come and go on their own. */
  see(values, dt, body = null) { this.core.See(this.id, values ? new Float64Array(values) : NONE, body ? new Float64Array(body) : NONE, dt) }
  /** Puts the follow on the figure, dt seconds later. Called every frame that is drawn, before figure.frame(dt). Then calls onpick for each link that picks and landed on another value. */
  step(dt) {
    const p = this.core.StepFollower(this.id, dt)
    for (let i = 0; i + 1 < p.length; i += 2) this.onpick?.(p[i], Number(p[i + 1]))
  }
  /** Set it to a function(name, value): a switch of the follow file went on (1) or off (0), a toggle changed over, steps went to another band. To act on a gesture, as with a sound or another scene in OBS. */
  onpick = null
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
  /** values: from read(), or null. dt: seconds since the picture before. voice: -1 when no voice was heard, else the open mouth 0..1, and form -1..1. body: from readBody(), or null. */
  add(values, dt, voice = -1, form = 0, body = null) {
    if (this.rows.length) this.time += Math.max(1e-4, dt)
    const row = [F(this.time)]
    if (values || body) {                                               // a time on its own is a picture with nobody in it
      for (let i = 0; i < HEAD.length + SHAPES.length; i++) row.push(F(values ? values[i] : 0))
      row.push(F(voice), F(form), values ? 1 : 0, body ? 1 : 0)
      for (let i = 0; i < LIMBS.length; i++) row.push(F(body ? body[i] : 0))
    }
    this.rows.push(`[${row.join(',')}]`)
  }
  /** The take as text, ready to be saved as a .json file. */
  text() {
    const names = [...HEAD, ...SHAPES, 'voice', 'voiceForm', 'faceSeen', 'bodySeen', ...LIMBS].map(n => JSON.stringify(n)).join(', ')
    return `{ "wooraTake": 1,\n"names": [${names}],\n"frames": [\n${this.rows.join(',\n')}\n] }\n`
  }
}
// four decimals, as Take.Writer does, and never a NaN in the file
const F = v => { const x = Math.round((Number.isFinite(v) ? v : 0) * 1e4) / 1e4; return String(x === 0 ? 0 : x) }
