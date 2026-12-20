// woora in the browser: the C# core as WebAssembly, drawn with WebGL 2.
//   import { load } from './woora.js'
//   const figure = await load(canvas, { rig: 'hero/rig.json', atlas: 'hero/atlas.json' })
//   figure.play('idle'); figure.set('blink', 1); figure.wear('outfit', 'navy')
import { dotnet } from './_framework/dotnet.js'

let started
/** Starts the runtime once, however many figures there are. */
export function start() {
  return started ??= (async () => {
    const { getAssemblyExports, getConfig, localHeapViewU8 } = await dotnet.create()
    return { core: (await getAssemblyExports(getConfig().mainAssemblyName)).Woora.Web.Bridge, heap: () => localHeapViewU8().buffer }
  })()
}

const VERT = `#version 300 es
layout(location=0) in vec2 at; layout(location=1) in vec2 uv; layout(location=2) in float alpha;
uniform vec4 view; out vec2 vUv; out float vAlpha;
void main() { gl_Position = vec4(at * view.xy + view.zw, 0, 1); vUv = uv; vAlpha = alpha; }`
// pictures have their colours multiplied by alpha already. way 1: a clipped layer also takes the alpha of the mask, at the same place of the screen. 2: the rest of it, for a layer seen outside.
// 3: the mask itself, whose shape counts however transparent the layer is
const FRAG = `#version 300 es
precision mediump float; in vec2 vUv; in float vAlpha; uniform sampler2D page, mask; uniform int way; uniform vec3 times, plus; out vec4 o;
void main() { o = texture(page, vUv); o.rgb = min(o.rgb * times + plus * o.a, o.a); if (way != 3) o *= vAlpha; if (way == 1) o *= texelFetch(mask, ivec2(gl_FragCoord.xy), 0).a; if (way == 2) o *= 1.0 - texelFetch(mask, ivec2(gl_FragCoord.xy), 0).a; }`

// the numbers of a run: layer, first index, index count, page, mask, blend, then two colours. From the page on they must agree to share a call
const RUN = 12, same = (runs, a, b) => { for (let i = 3; i < RUN; i++) if (runs[a + i] !== runs[b + i]) return false; return true }

function program(gl) {
  const p = gl.createProgram()
  for (const [type, text] of [[gl.VERTEX_SHADER, VERT], [gl.FRAGMENT_SHADER, FRAG]]) {
    const s = gl.createShader(type); gl.shaderSource(s, text); gl.compileShader(s)
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s)); gl.attachShader(p, s)
  }
  gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p)); return p
}
async function text(url) { const r = await fetch(url); if (!r.ok) throw new Error(`${url}: ${r.status}`); return r.text() }

/** options: rig and atlas (urls of the files `woora atlas` goes with), or model (what JSON.parse makes of a file of `woora pack`), crop [x, y, w, h] in picture pixels, auto: false to call frame(seconds) yourself. */
export async function load(canvas, { rig, atlas, model, crop, auto = true }) {
  const [{ core, heap }, rigText, atlasText] = await Promise.all([start(), model ? model.rig : text(rig), model ? model.atlas : text(atlas)]), id = core.Load(rigText, atlasText)
  try { return await new Figure(canvas, core, heap, id, new URL(atlas ?? '', document.baseURI), crop, auto).ready(model?.pages) } catch (e) { core.Free(id); throw e }
}

export class Figure {
  constructor(canvas, core, heap, id, base, crop, auto) {
    Object.assign(this, { canvas, core, heap, id, base, auto, onevent: null, ms: 0, draws: 0 })
    const gl = this.gl = canvas.getContext('webgl2', { premultipliedAlpha: true, antialias: false }); if (!gl) throw new Error('this browser has no WebGL 2')
    this.program = program(gl); gl.useProgram(this.program); this.u = n => gl.getUniformLocation(this.program, n); this.uView = this.u('view'); this.uWay = this.u('way'); this.uTimes = this.u('times'); this.uPlus = this.u('plus'); gl.uniform1i(this.u('mask'), 1)
    gl.bindVertexArray(gl.createVertexArray()); this.buffer = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, this.buffer)
    for (const [i, n, o] of [[0, 2, 0], [1, 2, 8], [2, 1, 16]]) { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, 20, o) }
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, gl.createBuffer()); this.lay(); this.crop = crop ?? [0, 0, this.width, this.height]
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true); gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL, gl.NONE)
    this.mask = gl.createTexture(); this.target = gl.createFramebuffer()
  }
  /** Asks the core what the figure has, and makes room for it. Again after an outfit has come or gone. */
  lay() {
    const { core, id, gl } = this
    const s = core.Sizes(id); this.width = s[0]; this.height = s[1]; this.layers = []; for (let i = 2; i < s.length; i += 3) this.layers.push({ first: s[i], count: s[i + 1], page: s[i + 2] })
    this.clips = core.Clips(id); this.outfits = core.Outfits(id); const c = core.Controls(id); this.controls = []; for (let i = 0; i < c.length; i += 3) this.controls.push({ name: c[i], min: +c[i + 1], max: +c[i + 2] })
    const [v, t, r, nv, nt] = core.Memory(id); this.at = { v, r, nv }
    gl.bufferData(gl.ARRAY_BUFFER, nv * 4, gl.DYNAMIC_DRAW); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint32Array(this.heap(), t, nt), gl.STATIC_DRAW)
  }
  /** Textures of page pictures, by their names and the place of their atlas.json, or from a model, which holds them as base64. */
  textures(names, base, held) {
    const gl = this.gl
    return Promise.all(names.map(async name => {
      const image = new Image(); if (held && typeof held[name] !== 'string') throw new Error(`the model lacks its page ${name}`); image.src = held ? 'data:image/png;base64,' + held[name] : new URL(name, base); await image.decode(); const t = gl.createTexture(); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, t)
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, image); gl.generateMipmap(gl.TEXTURE_2D)
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE); return t
    }))
  }
  async ready(held) {
    this.pages = this.ownPages = await this.textures(this.core.Pages(this.id), this.base, held); this.added = []
    if (this.auto) { let last; const tick = now => { if (this.id === null) return; this.frame(last === undefined ? 0 : (now - last) / 1000); last = now; this.next = requestAnimationFrame(tick) }; this.next = requestAnimationFrame(tick) }
    return this
  }

  /** Moves time on and draws. Called by itself unless auto is false. */
  frame(seconds) {
    const start = performance.now(), n = this.core.Frame(this.id, seconds), gl = this.gl, memory = this.heap(), runs = new Float32Array(memory, this.at.r, RUN * n)
    this.resize(); gl.bufferSubData(gl.ARRAY_BUFFER, 0, new Float32Array(memory, this.at.v, this.at.nv)); this.ms = performance.now() - start; this.draws = 0
    gl.viewport(0, 0, this.canvas.width, this.canvas.height); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); let clip = -1
    for (let i = 0; i < n;) {
      const k = RUN * i, page = runs[k + 3], outside = runs[k + 4] < -1, mask = outside ? -2 - runs[k + 4] : runs[k + 4], blend = runs[k + 5]; let first = runs[k + 1], count = runs[k + 2]
      for (i++; i < n && runs[RUN * i + 1] === first + count && same(runs, k, RUN * i); i++) count += runs[RUN * i + 2] // neighbours in one call
      if (mask !== clip && mask >= 0) {
        const m = this.layers[mask]; gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, null); gl.bindFramebuffer(gl.FRAMEBUFFER, this.target); gl.clear(gl.COLOR_BUFFER_BIT); this.mix(0); gl.uniform1i(this.uWay, 3); this.draw(m.first, m.count, m.page); gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, this.mask)
      }
      clip = mask; this.mix(blend); gl.uniform3fv(this.uTimes, runs.subarray(k + 6, k + 9)); gl.uniform3fv(this.uPlus, runs.subarray(k + 9, k + 12)); gl.uniform1i(this.uWay, outside ? 2 : mask >= 0 ? 1 : 0); this.draw(first, count, page)
    }
    if (this.onevent) for (const e of this.core.Told(this.id).split('\n')) if (e) this.onevent(e)
  }
  /** 0 normal, 1 multiply, 2 add, 3 screen: as in Unity. Multiply and add leave the alpha alone, so over an empty canvas they show nothing. */
  mix(how) {
    if (how === this.how) return; this.how = how; const gl = this.gl
    if (how === 1) gl.blendFuncSeparate(gl.DST_COLOR, gl.ONE_MINUS_SRC_ALPHA, gl.ZERO, gl.ONE)
    else if (how === 2) gl.blendFuncSeparate(gl.ONE, gl.ONE, gl.ZERO, gl.ONE)
    else if (how === 3) gl.blendFuncSeparate(gl.ONE, gl.ONE_MINUS_SRC_COLOR, gl.ONE, gl.ONE_MINUS_SRC_ALPHA)
    else gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA)
  }
  draw(first, count, page) { const gl = this.gl; gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, this.pages[page]); gl.drawElements(gl.TRIANGLES, count, gl.UNSIGNED_INT, 4 * first); this.draws++ }
  resize() {
    const c = this.canvas, gl = this.gl, d = devicePixelRatio || 1, w = Math.max(1, Math.round(c.clientWidth * d)), h = Math.max(1, Math.round(c.clientHeight * d)), size = `${w} ${h} ${this.crop}`; if (size === this.size) return; this.size = size; c.width = w; c.height = h
    const [x, y, cw, ch] = this.crop, s = this.scale = Math.min(w / cw, h / ch); this.left = x - (w / s - cw) / 2; this.top = y - (h / s - ch) / 2
    gl.uniform4f(this.uView, 2 * s / w, -2 * s / h, -1 - 2 * s * this.left / w, 1 + 2 * s * this.top / h)
    gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, this.mask); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, null); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST)
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.target); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, this.mask, 0); gl.bindFramebuffer(gl.FRAMEBUFFER, null)
  }

  play(clip, { fade = 0.2, lane = 0, add = false } = {}) { this.core.Play(this.id, clip, fade, lane, add) }
  stop(lane = 0, fade = 0.2) { this.core.Stop(this.id, lane, fade) }
  /** A control or channel with a number, or a colour: set('cheeks.color', '#ff9090'), set('body.glow', null) */
  set(name, value) { if (typeof value === 'number') this.core.Set(this.id, name, value); else this.core.SetColor(this.id, name, value) }
  /** An expression, as listed under "faces": face('smile'), face('wink', { group: 'eyes' }). face(null) leaves it to the clips again. */
  face(name, { group = null, fade = -1 } = {}) { this.core.ShowFace(this.id, name, group, fade) }
  wear(group, option) { this.core.Wear(this.id, group, option) }
  /** Puts the top of a group into what is worn at the waist (true) or over it (false). null: what was put on later goes over. */
  tuck(group, into = true) { this.core.Tuck(this.id, group, into === null ? -1 : into ? 1 : 0) }
  /** Takes hold of a layer, of several, or with null of whatever is in front, at a place of the page. Gives a number for drag and drop, or 0 when nothing is there. radius is in canvas pixels. */
  grab(layers, clientX, clientY, radius = 0) { return this.core.Grab(this.id, layers == null ? null : [layers].flat(), ...this.place(clientX, clientY), radius) }
  /** Moves a hand to a place of the page. False when it holds nothing any more. */
  drag(hand, clientX, clientY) { return this.core.Drag(this.id, hand, ...this.place(clientX, clientY)) }
  /** Lets go. What was held swings back, or with { keep: true } stays bent as it is. */
  drop(hand, { keep = false } = {}) { return this.core.Drop(this.id, hand, keep) }
  /** Takes back the last bend that was kept, or with { all: true } all of them. False when there is none. */
  unbend({ all = false } = {}) { return this.core.Unbend(this.id, all) }
  get bends() { return this.core.Bends(this.id) }
  /** Picks up a piece that has come off, at a place of the page. Gives a number for drag, turn, drop and weldPiece, or 0 when no piece is there. */
  pick(clientX, clientY) { return this.core.Pick(this.id, ...this.place(clientX, clientY)) }
  /** Turns a piece in the hand to so many degrees clockwise from how it was when it was cut. */
  turn(hand, degrees) { return this.core.Turn(this.id, hand, degrees) }
  /** Welds a layer onto another where they lie on one another now, or along a seam [[clientX, clientY], ...]. With fade, only what is that near to the weld follows, in canvas pixels. False when they do not meet. */
  weld(layer, onto, { fade = 0, seam = null } = {}) { return this.core.Weld(this.id, layer, onto, fade, seam && seam.flatMap(p => this.place(...p))) }
  /** Welds the piece that a hand holds onto whichever of these layers it covers most of, or without names onto the one it was cut from. */
  weldPiece(hand, onto = []) { return this.core.WeldPiece(this.id, hand, [onto].flat()) }
  /** Undoes the last weld, those of one layer, or with { all: true } all of them. False when there is none. */
  unweld(layer = null, { all = false } = {}) { return this.core.Unweld(this.id, layer, all) }
  get welds() { return this.core.Welds(this.id) }
  /** Cuts a layer, or several, along places of the page [[clientX, clientY], ...], and gives the number of pieces that come off. They fall to the lower edge of the canvas. */
  cut(layers, places) { const n = this.core.Cut(this.id, [layers].flat(), places.flatMap(p => this.place(...p))); this.lay(); return n }
  /** Takes back the last cut. False when there is none. */
  uncut() { const any = this.core.Uncut(this.id); this.lay(); return any }
  /** Makes a layer whole again, or every layer. */
  mend(layer = null) { this.core.Mend(this.id, layer); this.lay() }
  /** Takes away the pieces that have come off. */
  sweep() { this.core.Sweep(this.id); this.lay() }
  /** How many cuts uncut() can take back, and how many pieces lie about. */
  get cuts() { return this.core.Cuts(this.id) }
  get pieces() { return this.core.Pieces(this.id) }
  /** Where pieces that come off land: a height in picture pixels. The lower edge of the canvas unless it is set. */
  floor(y) { this.core.SetFloor(this.id, y) }
  /** Whether a layer is seen at a place of the picture now, whatever lies in front of it. */
  covers(layer, x, y) { return this.core.Covers(this.id, layer, x, y) }
  /** How far down layers reach now at each x of the picture, in picture pixels, without pieces that have come off, unless they are welded on again. NaN where there is nothing. */
  reach(layers, xs) { return this.core.Reach(this.id, [layers].flat(), xs) }
  tucked(group) { return this.core.Tucked(this.id, group) }
  /** Loads clothes from an outfit file and its atlas.json (urls) while everything plays on, and gives the name of the outfit. wear() then puts on its options. If the file does not fit, this throws and the figure stays as it is. */
  async addOutfit({ outfit, atlas }) {
    const [outfitText, atlasText] = await Promise.all([text(outfit), atlas ? text(atlas) : null]), pages = atlas ? await this.textures(this.core.PagesOf(atlasText), new URL(atlas, document.baseURI)) : []
    let name; try { if (this.id === null) throw new Error('the figure was freed'); name = this.core.AddOutfit(this.id, outfitText, atlasText) } catch (e) { for (const t of pages) this.gl.deleteTexture(t); throw e }
    this.added.push({ name, pages }); this.pages = [...this.ownPages, ...this.added.flatMap(a => a.pages)]; this.lay(); return name
  }
  /** Takes an outfit away again, by its name, and its pages with it. */
  removeOutfit(name) {
    this.core.RemoveOutfit(this.id, name); for (const a of this.added) if (a.name === name) for (const t of a.pages) this.gl.deleteTexture(t)
    this.added = this.added.filter(a => a.name !== name); this.pages = [...this.ownPages, ...this.added.flatMap(a => a.pages)]; this.lay()
  }
  moved(dx, dy) { this.core.Moved(this.id, dx, dy) }
  /** The figure was turned clockwise by so many degrees about a place of the picture. Like moved(), it only tells the springs. */
  turned(degrees, x, y) { this.core.Turned(this.id, degrees, x, y) }
  settle(at = 0) { this.core.Settle(this.id, at) }
  /** A place of the page (clientX, clientY) in picture pixels. */
  place(x, y) { const r = this.canvas.getBoundingClientRect(), d = this.canvas.width / r.width / this.scale; return [(x - r.left) * d + this.left, (y - r.top) * d + this.top] }
  /** The name of the area at a place of the page, or null. */
  hit(x, y) { return this.core.Hit(this.id, ...this.place(x, y)) }
  free() { cancelAnimationFrame(this.next); this.core.Free(this.id); this.id = null }
}
