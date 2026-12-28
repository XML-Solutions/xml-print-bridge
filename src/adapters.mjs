import { execFile } from 'node:child_process'
import { mkdtemp, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join, resolve, win32 } from 'node:path'
import { promisify } from 'node:util'

const exec = promisify(execFile)

export function captureAdapter(directory) {
  if (!directory) throw new Error('Set XML_PRINT_CAPTURE_DIR to an existing private directory.')
  const base = resolve(directory)
  return ({ id, pdf }) => writeFile(join(base, id + '.pdf'), pdf, { flag: 'wx', mode: 0o600 })
}

function spool(binary, args, run = exec) {
  return async ({ pdf, copies }) => {
    const temp = await mkdtemp(join(tmpdir(), 'xml-print-'))
    try {
      const file = join(temp, 'job.pdf')
      await writeFile(file, pdf, { mode: 0o600 })
      await run(binary, [...args(copies), file], {
        timeout: 30_000, maxBuffer: 65_536, windowsHide: true, shell: false,
        env: Object.fromEntries(Object.entries(process.env).filter(([k]) => !k.toUpperCase().startsWith('XML_PRINT_')))
      })
    } finally {
      await rm(temp, { recursive: true, force: true }).catch(() => {})
    }
  }
}

export function cupsAdapter(printer, media = 'w283h142', orientation = '4') {
  if (!printer || !/^[A-Za-z0-9_.][A-Za-z0-9_.-]{0,126}$/.test(printer)) {
    throw new Error('Set XML_PRINT_PRINTER to a valid CUPS destination.')
  }
  if (!/^[a-zA-Z0-9_.-]{1,100}$/.test(media) || !['3','4','5','6'].includes(orientation)) {
    throw new Error('Invalid CUPS media or orientation.')
  }
  return spool('lp', copies => ['-d', printer, '-n', String(copies), '-o', 'media=' + media,
    '-o', 'orientation-requested=' + orientation])
}

// SumatraPDF turns wide pages 90 degrees when the driver is in portrait. Label drivers already use
// wide paper in portrait, so that turn prints half of the label sideways.
export function windowsAdapter(printer, binary, { rotate = false, run } = {}) {
  if (!printer?.trim() || /^\s*-|[\r\n"\0]/.test(printer)) throw new Error('Invalid Windows printer name.')
  if (!binary || !/^[a-z]:[\\/]/i.test(binary) || win32.basename(binary).toLowerCase() !== 'sumatrapdf.exe') {
    throw new Error('Set XML_PRINT_SUMATRA to the absolute local path to SumatraPDF.exe.')
  }
  return spool(binary, copies => ['-silent', '-print-to', printer, '-print-settings',
    'noscale,' + (rotate ? '' : 'disable-auto-rotation,') + copies + 'x'], run)
}
