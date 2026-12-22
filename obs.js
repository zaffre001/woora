// A figure in OBS that follows a face seen by another page, with no server between the two: what is seen goes through OBS itself, on the same computer.
// The page with the camera connects to the WebSocket server that OBS has had since version 28, and OBS hands each message on to its browser sources.
// Of a person only numbers go this way, never a picture or a sound. All browser sources of that OBS get every message, so a model, which belongs to somebody, goes encrypted: its key is in the address of the figure's own source.
import { COUNT } from './vtuber.js'   // how long a face and a body are, counted where they are made, so that adding a number there never silently drops one here
const EVENT = 'woora', AGAIN = 500 // milliseconds after which the state is told again, for a source that was opened in between
const PIECE = 48 * 1024 // bytes of a model in one message, a multiple of 3. Small enough that a face between two of them is not held up
const CELLS = 25, CELL = 4 // the sign: see receive
const bytes = text => new TextEncoder().encode(text), wait = ms => new Promise(r => setTimeout(r, ms))
const to64 = b => { let s = ''; for (let i = 0; i < b.length; i += 8190) s += btoa(String.fromCharCode(...b.subarray(i, i + 8190))); return s }, from64 = s => Uint8Array.from(atob(s), c => c.charCodeAt(0))
const hash = async text => to64(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes(text))))
const short = v => Math.round((Number.isFinite(v) ? v : 0) * 1e4) / 1e4
const keyOf = async (address, use) => { const k = new URLSearchParams(new URL(address).hash.slice(1)).get('key'); return k ? crypto.subtle.importKey('raw', from64(k), 'AES-GCM', false, [use]) : null }

/** The connection to OBS on this computer. The password opens all of OBS, not only this, so do not send it anywhere or keep it without asking. */
export class Obs {
  /** password, port: from Tools > WebSocket Server Settings in OBS. onclose: called when a connection that stood has ended, but not after close(). Throws an Error whose `why` is 'password', 'blocked' (the browser may not reach this computer) or 'absent' (OBS or its server is not running). */
  static async connect({ password = '', port = 4455, onclose } = {}) {
    const o = new Obs(), w = o.socket = new WebSocket(`ws://127.0.0.1:${port}`, 'obswebsocket.json'); o.waiting = new Map(); o.count = 0; let open = false
    await new Promise((resolve, reject) => {
      const fail = why => reject(Object.assign(new Error('no connection to OBS: ' + why), { why }))
      w.onclose = async e => {
        for (const r of o.waiting.values()) r({ requestStatus: { result: false, code: 0, comment: 'the connection has ended' } }); o.waiting.clear()
        if (open) { if (!o.closed) onclose?.() } else fail(e.code === 4009 ? 'password' : await blocked() ? 'blocked' : 'absent')
      }
      w.onmessage = async e => {
        const { op, d } = JSON.parse(e.data), a = d.authentication
        if (op === 0) w.send(JSON.stringify({ op: 1, d: { rpcVersion: 1, eventSubscriptions: 0, authentication: a && await hash(await hash(password + a.salt) + a.challenge) } }))
        else if (op === 2) { open = true; resolve() }
        else if (op === 7) { o.waiting.get(d.requestId)?.(d); o.waiting.delete(d.requestId) }
      }
    })
    return o
  }
  /** One request of the obs-websocket protocol. Gives its answer: { requestStatus: { result, code, comment }, responseData }. */
  ask(requestType, requestData) {
    if (this.socket.readyState !== WebSocket.OPEN) return Promise.resolve({ requestStatus: { result: false, code: 0, comment: 'the connection has ended' } })
    return new Promise(done => { const requestId = String(++this.count); this.waiting.set(requestId, done); this.socket.send(JSON.stringify({ op: 6, d: { requestType, requestId, requestData } })) })
  }
  async must(requestType, requestData) { const r = await this.ask(requestType, requestData); if (!r.requestStatus.result) throw new Error(`OBS: ${r.requestStatus.comment ?? requestType}`); return r.responseData ?? {} }
  emit(text) { return this.must('CallVendorRequest', { vendorName: 'obs-browser', requestType: 'emit_event', requestData: { event_name: EVENT, event_data: { text } } }) } // as text, because OBS empties lists of numbers on their way
  /** Hands a text to the browser sources. False when OBS is behind: then it is better to leave one out than to come late. */
  tell(text) { if (this.waiting.size > 4) return false; this.emit(text).catch(() => { /* the connection has ended, which onclose tells */ }); return true }
  /** The browser source that shows this page, whatever it is called by now: { name, url }, or null. */
  async find(page) {
    for (const i of (await this.must('GetInputList', { inputKind: 'browser_source' })).inputs) {
      const { url } = (await this.must('GetInputSettings', { inputName: i.inputName })).inputSettings; if (url?.split('#')[0] === page) return { name: i.inputName, url }
    }
    return null
  }
  /** Puts a page as a browser source into the scene that is on the air, as high as the picture. shape: width by height. One that OBS has already is used again. Gives { name, url, fresh }: the address has a key in it, and fresh is false when the scene had it. */
  async place({ name, url: page, shape }) {
    const { currentProgramSceneName: sceneName } = await this.must('GetCurrentProgramScene'), old = await this.find(page)
    if (old) {
      if (!old.url.includes('#key=')) await this.must('SetInputSettings', { inputName: old.name, inputSettings: { url: old.url = withKey(page) } }) // somebody typed the address in
      const there = (await this.ask('GetSceneItemId', { sceneName, sourceName: old.name })).requestStatus.result; if (!there) await this.must('CreateSceneItem', { sceneName, sourceName: old.name }); return { ...old, fresh: !there }
    }
    const { baseHeight } = await this.must('GetVideoSettings'), url = withKey(page), taken = new Set((await this.must('GetInputList')).inputs.map(i => i.inputName)); let as = name; for (let i = 2; taken.has(as); i++) as = `${name} ${i}`
    await this.must('CreateInput', { sceneName, inputName: as, inputKind: 'browser_source', inputSettings: { url, is_local_file: false, height: baseHeight, width: Math.round(baseHeight * shape) } }); return { name: as, url, fresh: true }
  }
  /** What the sign of the page in OBS says, or null without one: { id: the first digits of the model it shows, needs: whether it lacks the one it was told of }. */
  async sign(name) {
    const r = await this.ask('GetSourceScreenshot', { sourceName: name, imageFormat: 'png' }); if (!r.responseData) return null
    const image = await createImageBitmap(new Blob([from64(r.responseData.imageData.split(',')[1])], { type: 'image/png' })), c = new OffscreenCanvas(CELLS * CELL, CELL).getContext('2d'); c.drawImage(image, 0, 0); const p = c.getImageData(0, 0, CELLS * CELL, CELL).data
    const at = i => { const k = 4 * (CELL * CELL * CELLS / 2 + i * CELL + CELL / 2); return [0, 1, 2, 3].map(j => p[k + j] > 127) }, [r0, g0, b0, a0] = at(0); if (!a0 || !b0 || r0 === g0) return null
    let v = 0; for (let i = 1; i < CELLS; i++) v = 2 * v + at(i)[0]; return { id: v.toString(16).padStart(6, '0'), needs: g0 }
  }
  close() { this.closed = true; this.socket.close() }
}
const withKey = page => `${page}#key=${encodeURIComponent(to64(crypto.getRandomValues(new Uint8Array(16))))}`
/** Whether this browser keeps the page from programs on this computer: Chrome asks the person first. */
async function blocked() {
  for (const name of ['loopback-network', 'local-network-access']) try { return (await navigator.permissions.query({ name })).state === 'denied' } catch { /* a browser without this rule */ }
  return false
}

/** The side with the camera: what it sees and hears, and what was chosen for the figure. */
export class Sender {
  /** state: anything that JSON can hold, such as { wear: 'navy' }. Change it with set. Its `model` is the id of the model from model.js, or '' for the page's own figure. */
  constructor(state = {}) { this.state = { model: '', ...state }; this.obs = null; this.told = -1e9; this.turn = 0; this.recenter() }
  set(state) { Object.assign(this.state, state); this.told = -1e9 }
  /**
   * Tells OBS that a link of the follow file picked, as the follower's onpick gives it: follower.onpick = (name, value) => sender.pick(name, value).
   * Every program connected to the WebSocket server of OBS gets it as a CustomEvent, { woora: 'pick', name, value }, and the Advanced Scene Switcher plugin, where it
   * is there, as the message "woora name value", which a macro can wait for to change the scene or play a sound. Nothing goes while OBS is not connected.
   */
  pick(name, value) {
    const obs = this.obs; if (!obs) return
    obs.ask('BroadcastCustomEvent', { eventData: { woora: 'pick', name, value } })   // answers are not waited for: a plugin that is not there says so, and that is all
    obs.ask('CallVendorRequest', { vendorName: 'AdvancedSceneSwitcher', requestType: 'AdvancedSceneSwitcherMessage', requestData: { message: `woora ${name} ${value}` } })
  }
  /** To be called when the follower of this page is recentered. How the person sits is told to the figure in OBS, which may be opened at any moment, with the head turned. */
  recenter() { this.rest = null; this.seen = 0; this.rows = []; this.told = -1e9 }
  /** One picture of the camera: values from read(), or null when no face is seen. dt: seconds since the one before. voice: [open, form], or null when no voice is listened to. body: from readBody(), or null when the body is not tracked. Call it all the time, also without a camera: the state goes this way too. */
  send(values, dt, voice = null, body = null) {
    if (values && !this.rest) {
      this.rows.push([...values]); this.seen += dt; if (this.seen >= 0.5) this.rest = this.rows[0].map((_, i) => short(i === 13 || i === 14 ? Math.min(...this.rows.map(r => r[i])) : this.rows.reduce((s, r) => s + r[i], 0) / this.rows.length)) // 13 and 14: eyeBlink, where the open eye counts
    }
    if (!this.obs) return
    const now = performance.now(), m = { t: Math.round(now), face: values && this.rest ? [...values].map(short) : null, body: body && this.rest ? [...body].map(short) : null, voice: voice && voice[0] >= 0 ? voice.map(short) : null }, full = now - this.told > AGAIN
    if (full) m.state = { ...this.state, rest: this.rest, sign: this.signing }; if (this.obs.tell(JSON.stringify(m)) && full) this.told = now
  }
  /**
   * Brings a model from model.js, or null for the page's own figure, to the page in OBS, whose source place or find gave. True once it is drawn there, false when the page did not answer, and null when give was called again meanwhile. What OBS has already is not sent twice.
   * OBS draws no source whose scene is off. The model is then sent at once and onhidden is called, and give waits for the scene to come on, however long that takes. */
  async give(source, model, onhidden) {
    const obs = this.obs, turn = ++this.turn, want = (model?.id ?? '000000').slice(0, 6); this.signing = false; this.set({ model: model?.id ?? '' }); let sent = -1e9, left = 25000, hidden = false
    try {
      for (let before = performance.now(); left > 0 && this.obs === obs;) {
        const off = (await obs.ask('GetSourceActive', { sourceName: source.name })).responseData?.videoShowing === false; if (turn !== this.turn) return null
        if (off) { if (!hidden) { hidden = true; if (model) await this.pour(obs, source, model, () => turn === this.turn); if (turn === this.turn) onhidden?.() } if (this.signing) { this.signing = false; this.told = -1e9 } await wait(500); before = performance.now(); continue }
        if (!this.signing) { this.signing = true; this.told = -1e9; await wait(150) } left -= performance.now() - before; before = performance.now()
        const s = await obs.sign(source.name); if (turn !== this.turn) return null; if (s && !s.needs && s.id === want) return true
        if (s?.needs && model && performance.now() - sent > 5000) { await this.pour(obs, source, model, () => turn === this.turn); sent = performance.now() }
        await wait(250)
      }
      return false
    } finally { if (turn === this.turn) { this.signing = false; this.told = -1e9 } }
  }
  async pour(obs, source, model, on) {
    const key = await keyOf(source.url, 'encrypt'); if (!key) throw new Error('the source in OBS has no key in its address: remove it there, and place it anew')
    const iv = crypto.getRandomValues(new Uint8Array(12)), sealed = new Uint8Array(await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, bytes(model.text))), of = Math.ceil(sealed.length / PIECE)
    for (let i = 0; i < of && on(); i++) await obs.emit(JSON.stringify({ model: model.id, iv: to64(iv), i, of, data: to64(sealed.subarray(i * PIECE, (i + 1) * PIECE)) }))
  }
}

/**
 * The side in OBS: moves a figure by what Sender sent. follower(): the Follower of vtuber.js as it is now, or null while there is none. onstate: called with the state whenever it has changed.
 * onmodel(text): a model has come; a promise that fulfils when it is drawn. Call shows(id) whenever another model is drawn, with '' for the page's own figure.
 * While Sender gives a model, a few dots in the corner say which one is drawn, as a page in OBS cannot answer in any other way: Sender looks at them in a picture of the source. They are gone when it is done.
 */
export function receive({ follower, onstate, onmodel }) {
  let last = null, text = null, state = null, rest = null, seated = null, shown = null, busy = false, parts = null; const dots = document.createElement('canvas'); dots.width = CELLS * CELL; dots.height = CELL; dots.style.cssText = `position:fixed;inset:0 auto auto 0;width:${CELLS * CELL}px;height:${CELL}px;display:none;z-index:9`; document.body.append(dots)
  const paint = () => {
    const needs = state?.model && state.model !== shown && !busy, on = state?.sign && (needs || shown !== null); dots.style.display = on ? 'block' : 'none'; if (!on) return; const c = dots.getContext('2d'), v = parseInt((shown || '000000').slice(0, 6), 16), put = (i, colour) => { c.fillStyle = colour; c.fillRect(i * CELL, 0, CELL, CELL) }
    put(0, needs ? '#0ff' : '#f0f'); for (let i = 1; i < CELLS; i++) put(i, v >> (CELLS - 1 - i) & 1 ? '#fff' : '#000')
  }
  async function part(m) {
    if (m.model !== state?.model || m.model === shown || busy) return; if (m.i === 0) parts = { iv: m.iv, all: [] }; if (!parts || parts.iv !== m.iv || m.i !== parts.all.length) return // a page that was opened in the middle of it waits for the next time
    parts.all.push(from64(m.data)); if (parts.all.length < m.of) return; const got = parts; parts = null; busy = true; paint()
    try {
      const key = await keyOf(location.href, 'decrypt'); if (!key) throw new Error('no key in the address'); await onmodel(new TextDecoder().decode(await crypto.subtle.decrypt({ name: 'AES-GCM', iv: from64(got.iv) }, key, await new Blob(got.all).arrayBuffer())))
    } catch (e) { console.error(e) } busy = false; paint()
  }
  function sit(f) { f.recenter(); for (let i = 0; i < 20; i++) f.see(rest, 1 / 30); seated = f } // the follower takes what it sees in the first half second as straight ahead
  addEventListener(EVENT, e => {
    let m; try { m = JSON.parse(e.detail.text) } catch { return } if (!m || typeof m !== 'object') return // another program's event of the same name
    if (m.data) return void part(m); const f = follower()
    if (m.state) {
      const now = JSON.stringify(m.state); if (now !== text) { text = now; state = m.state; paint(); onstate?.(state) }
      if (m.state.rest?.length === COUNT.face && String(m.state.rest) !== String(rest)) { rest = m.state.rest; seated = null }
    }
    const dt = last === null || m.t <= last ? 1 / 30 : Math.min(0.2, (m.t - last) / 1000); last = m.t; if (!f) return
    if (rest) { if (seated !== f) sit(f); f.see(m.face?.length === COUNT.face ? m.face : null, dt, m.body?.length === COUNT.body ? m.body : null) } if (m.voice) f.hear(...m.voice)
  })
  return { shows(id) { shown = id; paint() }, /** The last state, or null. */ get state() { return state } }
}
