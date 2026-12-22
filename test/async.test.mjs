import { once } from 'node:events'
import assert from 'node:assert/strict'
import test from 'node:test'
import { createBridge } from '../src/server.mjs'

test('HTTP async queue supports cancellation and prevents capture-only output on print backends', async t => {
  const token = 'x'.repeat(32)
  const gate = Promise.withResolvers()
  const seen = []
  const server = createBridge({ token, mode: 'windows', async submit(job) {
    seen.push(job.id)
    await gate.promise
  } })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => {
    gate.resolve()
    server.close()
  })
  const base = 'http://127.0.0.1:' + server.address().port + '/v1/jobs'
  const headers = { authorization: 'Bearer ' + token, 'content-type': 'application/pdf', prefer: 'respond-async' }
  const send = extra => fetch(base, {
    method: 'POST', headers: { ...headers, ...extra }, body: '%PDF-synthetic'
  })
  assert.equal((await send({ 'x-capture-only': '1' })).status, 409)
  const first = await (await send({ 'idempotency-key': 'one' })).json()
  const second = await (await send({ 'idempotency-key': 'two' })).json()
  assert.equal(first.status, 'queued')
  assert.equal(second.status, 'queued')
  const cancel = id => fetch(base + '/' + id, { method: 'DELETE', headers })
  assert.equal((await cancel(first.id)).status, 409)
  assert.equal((await (await cancel(second.id)).json()).status, 'cancelled')
  gate.resolve()
  const duplicate = await (await send({ 'idempotency-key': 'two' })).json()
  assert.equal(duplicate.status, 'cancelled')
  assert.deepEqual(seen, [first.id])
})
