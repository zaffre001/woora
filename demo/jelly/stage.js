// Many woora figures on one canvas, in one draw call: the core poses them, and their vertices are put in place here.
// For rigs like those of autorig.js, without clipped layers, blending or colours that change.
import { start } from '../../woora.js'
import { autorig } from './autorig.js'

const PAGE = 2048
const VERT = `#version 300 es
layout(location=0) in vec2 at; layout(location=1) in vec2 uv; layout(location=2) in float alpha; uniform vec2 size; out vec2 vUv; out float vAlpha;
void main() { gl_Position = vec4(at.x / size.x * 2.0 - 1.0, 1.0 - at.y / size.y * 2.0, 0, 1); vUv = uv; vAlpha = alpha; }`
const FRAG = `#version 300 es
precision mediump float; in vec2 vUv; in float vAlpha; uniform sampler2D page; out vec4 o; void main() { o = texture(page, vUv) * vAlpha; }`

export class Stage {
  /** width and height: what the canvas shows, in the units that figures are placed in. */
  static async open(canvas, width, height) {
    const s = new Stage(), { core, heap } = await start(), gl = canvas.getContext('webgl2', { premultipliedAlpha: true, antialias: false }); if (!gl) throw new Error('this browser has no WebGL 2')
    Object.assign(s, { canvas, width, height, core, heap, gl, room: { x: 4, y: 4, row: 0 }, verts: new Float32Array(5 * 4096), tris: new Uint32Array(3 * 8192) })
    const p = gl.createProgram(); for (const [type, text] of [[gl.VERTEX_SHADER, VERT], [gl.FRAGMENT_SHADER, FRAG]]) { const x = gl.createShader(type); gl.shaderSource(x, text); gl.compileShader(x); if (!gl.getShaderParameter(x, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(x)); gl.attachShader(p, x) } gl.linkProgram(p); gl.useProgram(p); gl.uniform2f(gl.getUniformLocation(p, 'size'), width, height)
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, gl.createBuffer()); for (const [i, n, o] of [[0, 2, 0], [1, 2, 8], [2, 1, 16]]) { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, 20, o) }
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.bindTexture(gl.TEXTURE_2D, gl.createTexture()); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE)
    s.page = new OffscreenCanvas(PAGE, PAGE).getContext('2d'); return s
  }
  /** Rigs an SVG and puts its pictures on the page. The result makes any number of figures. */
  async kind(svg) {
    const t = performance.now(), k = await autorig(svg, { page: PAGE, room: this.room }), gl = this.gl; k.ms = performance.now() - t; for (const { from, box, at } of k.pictures) this.page.drawImage(from, ...box, ...at, box[2], box[3])
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, this.page.canvas); gl.generateMipmap(gl.TEXTURE_2D); k.colour = common(k.pictures); k.spare = []; for (const f of [1, 2, 3].map(() => this.figure(k, 1))) f.free(); return k
  }
  /** A figure of a kind whose circle has radius r. One that was freed is used again, as a new one takes several milliseconds. */
  figure(kind, r) { const f = kind.spare.pop() ?? new Jelly(this, kind); f.size = r; f.x = f.y = f.turn = 0; return f }

  /** Draws figures, the first one at the back. Each has x, y and turn. */
  draw(figures) {
    const { gl, canvas } = this, d = devicePixelRatio || 1, w = Math.round(canvas.clientWidth * d), h = Math.round(canvas.clientHeight * d); if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h } gl.viewport(0, 0, w, h)
    let nv = 0, nt = 0; for (const f of figures) { nv += f.at.nv; nt += f.at.nt } if (this.verts.length < nv) this.verts = new Float32Array(2 * nv); if (this.tris.length < nt) this.tris = new Uint32Array(2 * nt)
    const memory = this.heap(), { verts, tris } = this; let v = 0, t = 0
    for (const f of figures) {
      const from = new Float32Array(memory, f.at.v, f.at.nv), ix = new Uint32Array(memory, f.at.t, f.at.nt), runs = new Float32Array(memory, f.at.r, 12 * f.runs), c = Math.cos(f.turn) * f.scale, s = Math.sin(f.turn) * f.scale, [cx, cy] = f.kind.centre, first = v / 5
      for (let i = 0; i < from.length; i += 5, v += 5) { const x = from[i] - cx, y = from[i + 1] - cy; verts[v] = c * x - s * y + f.x; verts[v + 1] = s * x + c * y + f.y; verts[v + 2] = from[i + 2]; verts[v + 3] = from[i + 3]; verts[v + 4] = from[i + 4] }
      for (let i = 0; i < runs.length; i += 12) for (let k = runs[i + 1], end = k + runs[i + 2]; k < end; k++) tris[t++] = ix[k] + first
    }
    gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); if (!t) return
    gl.bufferData(gl.ARRAY_BUFFER, verts.subarray(0, v), gl.STREAM_DRAW); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, tris.subarray(0, t), gl.STREAM_DRAW); gl.drawElements(gl.TRIANGLES, t, gl.UNSIGNED_INT, 0)
  }
}

class Jelly {
  constructor(stage, kind) {
    const { core } = stage; this.core = core; this.kind = kind; this.told = 0; this.id = core.Load(kind.rig, kind.atlas); this.eyes = kind.found.eyes > 0
    const [v, t, rr, nv, nt] = core.Memory(this.id); this.at = { v, t, r: rr, nv, nt }; core.Settle(this.id, 0); this.runs = core.Frame(this.id, 0)
  }
  /** One tick: it has moved by (dx, dy) and turned by `by`, and these push on it: [direction x, y, depth]. (vx, vy): its speed in radii a second. shut: it keeps its eyes shut. Nothing else goes in, so the wobble repeats too. */
  tick(dx, dy, by, turn, touch, vx, vy, blink, seconds, shut = false) {
    const { core, id } = this, c = Math.cos(turn), s = Math.sin(turn), own = (x, y) => [c * x + s * y, c * y - s * x]; let px = 0, py = 0, wide = 0, slant = 0, sum = 0
    for (const [nx, ny, deep] of touch) { const [x, y] = own(nx, ny), [a, b] = this.kind.reach, f = Math.max(0, Math.min(deep + Math.sqrt(a * a * x * x + b * b * y * y) - 1, 0.6)); // the picture is no circle: what is longer is pressed in more, so that it ends where the other one begins
      px += 2.3 * f * x; py += 2.3 * f * y; wide -= 0.6 * f * (x * x - y * y); slant -= 1.2 * f * x * y; sum += deep }
    const [ux, uy] = own(vx, vy), fast = Math.sqrt(ux * ux + uy * uy); if (fast > 4 && !touch.length) { const g = Math.min(0.34, 0.016 * (fast - 4)) / (fast * fast); wide += g * (ux * ux - uy * uy); slant += 2 * g * ux * uy } // stretched along the way it flies
    core.Set(id, 'pressX', clamp(px)); core.Set(id, 'pressY', clamp(py)); core.Set(id, 'wide', clamp(wide)); core.Set(id, 'slant', clamp(slant))
    if (this.eyes) { this.hurt = Math.max(sum > 0.3 ? 1 : 0, (this.hurt ?? 0) - 4 * seconds); const on = shut || this.hurt > 0.3 ? 1 : 0; core.Set(id, 'squint', on); core.Set(id, 'blink', on ? 0 : blink) }
    const [mx, my] = own(dx, dy); const degrees = by * 180 / Math.PI; this.told += degrees; core.Turned(id, degrees, ...this.kind.centre); core.Moved(id, mx / this.scale, my / this.scale); this.runs = core.Frame(id, seconds)
  }
  get size() { return this.scale * this.kind.radius } set size(r) { this.scale = r / this.kind.radius }
  /** Puts it away, at rest and upright. */
  free() {
    const { core, id } = this; for (const c of ['pressX', 'pressY', 'wide', 'slant', ...(this.eyes ? ['blink', 'squint'] : [])]) core.Set(id, c, 0)
    core.Turned(id, -this.told, ...this.kind.centre); this.told = 0; this.hurt = 0; core.Settle(id, 0); this.runs = core.Frame(id, 0); this.kind.spare.push(this)
  }
}
const clamp = v => Math.max(-1, Math.min(1, v))
/** The colour that most of the largest picture has. */
function common(pictures) {
  const { from, box } = pictures.reduce((a, b) => b.box[2] * b.box[3] > a.box[2] * a.box[3] ? b : a), px = from.getContext('2d').getImageData(...box).data, n = new Map(); for (let i = 0; i < px.length; i += 64) if (px[i + 3] > 250) { const c = `rgb(${px[i]} ${px[i + 1]} ${px[i + 2]})`; n.set(c, (n.get(c) ?? 0) + 1) }
  return [...n].reduce((a, b) => b[1] > a[1] ? b : a, ['#fff', 0])[0]
}
