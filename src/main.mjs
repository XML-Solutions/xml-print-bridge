#!/usr/bin/env node
import { accessSync, constants, mkdirSync, statSync } from 'node:fs'
import { homedir } from 'node:os'
import { join, resolve } from 'node:path'
import { createBridge } from './server.mjs'
import { createPairing } from './pairing.mjs'
import { openDevices } from './devices.mjs'
import { manage } from './managed.mjs'
import { captureAdapter, cupsAdapter, windowsAdapter } from './adapters.mjs'

const env = process.env
const mode = env.XML_PRINT_MODE ?? 'capture'
const port = Number(env.XML_PRINT_PORT ?? '17892')
if (!Number.isSafeInteger(port) || port < 1 || port > 65535) throw new Error('Invalid XML_PRINT_PORT.')
if (process.platform !== 'win32') process.umask(0o077)

function checkDirectory(dir) {
  const info = statSync(dir)
  if (!info.isDirectory() || (process.platform !== 'win32' && (info.uid !== process.getuid() || (info.mode & 0o077)))) {
    throw new Error('Use a private directory owned by this user (chmod 700).')
  }
  accessSync(dir, constants.W_OK)
}

function destination() {
  const printer = env.XML_PRINT_PRINTER
  if (mode === 'capture') {
    const submit = captureAdapter(env.XML_PRINT_CAPTURE_DIR)
    checkDirectory(env.XML_PRINT_CAPTURE_DIR)
    return { submit, target: JSON.stringify([mode, resolve(env.XML_PRINT_CAPTURE_DIR)]) }
  }
  if (mode === 'cups') {
    const media = env.XML_PRINT_MEDIA ?? 'w283h142'
    const orientation = env.XML_PRINT_ORIENTATION ?? '4'
    return { submit: cupsAdapter(printer, media, orientation), target: JSON.stringify([mode, printer, media, orientation]) }
  }
  if (mode === 'windows') {
    if (process.platform !== 'win32') throw new Error('Windows mode requires Windows.')
    const submit = windowsAdapter(printer, env.XML_PRINT_SUMATRA, { rotate: env.XML_PRINT_ROTATE === '1' })
    accessSync(env.XML_PRINT_SUMATRA, constants.X_OK)
    return { submit, target: JSON.stringify([mode, printer]) }
  }
  throw new Error('XML_PRINT_MODE must be capture, cups or windows.')
}

const adapter = destination()
const state = resolve(env.XML_PRINT_STATE_DIR ?? join(homedir(), '.xml-print-bridge', String(port)))
mkdirSync(state, { recursive: true, mode: 0o700 })
checkDirectory(state)

const args = process.argv.slice(2)
let pairing
const devices = openDevices({ file: join(state, 'browsers.json'), onChange: () => managed?.devices(pairing.remembered()) })
const managed = args.length === 1 && args[0] === '--managed' ? manage() : undefined
if (managed) {
  if (env.XML_PRINT_ORIGIN) pairing = createPairing(env.XML_PRINT_ORIGIN, managed.code, Date.now, devices)
} else if (args.length) {
  if (args.length !== 2 || args[0] !== '--pair' || !process.stderr.isTTY || !process.stdin.isTTY) {
    throw new Error('Run --pair https://your-app.example in an interactive terminal.')
  }
  pairing = createPairing(args[1], code => {
    console.error('Only enter this code at ' + pairing.origin + ' (2 minutes): ' + code)
  }, Date.now, devices)
}
const server = createBridge({ token: env.XML_PRINT_TOKEN, mode, pairing, held: env.XML_PRINT_HOLD === '1',
  operator: env.XML_PRINT_OPERATOR_TOKEN,
  file: join(state, 'queue.sqlite'), ...adapter })
managed?.attach(server, pairing)
server.listen(port, '127.0.0.1', () => {
  if (managed) {
    managed.ready(port, mode)
    if (pairing?.remembered()) managed.devices(pairing.remembered())
    return
  }
  console.log('XML Print Bridge: http://127.0.0.1:' + port + ' (' + mode + ')')
  if (pairing) {
    console.error('Remembered browsers: ' + pairing.remembered() + '. Type forget and Enter to remove them.')
    console.error('Press Enter to end the current sessions and issue a fresh code. Ctrl+C stops the bridge.')
    process.stdin.on('data', data => {
      if (data.toString().trim() === 'forget') {
        pairing.forget()
        console.error('Every browser needs a code again.')
      } else pairing.issue()
    })
    pairing.issue()
  }
})
