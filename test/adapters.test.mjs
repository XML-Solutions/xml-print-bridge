import test from 'node:test'
import assert from 'node:assert/strict'
import { mkdtemp, readFile, rm, stat, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { captureAdapter, cupsAdapter } from '../src/adapters.mjs'

test('capture writes exact bytes privately and does not overwrite a job', async t => {
  const dir = await mkdtemp(join(tmpdir(), 'xml-capture-test-'))
  t.after(() => rm(dir, { recursive: true, force: true }))
  const submit = captureAdapter(dir)
  const job = { id: 'fake-id', pdf: Buffer.from('%PDF-1.4\nfake\n%%EOF'), copies: 3 }
  await submit(job)
  const out = join(dir, 'fake-id.pdf')
  assert.deepEqual(await readFile(out), job.pdf)
  if (process.platform !== 'win32') assert.equal((await stat(out)).mode & 0o077, 0)
  await assert.rejects(submit(job), { code: 'EEXIST' })
})

test('CUPS adapter passes a PDF and copies to a simulated spooler', { skip: process.platform !== 'linux' }, async t => {
  const dir = await mkdtemp(join(tmpdir(), 'xml-cups-test-'))
  const previousPath = process.env.PATH
  t.after(async () => {
    if (previousPath === undefined) delete process.env.PATH
    else process.env.PATH = previousPath
    await rm(dir, { recursive: true, force: true })
  })
  const receipt = join(dir, 'receipt.json')
  await writeFile(join(dir, 'lp'), '#!' + process.execPath + '\n' +
    'const fs=require("node:fs"); const args=process.argv.slice(2);' +
    'fs.writeFileSync(' + JSON.stringify(receipt) + ', JSON.stringify({args,pdf:fs.readFileSync(args.at(-1),"utf8")}));',
    { mode: 0o700 })
  process.env.PATH = dir
  assert.throws(() => cupsAdapter('--bad'))
  const submit = cupsAdapter('GoDEX_Test')
  await submit({ pdf: Buffer.from('%PDF-1.4\nfake\n%%EOF'), copies: 2 })
  const got = JSON.parse(await readFile(receipt, 'utf8'))
  assert.deepEqual(got.args.slice(0, -1), ['-d', 'GoDEX_Test', '-n', '2', '-o', 'media=w283h142', '-o', 'orientation-requested=4'])
  assert.equal(got.pdf, '%PDF-1.4\nfake\n%%EOF')
  await assert.rejects(stat(got.args.at(-1)), { code: 'ENOENT' })
})
