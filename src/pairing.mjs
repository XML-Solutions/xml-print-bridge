import { randomBytes, timingSafeEqual } from 'node:crypto'

export function matches(value, expected) {
  const a = Buffer.from(value ?? '')
  const b = Buffer.from(expected)
  return a.length === b.length && timingSafeEqual(a, b)
}

export function createPairing(origin, showCode, now = Date.now) {
  const url = new URL(origin)
  if (url.origin !== origin || !(url.protocol === 'https:' ||
    (url.protocol === 'http:' && ['localhost', '127.0.0.1'].includes(url.hostname)))) {
    throw new Error('Use one exact HTTPS origin or local development origin without a trailing slash.')
  }
  let code, deadline, attempts, session, expires
  function issue() {
    session = undefined
    code = randomBytes(9).toString('base64url')
    deadline = now() + 120_000
    attempts = 5
    showCode(code)
  }
  return {
    origin,
    issue,
    exchange(value) {
      if (!code || now() >= deadline || attempts <= 0) return null
      attempts--
      if (!matches(value, code)) return null
      code = undefined
      session = randomBytes(32).toString('base64url')
      expires = now() + 8 * 3_600_000
      return { token: session, expires }
    },
    accepts(header) {
      return Boolean(session && now() < expires && matches(header, 'Bearer ' + session))
    }
  }
}
