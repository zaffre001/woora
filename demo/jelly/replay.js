// A whole game as a short text for a link: the seed, when and where each one was dropped, and the score that came of it.
import { Game } from './game.js'
import { WIDTH } from './sim.js'

/** Count this up whenever a change to the rules or to the physics makes old games end differently. */
const VERSION = 1, MOST = 5000, LONGEST = 60 * 60 * 60 // drops, and ticks: an hour
const SIGNS = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_'

/** The box of a day, the same for everyone whose calendar shows it. */
export const dayOf = date => date.getFullYear() * 10000 + (date.getMonth() + 1) * 100 + date.getDate()
export function seedOf(day) { let h = day >>> 0; for (const m of [0x45d9f3b, 0x45d9f3b, 1]) h = Math.imul(h ^ h >>> 16, m) >>> 0; return h || 1 } // days that follow each other shall not begin alike

/** Numbers of any size take 7 bits a byte, the least first; 6 bits make a sign. */
export function encode(game) {
  const bytes = [], put = n => { while (n > 127) { bytes.push(n % 128 + 128); n = Math.floor(n / 128) } bytes.push(n) }; let was = 0
  put(VERSION); put(game.seed >>> 0); put(game.score); put(game.drops.length); for (const [t, x] of game.drops) { put(t - was); put(x); was = t }
  let s = ''; for (let i = 0; i < bytes.length; i += 3) { const n = bytes[i] << 16 | (bytes[i + 1] ?? 0) << 8 | (bytes[i + 2] ?? 0); for (let k = 0; k < Math.min(4, bytes.length - i + 1); k++) s += SIGNS[n >> (18 - 6 * k) & 63] } return s
}
/** { seed, score, drops }. Throws if the text is damaged or from other rules. */
export function decode(text) {
  const bytes = []; let bits = 0, n = 0, i = 0; if (text.length > 60000) throw new Error('this link is damaged')
  for (const c of text) { const v = SIGNS.indexOf(c); if (v < 0) throw new Error('this link is damaged'); n = (n << 6 | v) & 0xffff; bits += 6; if (bits >= 8) { bits -= 8; bytes.push(n >> bits & 255) } }
  const get = () => { let v = 0, f = 1; for (;;) { if (i >= bytes.length || f > 2 ** 35) throw new Error('this link is damaged'); const b = bytes[i++]; v += (b & 127) * f; if (b < 128) return v; f *= 128 } }
  if (get() !== VERSION) throw new Error('this link was made with other rules'); const seed = get(), score = get(), count = get(), drops = []; let t = 0; if (seed > 0xffffffff || count > MOST) throw new Error('this link is damaged')
  for (let k = 0; k < count; k++) { t += get(); const x = get(); if (x > WIDTH || t > LONGEST) throw new Error('this link is damaged'); drops.push([t, x]) }
  if (i !== bytes.length) throw new Error('this link is damaged'); return { seed, score, drops }
}
/** Plays it without a picture and gives the game. Its score is the true one, whatever the link says. */
export function play({ seed, drops }) {
  const g = new Game(seed), end = (drops.length ? drops[drops.length - 1][0] : 0) + 1800; let i = 0; while (!g.over && g.sim.tick < end) { while (i < drops.length && drops[i][0] === g.sim.tick) g.drop(drops[i++][1]); g.tick() } return g
}
