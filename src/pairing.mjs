import { randomBytes, timingSafeEqual } from 'node:crypto'
import { openDevices } from './devices.mjs'

const SESSION = 8 * 3_600_000
const MAX_SESSIONS = 32

export function matches(value, expected) {
  const a = Buffer.from(value ?? '')
  const b = Buffer.from(expected)
  return a.length === b.length && timingSafeEqual(a, b)
}

export function createPairing(origin, showCode, now = Date.now, devices = openDevices({ now })) {
  const url = new URL(origin)
  if (url.origin !== origin || !(url.protocol === 'https:' ||
    (url.protocol === 'http:' && ['localhost', '127.0.0.1'].includes(url.hostname)))) {
    throw new Error('Use one exact HTTPS origin or local development origin without a trailing slash.')
  }
  let code, deadline, attempts
  // Token to { expires, device }. Several tabs of a remembered browser have a session each.
  const sessions = new Map()
  function issue() {
    sessions.clear()
    code = randomBytes(9).toString('base64url')
    deadline = now() + 120_000
    attempts = 5
    showCode(code)
  }
  function open(device) {
    for (const [token, session] of sessions) if (now() >= session.expires) sessions.delete(token)
    if (sessions.size >= MAX_SESSIONS) sessions.delete(sessions.keys().next().value)
    const token = randomBytes(32).toString('base64url')
    const expires = now() + SESSION
    sessions.set(token, { expires, device })
    return { token, expires }
  }
  const find = header => {
    const session = header?.startsWith('Bearer ') ? sessions.get(header.slice(7)) : undefined
    return session && now() < session.expires ? session : undefined
  }
  function forget(id) {
    for (const [token, { device }] of sessions) if (id === undefined || device === id) sessions.delete(token)
    return devices.remove(origin, id)
  }
  return {
    origin,
    issue,
    forget,
    validKey: devices.valid,
    remembered: () => devices.count(origin),
    exchange(value, key) {
      if (!code || now() >= deadline || attempts <= 0) return null
      attempts--
      if (!matches(value, code)) return null
      code = undefined
      if (!key) return open()
      const device = devices.add(origin, key)
      return { ...open(device), device }
    },
    challenge: id => devices.challenge(origin, id),
    resume: (id, challenge, signature) => devices.verify(origin, id, challenge, signature) ? open(id) : null,
    accepts: header => Boolean(find(header)),
    deviceOf: header => find(header)?.device
  }
}
