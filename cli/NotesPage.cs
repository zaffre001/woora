// The page of woora ask. It is here and not in a file of its own so that woora stays one program. No double quotes inside.
namespace Woora.Cli
{
    static partial class Program
    {
        const string AskPage = @"<!doctype html><html lang='en'><meta charset='utf-8'><meta name='viewport' content='width=device-width'><title>woora notes</title>
<style>
:root{color-scheme:dark;--back:#1d1f23;--panel:#272a30;--line:#3b3f47;--text:#eceef1;--dim:#a3a9b4;--act:#ffb454}
*{box-sizing:border-box}body{margin:0;height:100vh;display:grid;grid-template-columns:1fr 360px;background:var(--back);color:var(--text);font:15px/1.5 system-ui,sans-serif}
main{display:flex;flex-direction:column;min-width:0;min-height:0;padding:16px;gap:12px}
#stage{flex:1;min-height:0;display:flex;align-items:center;justify-content:center}#stage canvas{max-width:100%;max-height:100%;border-radius:6px;background:#fff;cursor:crosshair;touch-action:none}
.row{display:flex;flex-wrap:wrap;gap:8px;align-items:center}#at{flex:1;min-width:120px;accent-color:var(--act)}#time{min-width:104px;text-align:right;color:var(--dim);font-variant-numeric:tabular-nums}
button,select,textarea{font:inherit;color:inherit;background:var(--panel);border:1px solid var(--line);border-radius:6px;padding:6px 12px}button{cursor:pointer}button:disabled{opacity:.45;cursor:default}
button:focus-visible,select:focus-visible,textarea:focus-visible,input:focus-visible,summary:focus-visible{outline:2px solid var(--act);outline-offset:1px}
aside{display:flex;flex-direction:column;min-height:0;background:var(--panel);border-left:1px solid var(--line)}form{padding:16px;display:grid;gap:10px;border-bottom:1px solid var(--line)}
textarea{background:var(--back);min-height:104px;resize:vertical;width:100%}#send{background:var(--act);color:#231a0c;border-color:transparent;font-weight:600;flex:1}
#notes{list-style:none;margin:0;padding:0;overflow:auto;flex:1}#notes li{padding:12px 16px;border-bottom:1px solid var(--line);overflow-wrap:anywhere;white-space:pre-wrap}#notes img{display:block;width:100%;border-radius:4px;margin-top:8px}
#notes .done{color:var(--dim)}#notes .said{margin-top:6px;color:var(--text)}.tag{font-size:13px;color:var(--act)}.done .tag{color:var(--dim)}.more{margin-top:8px;padding:2px 10px;font-size:13px}
#empty,#say{color:var(--dim);margin:0}#empty{padding:16px}#broken{background:#5b2a2a;border-radius:6px;padding:8px 12px;margin:0;overflow-wrap:anywhere}[hidden]{display:none!important}
summary{cursor:pointer;color:var(--dim)}#controls{display:grid;grid-template-columns:repeat(auto-fill,minmax(210px,1fr));gap:4px 16px;max-height:22vh;overflow:auto;padding-top:8px}#controls label{display:grid;grid-template-columns:84px 1fr;gap:8px;align-items:center;overflow-wrap:anywhere;font-size:13px}#controls input{min-width:0;width:100%;accent-color:var(--act)}
@media(max-width:800px){body{grid-template-columns:1fr;height:auto}main{height:78vh}aside{border-left:0;border-top:1px solid var(--line)}}
</style>
<main><p id='broken' role='status' hidden></p><div id='stage'><canvas id='c'></canvas></div>
<div class='row'><button id='play' type='button'></button><input id='at' type='range' min='0' value='0'><span id='time'></span></div>
<div class='row' id='looks'><select id='clip'></select></div><details id='poser'><summary></summary><div id='controls'></div></details></main>
<aside><form id='f'><p id='say'></p><textarea id='text' maxlength='4000'></textarea><div class='row'><button id='undo' type='button'></button><button id='send'></button></div></form><p id='empty'></p><ul id='notes'></ul></aside>
<script>
const lang = ['ko', 'ja'].find(l => (new URLSearchParams(location.search).get('lang') || navigator.language).startsWith(l)) || 'en', W = { ko: { play:'재생', stop:'일시정지', rest:'기본 자세', pose:'자세 미리보기 (저장되지 않음)', say:'마우스를 드래그해 그림을 그려 표시하고, 수정할 내용을 입력하세요.', hint:'예: 이 머리카락을 더 무겁게 흔들리게 해 주세요', undo:'실행 취소', send:'지시 저장', empty:'저장된 지시가 없습니다.', open:'대기 중', done:'완료', see:'스크린샷 보기', hide:'스크린샷 닫기', go:'이 장면으로 이동', broken:'리그를 수정 중이거나 오류가 있어 이전 상태를 표시합니다: ', off:'woora 연결이 끊어졌습니다. 명령을 다시 실행하세요.', fail:'저장하지 못했습니다: ', text:'지시 내용', at:'시각' },
 ja: { play:'再生', stop:'一時停止', rest:'基本のポーズ', pose:'ポーズのプレビュー (保存されません)', say:'マウスをドラッグして絵の上に印を描き、変えたい内容を入力してください。', hint:'例: この髪をもっと重く揺れるようにしてください', undo:'元に戻す', send:'メモを保存', empty:'保存されたメモはありません。', open:'未対応', done:'完了', see:'スクリーンショットを表示', hide:'スクリーンショットを閉じる', go:'この場面へ移動', broken:'リグが編集中か、エラーがあります。最後に正常だった状態を表示しています: ', off:'wooraとの接続が切れました。コマンドをもう一度実行してください。', fail:'保存できませんでした: ', text:'メモの内容', at:'時刻' },
 en: { play:'Play', stop:'Pause', rest:'Default pose', pose:'Pose preview (not saved)', say:'Click and drag to draw on the image, then describe the change you want.', hint:'e.g. Make this hair swing more heavily', undo:'Undo', send:'Save note', empty:'No saved notes.', open:'Open', done:'Done', see:'Show screenshot', hide:'Hide screenshot', go:'Go to frame', broken:'The rig is being edited or has an error. Showing the last working version: ', off:'Lost connection to woora. Run the command again.', fail:'Could not save: ', text:'Note', at:'Timeline' } }[lang]
const $ = id => document.getElementById(id), g = $('c').getContext('2d')
document.documentElement.lang = lang; $('poser').firstChild.textContent = W.pose; $('say').textContent = W.say; $('text').placeholder = W.hint; $('text').ariaLabel = W.text; $('at').ariaLabel = W.at; $('undo').textContent = W.undo; $('send').textContent = W.send; $('empty').textContent = W.empty
let state = null, frames = [], count = 1, now = 0, playing = false, take = 0, marks = [], drawing = null, last = 0, pose = {}, told = ''

const pairs = kind => [...document.querySelectorAll('select[data-kind=' + kind + ']')].filter(s => s.value !== s.dataset.usual).map(s => s.dataset.group + '=' + s.value).join(',')
const look = () => ({ clip: $('clip').value, wear: pairs('wear'), face: pairs('face'), set: Object.entries(pose).filter(p => p[1] !== 0).map(p => p.join('=')).join(',') })

function problem(t) { $('broken').textContent = t; $('broken').hidden = !t }
async function show(at = 0, go = playing) {
  const mine = ++take, what = look(), clip = state.clips.find(c => c.name === what.clip); count = clip ? clip.frames : 1; frames = []; now = Math.min(at, count - 1); marks = []; $('at').max = count - 1; $('at').disabled = $('play').disabled = count < 2; play(go && count > 1)
  for (let i = 0; i < count; i++) {
    let r; try { r = await fetch('/frame?' + new URLSearchParams({ ...what, i })) } catch { return }
    if (mine !== take) return; if (!r.ok) { problem((await r.json()).error); return }
    const b = await createImageBitmap(await r.blob()); if (mine !== take) return; frames[i] = b; if (i === now || i === 0) draw()
  }
}
function draw() {
  const f = frames[now] || frames[frames.length - 1]; if (!f) return; const c = $('c'); if (c.width !== f.width || c.height !== f.height) { c.width = f.width; c.height = f.height }
  g.drawImage(f, 0, 0); g.lineCap = g.lineJoin = 'round'
  for (const m of marks) for (const [w, s] of [[8, '#fff'], [4, '#e5263c']]) { g.lineWidth = w; g.strokeStyle = s; g.beginPath(); g.moveTo(m[0] * c.width, m[1] * c.height); for (let i = 0; i < m.length; i += 2) g.lineTo(m[i] * c.width, m[i + 1] * c.height); g.stroke() }
  $('at').value = now; $('time').textContent = count < 2 ? '' : (now / state.fps).toFixed(2) + ' / ' + (count / state.fps).toFixed(2) + ' s'; $('undo').disabled = !marks.length
}
function play(on) { playing = on; if (on) marks = []; $('play').textContent = on ? W.stop : W.play; last = performance.now() }
function tick(t) { requestAnimationFrame(tick); if (!playing || t - last < 1000 / state.fps) return; const next = (now + 1) % count; if (!frames[next]) return; last = t; now = next; draw() }
function seek(i) { play(false); marks = []; now = Math.max(0, Math.min(count - 1, i)); draw() }

$('play').onclick = () => { play(!playing); draw() }; $('at').oninput = () => seek(+$('at').value); $('undo').onclick = () => { marks.pop(); draw() }; $('clip').onchange = () => show(0, true)
addEventListener('keydown', e => { if (/TEXTAREA|SELECT|INPUT|BUTTON|SUMMARY/.test(e.target.tagName) || count < 2) return; if (e.key === ' ') { e.preventDefault(); $('play').click() } else if (e.key === 'ArrowLeft') seek(now - 1); else if (e.key === 'ArrowRight') seek(now + 1) })
const place = e => { const r = $('c').getBoundingClientRect(); return [(e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height].map(v => +Math.max(0, Math.min(1, v)).toFixed(4)) }
$('c').onpointerdown = e => { if (e.button || !frames[now]) return; e.preventDefault(); $('c').setPointerCapture(e.pointerId); if (playing) play(false); drawing = place(e); marks.push(drawing); draw() }
$('c').onpointermove = e => { if (drawing) { drawing.push(...place(e)); draw() } }
$('c').onpointerup = $('c').onpointercancel = () => { if (drawing) { drawing = null; $('text').focus() } }

$('f').onsubmit = async e => {
  e.preventDefault(); const text = $('text').value.trim(); if (!text) { $('text').focus(); return } if (!frames[now]) return
  play(false); draw(); $('send').disabled = true
  try { const r = await fetch('/note', { method: 'POST', body: JSON.stringify({ ...look(), i: '' + now, text, marks, picture: $('c').toDataURL('image/png') }) }), o = await r.json(); if (!r.ok) throw new Error(o.error); $('text').value = ''; marks = []; problem(''); draw(); await poll() }
  catch (x) { problem(W.fail + x.message) } finally { $('send').disabled = false }
}
$('text').onkeydown = e => { if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) $('f').requestSubmit() }

function el(tag, text, cls) { const n = document.createElement(tag); if (text != null) n.textContent = text; if (cls) n.className = cls; return n }
function list() {
  const all = [...state.notes].sort((a, b) => a.done - b.done || b.n - a.n); $('empty').hidden = all.length > 0
  $('notes').replaceChildren(...all.map(n => {
    const li = el('li', null, n.done ? 'done' : ''); li.append(el('div', n.n + ' · ' + (n.done ? W.done : W.open) + (n.clip ? ' · ' + n.clip + ' ' + (n.frame / state.fps).toFixed(2) + ' s' : ''), 'tag'), el('div', n.text)); if (n.said) li.append(el('div', '→ ' + n.said, 'said'))
    const row = el('div', null, 'row'); li.append(row)
    if (n.clip && state.clips.some(c => c.name === n.clip)) { const b = el('button', W.go, 'more'); b.onclick = () => { $('clip').value = n.clip; show(n.frame, false) }; row.append(b) }
    if (n.image) { const b = el('button', W.see, 'more'); let pic = null; b.onclick = () => { if (pic) { pic.remove(); pic = null } else { pic = el('img'); pic.src = '/picture?n=' + n.n; pic.alt = n.text; li.append(pic) } b.textContent = pic ? W.hide : W.see }; row.append(b) }
    return li
  }))
}
function menus() {
  const was = look(), old = {}; document.querySelectorAll('#looks select[data-kind]').forEach(s => { old[s.dataset.kind + s.dataset.group] = s.value; s.parentNode.remove() })
  $('clip').replaceChildren(new Option(W.rest, ''), ...state.clips.map(c => new Option(c.name, c.name))); $('clip').value = state.clips.some(c => c.name === was.clip) ? was.clip : !frames.length && state.clips.length ? state.clips[0].name : ''
  for (const kind of ['wear', 'face']) for (const q of state[kind]) { const l = el('label', q.name + ' '), s = el('select'); s.append(...q.options.map(o => new Option(o, o))); s.dataset.kind = kind; s.dataset.group = q.name; s.dataset.usual = q.usual; s.value = q.options.includes(old[kind + q.name]) ? old[kind + q.name] : q.usual; s.onchange = () => show(now); l.append(s); $('looks').append(l) }
  pose = Object.fromEntries(Object.entries(pose).filter(p => state.controls.some(c => c.name === p[0]))); $('poser').hidden = !state.controls.length; let wait
  $('controls').replaceChildren(...state.controls.map(c => { const l = el('label', c.name), i = el('input'); i.type = 'range'; i.min = c.min; i.max = c.max; i.step = (c.max - c.min) / 100; i.value = pose[c.name] || 0; i.oninput = () => { pose[c.name] = Math.abs(+i.value) < (c.max - c.min) / 100 ? 0 : +i.value; clearTimeout(wait); wait = setTimeout(() => show(now, false), 120) }; l.append(i); return l }))
}
async function poll() {
  let s; try { s = await (await fetch('/state')).json() } catch { problem(W.off); state && (state.lost = true); return }
  const first = !state, fresh = first || s.edition !== state.edition, back = state && state.lost; state = s; if (first) document.title = s.name + ' · woora'
  if (s.error) { problem(s.error); return } if (s.broken) problem(W.broken + s.broken); else if (fresh || back || $('broken').textContent.startsWith(W.broken)) problem('')
  const said = JSON.stringify(s.notes); if (said !== told || fresh) { told = said; list() }
  if (first || fresh && !marks.length && !drawing) { menus(); await Promise.resolve(); show(now, first || playing) } else if (fresh) state.edition = -1
}
addEventListener('beforeunload', e => { if ($('text').value.trim() || marks.length) e.preventDefault() })
poll().then(() => { requestAnimationFrame(tick); setInterval(poll, 1500) })
</script></html>";
    }
}
