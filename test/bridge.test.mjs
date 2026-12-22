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
