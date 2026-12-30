// A figure in one file, as `woora pack` writes it, opened in the browser and kept there.
/** The text of a .woora file as a model: { text, id, name, view, clips, outfits, faces, rig, atlas, follow, pages }. Throws an Error whose `why` is 'other' when it is not such a file, or 'newer' when a later woora wrote it. */
export async function readModel(text) {
  const no = why => Object.assign(new Error('not a woora model: ' + why), { why }); let m; try { m = JSON.parse(text) } catch { throw no('other') }
  if (!m || typeof m !== 'object' || !m.wooraModel) throw no('other'); if (m.wooraModel !== 1) throw no('newer')
  if (typeof m.rig !== 'string' || typeof m.atlas !== 'string' || !m.pages || m.view?.length !== 4) throw no('other')
  return { clips: {}, outfits: {}, faces: {}, ...m, text, id: [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)))].slice(0, 8).map(b => b.toString(16).padStart(2, '0')).join('') }
}
/** One model kept in this browser for the next time, as text. Where a browser keeps nothing, get gives null. */
export const shelf = {
  async get() { try { return await this.ask('readonly', s => s.get('model')) ?? null } catch { return null } },
  async put(text) { try { await this.ask('readwrite', s => text ? s.put(text, 'model') : s.delete('model')); return true } catch { return false } },
  ask(mode, what) {
    return new Promise((done, no) => {
      const open = indexedDB.open('woora', 1); open.onupgradeneeded = () => open.result.createObjectStore('shelf'); open.onerror = () => no(open.error)
      open.onsuccess = () => { const db = open.result, t = db.transaction('shelf', mode), r = what(t.objectStore('shelf')); t.oncomplete = () => { db.close(); done(r.result) }; t.onerror = t.onabort = () => { db.close(); no(t.error) } }
    })
  }
}
