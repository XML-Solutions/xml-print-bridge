import http from 'node:http'
import { readFileSync } from 'node:fs'
import { matches } from './pairing.mjs'
import { openQueue } from './queue.mjs'

const { version } = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'))
const MAX_BYTES = 2 * 1024 * 1024
const MAX_DISCARDED = 32 * 1024 * 1024
const jobRoute = /^\/v1\/jobs\/([a-f0-9-]{36})$/
const queueRoute = /^\/v1\/queue(?:\/([a-f0-9-]{36})(\/pdf)?)?$/

export function createBridge({ token, submit, mode, pairing, file, target = mode, held = false, operator }) {
  if (typeof token !== 'string' || !/^[A-Za-z0-9_-]{32,128}$/.test(token)) {
    throw new Error('Set XML_PRINT_TOKEN to 32–128 URL-safe characters.')
  }
  if (operator !== undefined && (!/^[A-Za-z0-9_-]{32,128}$/.test(operator) || operator === token)) {
    throw new Error('Set XML_PRINT_OPERATOR_TOKEN to a different 32–128 character secret.')
  }
  let queue
  let uploads = 0
  const server = http.createServer({
    requestTimeout: 10_000, headersTimeout: 5_000, connectionsCheckingInterval: 1000
  }, (req, res) => {
    const reply = (status, body) => {
      if (res.destroyed || res.headersSent) return
      res.writeHead(status, {
        'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store',
        ...(status >= 400 ? { Connection: 'close' } : {})
      })
      res.end(JSON.stringify(body))
    }
    // Closing while the client still uploads resets the connection and hides the reason, so read the rest first.
    async function fail(status, code) {
      let discarded = 0
      if (!req.complete && !req.destroyed && !req.readableEnded) {
        await new Promise(resolve => {
          req.once('end', resolve).once('close', resolve).on('data', chunk => {
            discarded += chunk.length
            if (discarded > MAX_DISCARDED) resolve()
          })
        })
      }
      reply(status, { ok: false, code })
    }
    // The desktop operator sees and cancels the jobs of every origin. Other credentials stay in their namespace.
    function manage(id, document) {
      const { method } = req
      if (!id && method === 'GET') return reply(200, { ok: true, held: queue.held, jobs: queue.recent() })
      if (!id && method === 'DELETE') return reply(200, { ok: true, cancelled: queue.purge() })
      const job = id && queue.find(id)
      if (!job) return fail(404, 'not_found')
      if (document && method === 'GET') {
        const pdf = queue.document(id)
        if (!pdf) return fail(404, 'document_unavailable')
        res.writeHead(200, { 'Content-Type': 'application/pdf', 'Content-Length': pdf.length, 'Cache-Control': 'no-store' })
        return res.end(pdf)
      }
      if (document || method !== 'DELETE') return fail(404, 'not_found')
      return queue.cancel(job.owner, id) ? reply(200, { ok: true, ...queue.find(id) }) : fail(409, 'not_queued')
    }
    async function handle() {
      const port = server.address()?.port
      const { origin, authorization } = req.headers
      const web = origin !== undefined
      if (!['localhost:' + port, '127.0.0.1:' + port].includes(req.headers.host) ||
          (web && origin !== pairing?.origin)) return fail(403, 'local_client_required')
      if (web) {
        res.setHeader('Vary', 'Origin')
        res.setHeader('Access-Control-Allow-Origin', origin)
        if (req.method === 'OPTIONS') {
          res.setHeader('Access-Control-Allow-Methods', 'GET, POST, DELETE')
          res.setHeader('Access-Control-Allow-Headers', 'Authorization, Content-Type, X-Print-Copies, Idempotency-Key, Prefer, X-Pairing-Code, X-Capture-Only, X-Device-Key, X-Device-Id, X-Device-Challenge, X-Device-Signature')
          if (req.headers['access-control-request-private-network'] === 'true') {
            res.setHeader('Access-Control-Allow-Private-Network', 'true')
          }
          return reply(204)
        }
        if (req.method === 'POST' && req.url === '/v1/pair') {
          const key = req.headers['x-device-key']
          if (key !== undefined && !pairing.validKey(key)) return fail(400, 'invalid_device_key')
          const grant = pairing.exchange(req.headers['x-pairing-code'], key)
          return grant ? reply(200, { ok: true, ...grant }) : fail(401, 'pairing_denied')
        }
        // A remembered browser asks for a challenge, signs it and gets a session without a code.
        if (req.method === 'POST' && req.url === '/v1/session') {
          const { 'x-device-id': id, 'x-device-challenge': challenge, 'x-device-signature': signature } = req.headers
          if (challenge === undefined) {
            const value = pairing.challenge(id)
            return value ? reply(200, { ok: true, challenge: value }) : fail(401, 'device_unknown')
          }
          const grant = pairing.resume(id, challenge, signature)
          return grant ? reply(200, { ok: true, ...grant }) : fail(401, 'device_denied')
        }
      }
      if (req.method === 'GET' && req.url === '/health') {
        if (!queue.healthy) return fail(503, 'storage_failure')
        return reply(200, { ok: true, service: 'xml-print-bridge', version, mode, held: queue.held })
      }
      const route = queueRoute.exec(req.url)
      if (route) {
        if (web || !operator || !matches(authorization, 'Bearer ' + operator)) return fail(401, 'unauthorized')
        return manage(route[1], Boolean(route[2]))
      }
      if (web ? !pairing.accepts(authorization) : !matches(authorization, 'Bearer ' + token)) {
        return fail(401, 'unauthorized')
      }
      if (web && req.method === 'DELETE' && req.url === '/v1/session') {
        const device = pairing.deviceOf(authorization)
        if (!device) return fail(404, 'device_unknown')
        pairing.forget(device)
        return reply(200, { ok: true })
      }
      const owner = origin ?? 'local'
      const id = jobRoute.exec(req.url)?.[1]
      if (id && ['GET', 'DELETE'].includes(req.method)) {
        if (!queue.get(owner, id)) return fail(404, 'not_found')
        if (req.method === 'DELETE' && !queue.cancel(owner, id)) return fail(409, 'not_queued')
        return reply(200, { ok: true, ...queue.get(owner, id) })
      }
      if (req.method !== 'POST' || req.url !== '/v1/jobs') return fail(404, 'not_found')
      if (req.headers['x-capture-only'] !== undefined && mode !== 'capture') return fail(409, 'capture_required')
      const key = req.headers['idempotency-key']
      if ((web || key !== undefined) && !/^[A-Za-z0-9_.:-]{1,128}$/.test(key ?? '')) {
        return fail(400, 'invalid_idempotency_key')
      }
      if (req.headers['content-type'] !== 'application/pdf') return fail(415, 'pdf_required')
      const size = Number(req.headers['content-length'])
      if (!Number.isSafeInteger(size) || size < 1) return fail(411, 'content_length_required')
      if (size > MAX_BYTES) return fail(413, 'pdf_too_large')
      const copies = Number(req.headers['x-print-copies'] ?? '1')
      if (!Number.isInteger(copies) || copies < 1 || copies > 100) return fail(400, 'invalid_copies')
      if (uploads >= 8) return fail(429, 'busy')
      const chunks = []
      uploads++
      try {
        for await (const chunk of req) chunks.push(chunk)
      } finally {
        uploads--
      }
      const pdf = Buffer.concat(chunks)
      if (pdf.length !== size || pdf.subarray(0, 5).toString() !== '%PDF-') return fail(400, 'invalid_pdf')
      if (web && !pairing.accepts(authorization)) return fail(401, 'unauthorized')
      const job = queue.enqueue({ owner, key, pdf, copies })
      if (job.error) return fail(job.error === 'key_conflict' ? 409 : 429, job.error)
      if (web || req.headers.prefer === 'respond-async') return reply(202, { ok: true, ...job })
      const status = await queue.wait(owner, job.id)
      if (status === 'unconfirmed') return fail(502, 'submission_unconfirmed')
      return reply(202, { ok: true, id: job.id, status })
    }
    handle().catch(() => fail(503, 'request_unconfirmed'))
  })
  server.once('listening', () => {
    queue = openQueue({ file, target, mode, submit, held })
    server.queue = queue
  })
  server.once('close', () => void queue?.close())
  return server
}
