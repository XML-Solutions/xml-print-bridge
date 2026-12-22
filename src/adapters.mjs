import { execFile } from 'node:child_process'
import { mkdtemp, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'
import { promisify } from 'node:util'

const exec = promisify(execFile)

export function captureAdapter(directory) {
  if (!directory) throw new Error('Set XML_PRINT_CAPTURE_DIR to an existing private directory.')
  const base = resolve(directory)
  return ({ id, pdf }) => writeFile(join(base, id + '.pdf'), pdf, { flag: 'wx', mode: 0o600 })
}

export function cupsAdapter(printer) {
  if (!printer || !/^[A-Za-z0-9_.-]{1,127}$/.test(printer) || printer.startsWith('-')) {
    throw new Error('Set XML_PRINT_PRINTER to a valid CUPS destination.')
  }
  return async ({ pdf, copies }) => {
    const temp = await mkdtemp(join(tmpdir(), 'xml-print-'))
    try {
      const file = join(temp, 'job.pdf')
      await writeFile(file, pdf, { mode: 0o600 })
      await exec('lp', ['-d', printer, '-n', String(copies), '-o', 'media=w283h142',
        '-o', 'orientation-requested=4', file], { timeout: 15_000, maxBuffer: 65_536 })
    } finally {
      await rm(temp, { recursive: true, force: true }).catch(() => {})
    }
  }
}
