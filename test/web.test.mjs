import test from 'node:test'
import assert from 'node:assert/strict'
import { once } from 'node:events'
import { createPairing } from '../src/pairing.mjs'
import { createBridge } from '../src/server.mjs'

const origin = 'https://print.example'
const token = 't'.repeat(40)

test('exact origins, five attempts, pairing expiry, revocation and session lifetime', () => {
  for (const bad of ['null', '*', 'https://example.org/path', 'http://example.org', 'https://user@print.example']) {
    assert.throws(() => createPairing(bad, () => {}))
  }
  let code
  let now = 0
  const pairing = createPairing(origin, value => { code = value }, () => now)
  pairing.issue()
  for (let i = 0; i < 5; i++) assert.equal(pairing.exchange('wrong'), null)
  assert.equal(pairing.exchange(code), null)
  pairing.issue()
  now += 120_000
  assert.equal(pairing.exchange(code), null)
  pairing.issue()
  const first = pairing.exchange(code)
  assert.ok(pairing.accepts('Bearer ' + first.token))
  pairing.issue()
  assert.ok(!pairing.accepts('Bearer ' + first.token))
  const second = pairing.exchange(code)
  now = second.expires
  assert.ok(!pairing.accepts('Bearer ' + second.token))
})

test('web pairing, CORS, credential separation, job history and key conflicts', async t => {
  let code
  const pairing = createPairing(origin, value => { code = value })
  pairing.issue()
  const seen = []
  const server = createBridge({ token, pairing, mode: 'capture', submit: job => seen.push(job) })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => new Promise(resolve => server.close(resolve)))
  const url = 'http://127.0.0.1:' + server.address().port
  const pair = from => fetch(url + '/v1/pair', { method: 'POST', headers: { origin: from, 'X-Pairing-Code': code } })
  const denied = await pair('https://print.example.invalid')
  assert.equal(denied.status, 403)
  assert.equal(denied.headers.get('access-control-allow-origin'), null)
  const options = await fetch(url + '/v1/jobs', { method: 'OPTIONS', headers: { origin } })
  assert.equal(options.status, 204)
  assert.equal(options.headers.get('access-control-allow-origin'), origin)
  const session = await (await pair(origin)).json()
  assert.ok(session.token && session.token !== token)
  assert.equal((await pair(origin)).status, 401)
  const headers = { origin, authorization: 'Bearer ' + session.token, 'content-type': 'application/pdf' }
  const send = extra => fetch(url + '/v1/jobs', { method: 'POST', headers: { ...headers, ...extra }, body: '%PDF-1.4' })
  assert.equal((await send({ authorization: 'Bearer ' + token })).status, 401)
  assert.equal((await send()).status, 400)
  const key = { 'idempotency-key': 'item-1' }
  const queued = await (await send(key)).json()
  assert.equal(queued.status, 'queued')
  assert.equal((await (await send(key)).json()).id, queued.id)
  assert.equal((await send({ ...key, 'x-print-copies': '2' })).status, 409)
  const receipt = url + '/v1/jobs/' + queued.id
  assert.equal((await fetch(receipt, { headers: { authorization: 'Bearer ' + token } })).status, 404)
  assert.equal((await fetch(receipt, { headers: { authorization: headers.authorization } })).status, 401)
  assert.equal((await (await fetch(receipt, { headers })).json()).status, 'captured')
  assert.equal((await fetch(receipt, { headers, method: 'DELETE' })).status, 409)
  assert.equal(seen.length, 1)
  pairing.issue()
  assert.equal((await send(key)).status, 401)
})
