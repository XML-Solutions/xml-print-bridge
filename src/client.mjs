// Browser only. The session token stays in memory. To remember the browser, IndexedDB keeps a signing key
// that scripts can use but not export.
const encode = bytes => btoa(String.fromCharCode(...new Uint8Array(bytes)))
  .replaceAll('+', '-').replaceAll('/', '_').replace(/=+$/, '')
const algorithm = { name: 'ECDSA', namedCurve: 'P-256', hash: 'SHA-256' }

function storage(mode, action) {
  return new Promise((resolve, reject) => {
    const opening = indexedDB.open('xml-print-bridge', 1)
    opening.onupgradeneeded = () => opening.result.createObjectStore('devices')
    opening.onerror = () => reject(opening.error)
    opening.onsuccess = () => {
      const db = opening.result
      const transaction = db.transaction('devices', mode)
      const request = action(transaction.objectStore('devices'))
      transaction.oncomplete = () => { db.close(); resolve(request.result) }
      transaction.onerror = transaction.onabort = () => { db.close(); reject(transaction.error) }
    }
  })
}

export function createPrintClient(port = 17892) {
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new TypeError('Invalid port')
  const base = 'http://127.0.0.1:' + port
  let token
  let connecting

  async function call(path, method, headers, body) {
    const response = await fetch(base + path, {
      method, headers, body, credentials: 'omit', redirect: 'error',
      cache: 'no-store', referrerPolicy: 'no-referrer', signal: AbortSignal.timeout(15_000)
    })
    const result = await response.json()
    if (!response.ok || !result.ok) throw new Error(result.code ?? 'request_failed')
    return result
  }

  async function resume() {
    const device = await storage('readonly', store => store.get(port)).catch(() => undefined)
    if (!device) return null
    const id = { 'X-Device-Id': device.id }
    try {
      const { challenge } = await call('/v1/session', 'POST', id)
      const text = new TextEncoder().encode('xml-print-bridge session\n' + location.origin + '\n' + challenge)
      const signature = encode(await crypto.subtle.sign(algorithm, device.key, text))
      const grant = await call('/v1/session', 'POST', { ...id, 'X-Device-Challenge': challenge, 'X-Device-Signature': signature })
      token = grant.token
      return grant.expires
    } catch (error) {
      if (error.message !== 'device_unknown') throw error
      await storage('readwrite', store => store.delete(port))
      return null
    }
  }

  // Concurrent requests share one attempt.
  const connect = () => connecting ??= resume().finally(() => { connecting = undefined })

  async function request(path, method, headers = {}, body) {
    if (!token && !await connect()) throw new Error('pairing_required')
    const send = () => call(path, method, { ...headers, Authorization: 'Bearer ' + token }, body)
    try {
      return await send()
    } catch (error) {
      // The bridge restarted or the session ended. Nothing was accepted, so the same request is safe to repeat.
      if (error.message !== 'unauthorized') throw error
      token = undefined
      if (!await connect()) throw error
      return send()
    }
  }

  function job(id, method) {
    if (!/^[a-f0-9-]{36}$/.test(id)) throw new TypeError('Invalid job ID')
    return request('/v1/jobs/' + id, method)
  }

  return {
    connect,
    async pair(code, { remember = false } = {}) {
      const headers = { 'X-Pairing-Code': code.trim() }
      let keys
      if (remember) {
        keys = await crypto.subtle.generateKey(algorithm, false, ['sign', 'verify'])
        headers['X-Device-Key'] = encode(await crypto.subtle.exportKey('spki', keys.publicKey))
        // Fails here, before using the code, if this browser cannot store the key.
        await storage('readonly', store => store.count())
      }
      const grant = await call('/v1/pair', 'POST', headers)
      token = grant.token
      if (keys && grant.device) await storage('readwrite', store => store.put({ id: grant.device, key: keys.privateKey }, port))
      return grant.expires
    },
    async forget() {
      try {
        if (token || await connect()) await request('/v1/session', 'DELETE')
      } catch (error) {
        if (error.message !== 'device_unknown') throw error
      } finally {
        token = undefined
        await storage('readwrite', store => store.delete(port))
      }
    },
    submit(pdf, { key, copies = 1, captureOnly = false } = {}) {
      if (typeof key !== 'string' || !key) throw new TypeError('Provide a stable idempotency key')
      return request('/v1/jobs', 'POST', {
        'Content-Type': 'application/pdf', 'Idempotency-Key': key, 'X-Print-Copies': String(copies),
        ...(captureOnly ? { 'X-Capture-Only': '1' } : {})
      }, pdf)
    },
    status: id => job(id, 'GET'),
    cancel: id => job(id, 'DELETE')
  }
}
