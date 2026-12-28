import { createPublicKey, randomBytes, randomUUID, verify } from 'node:crypto'
import { existsSync, readFileSync, renameSync, writeFileSync } from 'node:fs'

const LIFETIME = 180 * 86_400_000
const MAX_DEVICES = 20
const CHALLENGE_TIME = 60_000

export const challengeText = (origin, challenge) => 'xml-print-bridge session\n' + origin + '\n' + challenge

function p256(key) {
  try {
    const publicKey = createPublicKey({ key: Buffer.from(key, 'base64url'), format: 'der', type: 'spki' })
    return publicKey.asymmetricKeyDetails?.namedCurve === 'prime256v1' ? publicKey : null
  } catch {
    return null
  }
}

// Remembered browsers. The file holds public keys only: each private key stays in its browser and cannot be exported.
export function openDevices({ file, now = Date.now, onChange = () => {} } = {}) {
  let devices = []
  try {
    if (file && existsSync(file)) devices = JSON.parse(readFileSync(file, 'utf8'))
  } catch {
    console.error('The list of remembered browsers is unreadable. They will need a new code.')
  }
  const challenges = new Map()
  const live = origin => devices.filter(device => device.origin === origin && now() - device.used < LIFETIME)

  function save(next) {
    devices = next
    if (!file) return
    writeFileSync(file + '.tmp', JSON.stringify(devices), { mode: 0o600 })
    renameSync(file + '.tmp', file)
  }

  return {
    valid: key => typeof key === 'string' && key.length <= 200 && Boolean(p256(key)),
    count: origin => live(origin).length,
    has: (origin, id) => live(origin).some(device => device.id === id),
    add(origin, key) {
      const id = randomUUID()
      const kept = devices.filter(device => now() - device.used < LIFETIME).sort((a, b) => a.used - b.used)
      save([...kept.slice(-(MAX_DEVICES - 1)), { id, origin, key, created: now(), used: now() }])
      onChange()
      return id
    },
    remove(origin, id) {
      const next = devices.filter(device => device.origin !== origin || (id !== undefined && device.id !== id))
      if (next.length === devices.length) return false
      save(next)
      onChange()
      return true
    },
    challenge(origin, id) {
      if (!live(origin).some(device => device.id === id)) return null
      for (const [value, entry] of challenges) if (now() >= entry.expires) challenges.delete(value)
      if (challenges.size >= 32) challenges.delete(challenges.keys().next().value)
      const value = randomBytes(32).toString('base64url')
      challenges.set(value, { id, expires: now() + CHALLENGE_TIME })
      return value
    },
    // A challenge works once, whatever the result.
    verify(origin, id, challenge, signature) {
      const entry = challenges.get(challenge)
      challenges.delete(challenge)
      const device = live(origin).find(item => item.id === id)
      if (!entry || !device || entry.id !== id || now() >= entry.expires) return false
      if (!verify('sha256', Buffer.from(challengeText(origin, challenge)),
        { key: p256(device.key), dsaEncoding: 'ieee-p1363' }, Buffer.from(signature ?? '', 'base64url'))) return false
      save(devices.map(item => item === device ? { ...item, used: now() } : item))
      return true
    }
  }
}
