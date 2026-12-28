import test from 'node:test'
import assert from 'node:assert/strict'
import { once } from 'node:events'
import { mkdtemp, readFile, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { webcrypto } from 'node:crypto'
import { challengeText, openDevices } from '../src/devices.mjs'
import { createPairing } from '../src/pairing.mjs'
import { createBridge } from '../src/server.mjs'

const origin = 'https://print.example'
const algorithm = { name: 'ECDSA', namedCurve: 'P-256', hash: 'SHA-256' }
const text = bytes => Buffer.from(bytes).toString('base64url')

async function browser() {
  const keys = await webcrypto.subtle.generateKey(algorithm, false, ['sign', 'verify'])
  return {
    key: text(await webcrypto.subtle.exportKey('spki', keys.publicKey)),
    sign: async (challenge, from = origin) =>
      text(await webcrypto.subtle.sign(algorithm, keys.privateKey, Buffer.from(challengeText(from, challenge))))
  }
}

test('a remembered browser resumes after a restart and loses access when forgotten', async t => {
  const dir = await mkdtemp(join(tmpdir(), 'xml-devices-'))
  t.after(() => rm(dir, { recursive: true, force: true }))
  const file = join(dir, 'browsers.json')
  let code
  async function start(from = origin) {
    const pairing = createPairing(from, value => { code = value }, Date.now, openDevices({ file }))
    const server = createBridge({ token: 't'.repeat(40), pairing, mode: 'capture', submit() {} })
    server.listen(0, '127.0.0.1')
    await once(server, 'listening')
    const post = async (path, headers, method = 'POST') => {
      const response = await fetch('http://127.0.0.1:' + server.address().port + path, { method, headers: { origin: from, ...headers } })
      return { status: response.status, ...await response.json() }
    }
    return { pairing, post, stop: () => new Promise(resolve => { server.close(resolve); server.closeAllConnections() }) }
  }
  const me = await browser()
  let bridge = await start()
  bridge.pairing.issue()
  assert.equal((await bridge.post('/v1/pair', { 'x-pairing-code': code, 'x-device-key': 'bad' })).code, 'invalid_device_key')
  const { device } = await bridge.post('/v1/pair', { 'x-pairing-code': code, 'x-device-key': me.key })
  assert.ok(device)
  await bridge.stop()
  assert.ok(!(await readFile(file, 'utf8')).includes('"d"'))

  bridge = await start()
  const id = { 'x-device-id': device }
  const ask = async () => (await bridge.post('/v1/session', id)).challenge
  const challenge = await ask()
  const signed = { ...id, 'x-device-challenge': challenge, 'x-device-signature': await me.sign(challenge) }
  const session = await bridge.post('/v1/session', signed)
  assert.equal(session.status, 200)
  assert.equal((await bridge.post('/v1/session', signed)).code, 'device_denied')
  const second = await ask()
  const stranger = await browser()
  assert.equal((await bridge.post('/v1/session', { ...id, 'x-device-challenge': second, 'x-device-signature': await stranger.sign(second) })).code, 'device_denied')
  const third = await ask()
  assert.equal((await bridge.post('/v1/session', { ...id, 'x-device-challenge': third, 'x-device-signature': await me.sign(third, 'https://other.example') })).code, 'device_denied')
  const fourth = await ask()
  const tab = await bridge.post('/v1/session', { ...id, 'x-device-challenge': fourth, 'x-device-signature': await me.sign(fourth) })
  for (const { token } of [session, tab]) assert.ok(bridge.pairing.accepts('Bearer ' + token))
  await bridge.stop()

  bridge = await start('https://other.example')
  assert.equal((await bridge.post('/v1/session', id)).code, 'device_unknown')
  await bridge.stop()

  bridge = await start()
  const fifth = await ask()
  const { token } = await bridge.post('/v1/session', { ...id, 'x-device-challenge': fifth, 'x-device-signature': await me.sign(fifth) })
  const authorization = 'Bearer ' + token
  assert.equal((await bridge.post('/v1/session', { authorization }, 'DELETE')).status, 200)
  assert.ok(!bridge.pairing.accepts(authorization))
  assert.equal((await bridge.post('/v1/session', id)).code, 'device_unknown')
  await bridge.stop()
})

test('remembered browsers expire without use, are limited and can be cleared at once', async () => {
  let now = 0
  const { key, sign } = await browser()
  const devices = openDevices({ now: () => now })
  const id = devices.add(origin, key)
  const late = devices.challenge(origin, id)
  now += 60_000
  assert.equal(devices.verify(origin, id, late, await sign(late)), false)
  now = 179 * 86_400_000
  const challenge = devices.challenge(origin, id)
  assert.equal(devices.verify(origin, id, challenge, await sign(challenge)), true)
  now += 179 * 86_400_000
  assert.equal(devices.count(origin), 1)
  now += 86_400_000
  assert.equal(devices.challenge(origin, id), null)
  for (let i = 0; i < 25; i++) { now++; devices.add(origin, key) }
  assert.equal(devices.count(origin), 20)
  assert.equal(devices.remove(origin), true)
  assert.equal(devices.count(origin), 0)
})
