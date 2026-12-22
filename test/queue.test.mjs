import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtemp, rm } from 'node:fs/promises'
import { join } from 'node:path'
import { tmpdir } from 'node:os'
import { DatabaseSync } from 'node:sqlite'
import { openQueue } from '../src/queue.mjs'

const job = { owner: 'local', pdf: Buffer.from('%PDF-synthetic'), copies: 1, key: 'order-1' }
const options = { target: 'test', mode: 'capture' }

test('FIFO, backpressure, cancellation, scope and deduplication during submission', async t => {
  const release = Promise.withResolvers()
  const seen = []
  const queue = openQueue({ ...options, capacity: 3, async submit({ id }) {
    seen.push(id)
    await release.promise
  } })
  t.after(() => queue.close())
  const first = queue.enqueue(job)
  const second = queue.enqueue({ ...job, key: 'b' })
  const third = queue.enqueue({ ...job, key: 'c' })
  await new Promise(resolve => setImmediate(resolve))
  assert.deepEqual(seen, [first.id])
  assert.equal(queue.enqueue(job).status, 'submitting')
  assert.equal(queue.enqueue({ ...job, key: 'd' }).error, 'queue_full')
  assert.equal(queue.enqueue({ ...job, copies: 2 }).error, 'key_conflict')
  assert.equal(queue.enqueue({ ...job, pdf: Buffer.from('different') }).error, 'key_conflict')
  assert.equal(queue.cancel('local', first.id), false)
  assert.equal(queue.cancel('other', second.id), false)
  assert.equal(queue.cancel('local', second.id), true)
  assert.equal(queue.get('local', second.id).status, 'cancelled')
  assert.equal(queue.get('other', first.id), undefined)
  release.resolve()
  assert.equal(await queue.wait('local', third.id), 'captured')
  assert.deepEqual(seen, [first.id, third.id])
  assert.equal(queue.enqueue(job).id, first.id)
})

test('restart resumes queued work only, checks destination, clears PDF and retains receipt', async t => {
  const dir = await mkdtemp(join(tmpdir(), 'xml-state-'))
  t.after(() => rm(dir, { recursive: true, force: true }))
  const seen = []
  const config = { ...options, file: join(dir, 'queue.sqlite'), submit: ({ id }) => seen.push(id) }
  const original = openQueue(config)
  const first = original.enqueue(job)
  const second = original.enqueue({ ...job, key: 'b' })
  assert.throws(() => openQueue(config), /locked|busy/i)
  await original.close()
  const db = new DatabaseSync(config.file)
  db.prepare("UPDATE jobs SET status='submitting' WHERE id=?").run(first.id)
  db.close()
  assert.throws(() => openQueue({ ...config, target: 'other' }), /destination/)
  const resumed = openQueue(config)
  assert.equal(resumed.enqueue(job).status, 'unconfirmed')
  assert.equal(await resumed.wait('local', second.id), 'captured')
  assert.deepEqual(seen, [second.id])
  await resumed.close()
  const check = new DatabaseSync(config.file)
  assert.equal(check.prepare('SELECT COUNT(pdf) AS n FROM jobs').get().n, 0)
  check.close()
})
