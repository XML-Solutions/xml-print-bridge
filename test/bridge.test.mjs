import { connect } from 'node:net'
import test from 'node:test'
import assert from 'node:assert/strict'
import { once } from 'node:events'
import { createBridge } from '../src/server.mjs'

test('local authenticated job, invalid input and ambiguous submission', async t => {
  const token = 'x'.repeat(32)
  const seen = []
  const server = createBridge({
    token, mode: 'capture',
    submit(job) {
      if (job.copies === 3) throw new Error('uncertain')
      seen.push(job)
    }
  })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => new Promise(resolve => server.close(resolve)))
  const url = 'http://127.0.0.1:' + server.address().port
  const headers = { authorization: 'Bearer ' + token, 'content-type': 'application/pdf' }
  const pdf = '%PDF-1.4\nsynthetic\n%%EOF'
  const job = (h, body = pdf) => fetch(url + '/v1/jobs', { method: 'POST', headers: h, body })
  assert.equal((await (await fetch(url + '/health')).json()).mode, 'capture')
  assert.equal((await job({ ...headers, origin: 'http://localhost:5173' })).status, 403)
  assert.equal((await job({ 'content-type': 'application/pdf' })).status, 401)
  assert.equal((await job({ ...headers, 'content-type': 'text/plain' })).status, 415)
  assert.equal((await job({ ...headers, 'x-print-copies': '0' })).status, 400)
  assert.equal((await job(headers, 'not a PDF')).status, 400)
  assert.equal((await job(headers, 'a'.repeat(2 * 1024 * 1024 + 1))).status, 413)
  const response = await job({ ...headers, 'x-print-copies': '2' })
  assert.equal(response.status, 202)
  assert.deepEqual(await response.json(), { ok: true, id: seen[0].id, status: 'captured' })
  assert.equal(seen[0].copies, 2)
  assert.equal(seen[0].pdf.toString(), pdf)
  const failed = await job({ ...headers, 'x-print-copies': '3' })
  assert.equal(failed.status, 502)
  assert.deepEqual(await failed.json(), { ok: false, code: 'submission_unconfirmed' })
})

test('a client still uploading receives the reason of the rejection', async t => {
  const token = 'x'.repeat(32)
  const server = createBridge({ token, mode: 'capture', submit() {} })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => new Promise(resolve => server.close(resolve)))
  const size = 3 * 1024 * 1024
  const socket = connect({ port: server.address().port, host: '127.0.0.1', allowHalfOpen: true })
  let answer = ''
  socket.on('data', data => { answer += data })
  const closed = new Promise((resolve, reject) => socket.once('close', resolve).once('error', reject))
  socket.write(`POST /v1/jobs HTTP/1.1\r\nHost: 127.0.0.1:${server.address().port}\r\nAuthorization: Bearer ${token}\r\n` +
    `Content-Type: application/pdf\r\nContent-Length: ${size}\r\n\r\n`)
  for (let i = 0; i < 6; i++) {
    await new Promise(resolve => setTimeout(resolve, 20))
    socket.write(Buffer.alloc(size / 6))
  }
  socket.end()
  await closed
  assert.match(answer, /^HTTP\/1\.1 413 /)
  assert.match(answer, /pdf_too_large/)
})
