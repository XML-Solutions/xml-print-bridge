// Browser only. Credentials never enter URLs, cookies or persistent storage.
export function createPrintClient(port = 17892) {
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new TypeError('Invalid port')
  const base = 'http://127.0.0.1:' + port
  let token
  async function request(path, method, headers = {}, body) {
    if (path !== '/v1/pair') {
      if (!token) throw new Error('pairing_required')
      headers.Authorization = 'Bearer ' + token
    }
    const response = await fetch(base + path, {
      method, headers, body, credentials: 'omit', redirect: 'error',
      cache: 'no-store', referrerPolicy: 'no-referrer', signal: AbortSignal.timeout(15_000)
    })
    const result = await response.json()
    if (!response.ok || !result.ok) throw new Error(result.code ?? 'request_failed')
    return result
  }
  function job(id, method) {
    if (!/^[a-f0-9-]{36}$/.test(id)) throw new TypeError('Invalid job ID')
    return request('/v1/jobs/' + id, method)
  }
  return {
    async pair(code) {
      const grant = await request('/v1/pair', 'POST', { 'X-Pairing-Code': code.trim() })
      token = grant.token
      return grant.expires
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
