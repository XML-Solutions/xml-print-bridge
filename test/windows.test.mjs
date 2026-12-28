import test from 'node:test'
import assert from 'node:assert/strict'
import { readFile, stat } from 'node:fs/promises'
import { windowsAdapter } from '../src/adapters.mjs'

const binary = 'C:\\Program Files\\SumatraPDF\\SumatraPDF.exe'
const pdf = Buffer.from('%PDF-1.4\nsynthetic')

test('Windows print helper uses exact arguments, hides secrets and cleans files on both outcomes', async () => {
  assert.throws(() => windowsAdapter('-bad', binary))
  assert.throws(() => windowsAdapter('Label', 'SumatraPDF.exe'))
  for (const [fail, rotate] of [[false, false], [true, false], [false, true]]) {
    let file
    const submit = windowsAdapter('Lab & Test', binary, { rotate, run: async (exe, args, options) => {
      assert.equal(exe, binary)
      file = args.at(-1)
      assert.deepEqual(args.slice(0,-1), ['-silent','-print-to','Lab & Test','-print-settings',rotate ? 'noscale,3x' : 'noscale,disable-auto-rotation,3x'])
      assert.equal(options.shell, false)
      assert.equal(options.env.XML_PRINT_TOKEN, undefined)
      assert.deepEqual(await readFile(file), pdf)
      if (fail) throw new Error('helper failed')
    } })
    const result = submit({ pdf, copies: 3 })
    if (fail) await assert.rejects(result, /helper failed/)
    else await result
    await assert.rejects(stat(file), { code: 'ENOENT' })
  }
})
