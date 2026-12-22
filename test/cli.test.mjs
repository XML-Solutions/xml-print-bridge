import test from 'node:test'
import assert from 'node:assert/strict'
import { spawn } from 'node:child_process'
import { once } from 'node:events'
import { mkdtemp, readdir, readFile, rm } from 'node:fs/promises'
import { createServer } from 'node:net'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { randomBytes } from 'node:crypto'
import { fileURLToPath } from 'node:url'

test('CLI persists a capture receipt across process restarts', { timeout: 20000 }, async t => {
  const dir = await mkdtemp(join(tmpdir(), 'xml-cli-'))
  t.after(() => rm(dir, { recursive: true, force: true }))
  const socket = createServer()
  socket.listen(0, '127.0.0.1')
  await once(socket, 'listening')
  const port = socket.address().port
  await new Promise(resolve => socket.close(resolve))
  const token = randomBytes(32).toString('base64url')
  const body = '%PDF-1.4\nsynthetic\n%%EOF'
  const run = async () => {
    const cli = spawn(process.execPath, [fileURLToPath(new URL('../src/main.mjs', import.meta.url))], {
      env: { ...process.env, XML_PRINT_MODE: 'capture', XML_PRINT_PORT: String(port),
        XML_PRINT_CAPTURE_DIR: dir, XML_PRINT_STATE_DIR: join(dir, 'state'), XML_PRINT_TOKEN: token },
      stdio: ['ignore', 'pipe', 'inherit']
    })
    const done = once(cli, 'exit')
    try {
      await Promise.race([once(cli.stdout, 'data'), done.then(() => { throw new Error('Startup failed') })])
      const response = await fetch('http://127.0.0.1:' + port + '/v1/jobs', {
        method: 'POST', headers: { authorization: 'Bearer ' + token, 'content-type': 'application/pdf',
          'idempotency-key': 'cli-restart', 'x-capture-only': '1', connection: 'close' }, body
      })
      assert.equal(response.status, 202)
      const job = await response.json()
      assert.equal(job.status, 'captured')
      return job.id
    } finally {
      cli.kill()
      await done
    }
  }
  const id = await run()
  assert.equal(await run(), id)
  assert.deepEqual((await readdir(dir)).filter(name => name.endsWith('.pdf')), [id + '.pdf'])
  assert.equal(await readFile(join(dir, id + '.pdf'), 'utf8'), body)
})
