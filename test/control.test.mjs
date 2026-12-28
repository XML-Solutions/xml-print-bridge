import test from 'node:test'
import assert from 'node:assert/strict'
import { once } from 'node:events'
import { createBridge } from '../src/server.mjs'
import { createPairing } from '../src/pairing.mjs'

const token = 'x'.repeat(40)
const operator = 'o'.repeat(40)
const origin = 'https://app.example.org'

test('operator holds, inspects, cancels and purges the queue of every origin', { timeout: 10000 }, async t => {
  const printed = []
  let code
  const pairing = createPairing(origin, value => { code = value })
  const server = createBridge({ token, mode: 'windows', file: ':memory:', held: true, pairing, operator,
    submit: async ({ id }) => { printed.push(id) } })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => server.close())
  const url = 'http://127.0.0.1:' + server.address().port
  pairing.issue()
  const session = (await (await fetch(url + '/v1/pair', { method: 'POST', headers: { origin, 'x-pairing-code': code } })).json()).token
  const local = { authorization: 'Bearer ' + token, connection: 'close' }
  const admin = { authorization: 'Bearer ' + operator, connection: 'close' }
  const web = { origin, authorization: 'Bearer ' + session, connection: 'close' }
  const send = async (headers, key) => (await fetch(url + '/v1/jobs', { method: 'POST', body: '%PDF-1.4 ' + key,
    headers: { ...headers, 'content-type': 'application/pdf', 'idempotency-key': key } })).json()

  const [first, second, third] = [await send(web, 'a'), await send(local, 'b'), await send(web, 'c')]
  assert.equal(second.status, 'queued')
  assert.equal((await (await fetch(url + '/health', { headers: { origin } })).json()).held, true)
  const list = await (await fetch(url + '/v1/queue', { headers: admin })).json()
  assert.deepEqual([list.held, list.jobs.map(j => j.owner)], [true, [origin, 'local', origin]])

  const pdf = id => fetch(url + '/v1/queue/' + id + '/pdf', { headers: admin })
  assert.equal(await (await pdf(first.id)).text(), '%PDF-1.4 a')
  for (const headers of [web, local, { ...admin, origin }]) {
    for (const [path, method] of [['', 'GET'], ['', 'DELETE'], ['/' + first.id, 'DELETE'], ['/' + first.id + '/pdf', 'GET']]) {
      assert.equal((await fetch(url + '/v1/queue' + path, { method, headers })).status, 401)
    }
  }
  assert.equal((await fetch(url + '/v1/jobs/' + first.id, { headers: admin })).status, 401)

  const cancel = await fetch(url + '/v1/queue/' + first.id, { method: 'DELETE', headers: admin })
  assert.equal((await cancel.json()).status, 'cancelled')
  server.queue.resume()
  while (printed.length < 2) await new Promise(resolve => setTimeout(resolve, 5))
  assert.deepEqual(printed, [second.id, third.id])
  assert.equal(await (await pdf(third.id)).text(), '%PDF-1.4 c')

  server.queue.hold()
  await send(web, 'd')
  await send(local, 'e')
  assert.equal((await (await fetch(url + '/v1/queue', { method: 'DELETE', headers: admin })).json()).cancelled, 2)
  server.queue.resume()
  assert.equal((await send(local, 'f')).status, 'spooled')
  assert.equal(printed.length, 3)
})

test('holding releases a waiting local request without losing its job', { timeout: 10000 }, async t => {
  let finish
  const server = createBridge({ token, mode: 'windows', file: ':memory:', submit: () => new Promise(resolve => { finish = resolve }) })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  t.after(() => server.close())
  const send = () => fetch('http://127.0.0.1:' + server.address().port + '/v1/jobs', { method: 'POST', body: '%PDF-1.4',
    headers: { authorization: 'Bearer ' + token, 'content-type': 'application/pdf', connection: 'close' } }).then(r => r.json())
  const active = send()
  while (!finish) await new Promise(resolve => setTimeout(resolve, 5))
  const waiting = send()
  while (server.queue.recent().length < 2) await new Promise(resolve => setTimeout(resolve, 5))
  server.queue.hold()
  assert.equal((await waiting).status, 'queued')
  finish()
  assert.equal((await active).status, 'spooled')
  assert.equal(server.queue.recent()[0].status, 'queued')
})
