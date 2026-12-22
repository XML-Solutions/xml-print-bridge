import http from 'node:http'
import { randomUUID, timingSafeEqual } from 'node:crypto'

const MAX_BYTES = 2 * 1024 * 1024

export function createBridge({ token, submit, mode }) {
  if (typeof token !== 'string' || !/^[A-Za-z0-9_-]{32,128}$/.test(token)) {
    throw new Error('Set XML_PRINT_TOKEN to 32–128 URL-safe characters.')
  }
  const credential = Buffer.from('Bearer ' + token)
  let busy = false
  const server = http.createServer({ requestTimeout: 10_000, headersTimeout: 5_000, connectionsCheckingInterval: 1000 }, async (req, res) => {
    const reply = (status, body, close = false) => {
      res.writeHead(status, {
        'Content-Type': 'application/json; charset=utf-8',
        'Cache-Control': 'no-store',
        ...(close ? { Connection: 'close' } : {})
      })
      res.end(JSON.stringify(body))
    }
    const port = server.address()?.port
    if (req.headers.origin !== undefined ||
        !['localhost:' + port, '127.0.0.1:' + port].includes(req.headers.host)) {
      return reply(403, { ok: false, code: 'local_client_required' }, true)
    }
    if (req.method === 'GET' && req.url === '/health') {
      return reply(200, { ok: true, service: 'xml-print-bridge', mode })
    }
    if (req.method !== 'POST' || req.url !== '/v1/jobs') {
      return reply(404, { ok: false, code: 'not_found' }, true)
    }
    const provided = Buffer.from(req.headers.authorization ?? '')
    if (provided.length !== credential.length || !timingSafeEqual(provided, credential)) {
      return reply(401, { ok: false, code: 'unauthorized' }, true)
    }
    if (req.headers['content-type'] !== 'application/pdf') {
      return reply(415, { ok: false, code: 'pdf_required' }, true)
    }
    const size = Number(req.headers['content-length'])
    if (!Number.isSafeInteger(size) || size < 1) {
      return reply(411, { ok: false, code: 'content_length_required' }, true)
    }
    if (size > MAX_BYTES) return reply(413, { ok: false, code: 'pdf_too_large' }, true)
    const copies = Number(req.headers['x-print-copies'] ?? '1')
    if (!Number.isInteger(copies) || copies < 1 || copies > 100) {
      return reply(400, { ok: false, code: 'invalid_copies' }, true)
    }
    if (busy) return reply(429, { ok: false, code: 'busy' }, true)
    busy = true
    try {
      let bytes = 0
      const chunks = []
      for await (const chunk of req) {
        bytes += chunk.length
        chunks.push(chunk)
      }
      const pdf = Buffer.concat(chunks, bytes)
      if (bytes !== size || !pdf.subarray(0, 5).equals(Buffer.from('%PDF-'))) {
        return reply(400, { ok: false, code: 'invalid_pdf' })
      }
      const id = randomUUID()
      await submit({ id, pdf, copies })
      return reply(202, { ok: true, id, status: mode === 'capture' ? 'captured' : 'spooled' })
    } catch {
      if (!res.destroyed && !res.headersSent) {
        return reply(502, { ok: false, code: 'submission_unconfirmed' }, true)
      }
    } finally {
      busy = false
    }
  })
  return server
}
