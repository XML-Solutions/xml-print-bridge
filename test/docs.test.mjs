import assert from 'node:assert/strict'
import { existsSync, readFileSync, readdirSync } from 'node:fs'
import { dirname, join } from 'node:path'
import test from 'node:test'
import { fileURLToPath } from 'node:url'

const root = join(dirname(fileURLToPath(import.meta.url)), '..')
const read = file => readFileSync(join(root, file), 'utf8')
const source = readdirSync(join(root, 'src')).map(file => read('src/' + file)).join('\n')

test('every setting and error code is documented', () => {
  const settings = new Set(source.match(/XML_PRINT_[A-Z]+(?:_[A-Z]+)*/g))
  for (const name of settings) assert.ok(read('docs/configuration.md').includes('`' + name + '`'), name)
  const codes = new Set([...read('src/server.mjs').matchAll(/fail\(\d+, '(\w+)'\)/g)].map(match => match[1]))
  for (const code of [...codes, 'key_conflict', 'queue_full']) {
    assert.ok(read('docs/api.md').includes('`' + code + '`'), code)
  }
})

test('relative links in the documentation exist', () => {
  for (const file of ['README.md', 'CONTRIBUTING.md', 'SECURITY.md', ...readdirSync(join(root, 'docs')).filter(f => f.endsWith('.md')).map(f => 'docs/' + f)]) {
    for (const [, link] of read(file).matchAll(/\]\((?!https?:|#)([^)#]+)[^)]*\)/g)) {
      assert.ok(existsSync(join(root, dirname(file), link)), file + ' -> ' + link)
    }
  }
})
