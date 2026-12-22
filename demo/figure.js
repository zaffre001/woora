// What face.html and obs.html do alike with the figure, so that both show the same.
import { load } from '../woora.js'
import { Follower } from '../vtuber.js'
import { readModel } from '../model.js'
/** Width by height of the source in OBS: wide enough for a hand that waves. */
export const WIDE = 1.3
/** The figure of the demo, for who has brought none. Another model of this server can be named instead, for a device that has no file of its own. */
export async function demo(file = 'claude/claude.woora') {
  const at = new URL(file, location.href); if (at.origin !== location.origin) throw new Error(`${file}: not on this server`) // only what this server has, whoever wrote the address
  const r = await fetch(at); if (!r.ok) throw new Error(`${file}: ${r.status}`); return { ...await readModel(await r.text()), id: '' }
}
/** The clip that plays all the time below the gestures, or undefined. */
export const ground = model => model.clips.idle ? 'idle' : Object.keys(model.clips).find(c => model.clips[c].loop)

/** Draws a model on a canvas of its own in a place of the page. Throws when the model has errors, and leaves nothing behind then. */
export async function open(place, model) {
  const canvas = document.createElement('canvas'); canvas.ariaHidden = 'true'; place.prepend(canvas); let figure, follow
  const close = () => { follow?.free(); if (figure) { figure.free(); figure.gl.getExtension('WEBGL_lose_context')?.loseContext() } canvas.remove() }
  try {
    figure = await load(canvas, { model, crop: model.view, auto: false }); follow = new Follower(figure, model.follow ?? '{ "wooraFollow": 1, "controls": {} }')
    const base = ground(model); if (base) figure.play(base, { fade: 0 }); figure.settle(); follow.step(0); figure.frame(0)
  } catch (e) { close(); throw e }
  return { figure, follow, model, close, was: { wear: {}, face: {}, gesture: '' } }
}

/** state: { model: id, wear: { group: option }, face: { group: name or null }, gesture: clip or '', crop: [x, y, w, h], mirror, strength }. Only what differs from before is changed. */
export function dress(shown, state) {
  if (state.model !== shown.model.id) return // meant for another one, which is still on its way
  const { figure, follow, was } = shown; shown.was = { ...state, wear: { ...state.wear }, face: { ...state.face } }
  for (const [group, option] of Object.entries(state.wear ?? {})) if (was.wear[group] !== option) figure.wear(group, option)
  for (const [group, name] of Object.entries(state.face ?? {})) if (was.face[group] !== name) figure.face(name, { group })
  if (state.gesture !== was.gesture) { if (state.gesture) figure.play(state.gesture, { lane: 1 }); else figure.stop(1, 0.4) }
  if (state.mirror !== was.mirror) follow.mirror = state.mirror; if (state.strength !== was.strength) follow.strength = state.strength
  if (state.crop) figure.crop = state.crop
}
