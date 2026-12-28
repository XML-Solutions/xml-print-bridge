import test from 'node:test'
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { createInterface } from 'node:readline'
import { mkdtemp, readdir, rm } from 'node:fs/promises'
import { createServer } from 'node:net'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { randomBytes } from 'node:crypto'
import { fileURLToPath } from 'node:url'

const main = fileURLToPath(new URL('../src/main.mjs', import.meta.url))
const origin = 'https://app.example.org'

async function setup(t) {
  const dir = await mkdtemp(join(tmpdir(), 'xml-managed-'))
  t.after(() => rm(dir, { recursive: true, force: true }))
  const socket = createServer()
  socket.listen(0, '127.0.0.1')
  await once(socket, 'listening')
  const token = randomBytes(32).toString('base64url')
  const port = socket.address().port
  const start = (extra = {}) => {
    const child = spawn(process.execPath, [main, '--managed'], {
      env: { ...process.env, XML_PRINT_MODE: 'capture', XML_PRINT_PORT: String(port), XML_PRINT_CAPTURE_DIR: dir,
        XML_PRINT_STATE_DIR: join(dir, 'state'), XML_PRINT_TOKEN: token, ...extra },
      stdio: ['pipe', 'pipe', 'inherit']
    })
    t.after(() => child.kill())
    const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]()
    return { child, exit: once(child, 'exit'), next: async () => JSON.parse((await lines.next()).value) }
  }
  return { dir, port, token, socket, start, url: 'http://127.0.0.1:' + port }
}

test('managed bridge pairs on request, lists jobs for the operator only and quits cleanly', { timeout: 20000 }, async t => {
  const { dir, port, token, socket, start, url } = await setup(t)
  await new Promise(resolve => socket.close(resolve))
  const operator = randomBytes(32).toString('base64url')
  const { child, exit, next } = start({ XML_PRINT_ORIGIN: origin, XML_PRINT_OPERATOR_TOKEN: operator })
  assert.deepEqual(await next(), { event: 'ready', port, mode: 'capture' })
  child.stdin.write('pair\n')
  const { event, code } = await next()
  assert.equal(event, 'code')
  const paired = await fetch(url + '/v1/pair', { method: 'POST', headers: { origin, 'x-pairing-code': code } })
  const session = (await paired.json()).token
  const job = await fetch(url + '/v1/jobs', { method: 'POST', body: '%PDF-1.4\nsynthetic', headers: {
    authorization: 'Bearer ' + token, 'content-type': 'application/pdf' } })
  const { id } = await job.json()
  const { jobs } = await (await fetch(url + '/v1/queue', { headers: { authorization: 'Bearer ' + operator } })).json()
  assert.deepEqual(jobs.map(j => [j.id, j.owner, j.status]), [[id, 'local', 'captured']])
  assert.equal(jobs[0].pdf, undefined)
  assert.equal((await fetch(url + '/v1/queue')).status, 401)
  assert.equal((await fetch(url + '/v1/queue', { headers: { origin, authorization: 'Bearer ' + session } })).status, 401)
  child.stdin.write('quit\n')
  assert.deepEqual(await exit, [0, null])
  assert.ok((await readdir(dir)).includes(id + '.pdf'))
})

test('managed bridge reports a busy port and stops with its supervisor', { timeout: 20000 }, async t => {
  const { socket, start } = await setup(t)
  const busy = start()
  assert.equal((await busy.next()).code, 'EADDRINUSE')
  assert.equal((await busy.exit)[0], 1)
  await new Promise(resolve => socket.close(resolve))
  const orphan = start()
  await orphan.next()
  orphan.child.stdin.write('pair\n')
  assert.equal((await orphan.next()).event, 'pairing_disabled')
  orphan.child.stdin.end()
  assert.deepEqual(await orphan.exit, [0, null])
})

test('managed bridge names a destination change with pending work', { timeout: 20000 }, async t => {
  const { dir, socket, start } = await setup(t)
  await new Promise(resolve => socket.close(resolve))
  const first = start()
  await first.next()
  first.child.stdin.end()
  await first.exit
  const { DatabaseSync } = await import('node:sqlite')
  const db = new DatabaseSync(join(dir, 'state', 'queue.sqlite'))
  db.exec("INSERT INTO jobs(id,owner,digest,target,status,copies,created,updated) VALUES('a','local','d','other','queued',1,0,0)")
  db.close()
  assert.equal((await start().next()).code, 'destination_pending')
})
