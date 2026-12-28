import { DatabaseSync } from 'node:sqlite'
import { createHash, randomUUID } from 'node:crypto'

const day = 86_400_000
const fields = 'id, status, copies, created, updated'
const pending = "status IN ('queued','submitting')"

// One exclusive connection per queue. Mark the handoff before touching a spooler.
// After a crash the device may have accepted the job, so never replay that handoff.
export function openQueue({ file = ':memory:', target, mode, submit, capacity = 100, held = false }) {
  const db = new DatabaseSync(file)
  try {
    db.exec(`
      PRAGMA locking_mode=EXCLUSIVE;
      PRAGMA synchronous=FULL;
      PRAGMA secure_delete=ON;
      BEGIN EXCLUSIVE;
      CREATE TABLE IF NOT EXISTS jobs (
        seq INTEGER PRIMARY KEY, id TEXT UNIQUE NOT NULL,
        owner TEXT NOT NULL, request_key TEXT, digest TEXT NOT NULL, target TEXT NOT NULL,
        status TEXT NOT NULL, pdf BLOB, copies INTEGER NOT NULL,
        created INTEGER NOT NULL, updated INTEGER NOT NULL,
        UNIQUE(owner,request_key)
      );
      CREATE INDEX IF NOT EXISTS by_status ON jobs(status,seq);
      CREATE INDEX IF NOT EXISTS by_age ON jobs(updated);
    `)
    if (db.prepare(`SELECT 1 FROM jobs WHERE ${pending} AND target != ? LIMIT 1`).get(target)) {
      throw Object.assign(new Error('Pending jobs belong to a different destination. Restore the original configuration.'),
        { code: 'destination_pending' })
    }
    db.prepare("UPDATE jobs SET status='unconfirmed',pdf=NULL,updated=? WHERE status='submitting'").run(Date.now())
    db.exec('COMMIT')
  } catch (error) {
    db.close()
    throw error
  }

  let stopped = false
  let worker
  const waiters = new Map()
  const read = db.prepare(`SELECT ${fields} FROM jobs WHERE owner=? AND id=?`)
  const latest = db.prepare(`SELECT ${fields}, owner FROM jobs WHERE ${pending}
    OR seq IN (SELECT seq FROM jobs ORDER BY seq DESC LIMIT 20) ORDER BY seq DESC`)
  const any = db.prepare(`SELECT ${fields}, owner FROM jobs WHERE id=?`)
  const queued = db.prepare("SELECT id FROM jobs WHERE status='queued'")
  const stored = db.prepare('SELECT pdf FROM jobs WHERE id=?')
  // Recent documents for the local preview. Memory only: the database drops each PDF when its job ends.
  const documents = new Map()
  const next = db.prepare("SELECT id,pdf,copies FROM jobs WHERE status='queued' ORDER BY seq LIMIT 1")
  const claim = db.prepare("UPDATE jobs SET status='submitting',updated=? WHERE id=?")
  const finish = db.prepare('UPDATE jobs SET status=?,pdf=NULL,updated=? WHERE id=?')
  const prune = db.prepare(`DELETE FROM jobs WHERE updated < ? AND NOT (${pending})`)
  prune.run(Date.now() - day)
  const expiry = setInterval(() => prune.run(Date.now() - day), 3_600_000)
  expiry.unref()

  function release(id, status) {
    for (const resolve of waiters.get(id) ?? []) resolve(status)
    waiters.delete(id)
  }

  function settle(id, status) {
    finish.run(status, Date.now(), id)
    release(id, status)
  }

  async function drain() {
    while (!stopped && !held) {
      const job = next.get()
      if (!job) return
      claim.run(Date.now(), job.id)
      let status = mode === 'capture' ? 'captured' : 'spooled'
      try {
        await submit({ ...job, pdf: Buffer.from(job.pdf) })
      } catch {
        status = 'unconfirmed'
      }
      settle(job.id, status)
    }
  }

  function wake() {
    if (worker || stopped || held) return
    worker = new Promise(resolve => setImmediate(resolve)).then(drain).catch(() => {
      stopped = true
      console.error('Queue storage failure. Stop the service and inspect local storage.')
      for (const group of waiters.values()) for (const resolve of group) resolve('unconfirmed')
      waiters.clear()
    }).finally(() => {
      worker = undefined
      if (!stopped && !held && next.get()) wake()
    })
  }

  wake()
  return {
    get healthy() { return !stopped },
    get(owner, id) { return read.get(owner, id) },
    get held() { return held },
    find(id) { return any.get(id) },
    recent() { return latest.all() },
    document(id) {
      const pdf = documents.get(id) ?? stored.get(id)?.pdf
      return pdf ? Buffer.from(pdf) : undefined
    },
    // Keeps accepting jobs without printing. Synchronous callers learn their job is still queued.
    hold() {
      held = true
      for (const { id } of queued.all()) release(id, 'queued')
    },
    resume() {
      held = false
      wake()
    },
    purge() {
      const ids = queued.all()
      for (const { id } of ids) settle(id, 'cancelled')
      return ids.length
    },
    enqueue({ owner, key = null, pdf, copies }) {
      const now = Date.now()
      prune.run(now - day)
      const digest = createHash('sha256').update(String(copies)).update(pdf).digest('hex')
      if (key !== null) {
        const prior = db.prepare('SELECT id,digest,target FROM jobs WHERE owner=? AND request_key=?').get(owner, key)
        if (prior) return prior.digest === digest && prior.target === target
          ? read.get(owner, prior.id) : { error: 'key_conflict' }
      }
      if (stopped || db.prepare(`SELECT count(*) AS n FROM jobs WHERE ${pending}`).get().n >= capacity) {
        return { error: 'queue_full' }
      }
      const id = randomUUID()
      db.prepare(`INSERT INTO jobs(id,owner,request_key,digest,target,status,pdf,copies,created,updated)
        VALUES(?,?,?,?,?,'queued',?,?,?,?)`).run(id, owner, key, digest, target, pdf, copies, now, now)
      documents.set(id, pdf)
      if (documents.size > 20) documents.delete(documents.keys().next().value)
      wake()
      return read.get(owner, id)
    },
    cancel(owner, id) {
      const job = read.get(owner, id)
      if (job?.status !== 'queued') return false
      settle(id, 'cancelled')
      return true
    },
    wait(owner, id) {
      const { status } = read.get(owner, id)
      if ((status === 'queued' && held) || (status !== 'queued' && status !== 'submitting')) return Promise.resolve(status)
      return new Promise(resolve => {
        if (!waiters.has(id)) waiters.set(id, [])
        waiters.get(id).push(resolve)
      })
    },
    async close() {
      stopped = true
      clearInterval(expiry)
      await worker
      db.close()
    }
  }
}
