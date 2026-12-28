import { createInterface } from 'node:readline'

// Protocol for a supervising desktop process: JSON lines on stdout, one command per line on stdin.
// Closing stdin stops the bridge, so it never outlives its supervisor.
export function manage({ input = process.stdin, output = process.stdout, proc = process } = {}) {
  const send = message => output.write(JSON.stringify(message) + '\n')
  proc.on('uncaughtException', error => {
    proc.exitCode = 1
    output.write(JSON.stringify({ event: 'error', code: error.code ?? 'startup_failed', message: error.message }) + '\n',
      () => proc.exit(1))
  })
  return {
    ready: (port, mode) => send({ event: 'ready', port, mode }),
    code: code => send({ event: 'code', code, seconds: 120 }),
    devices: count => send({ event: 'devices', count }),
    attach(server, pairing) {
      let stopping = false
      const stop = () => {
        if (stopping) return
        stopping = true
        lines.close()
        input.destroy?.()
        server.close()
        server.closeAllConnections()
      }
      const lines = createInterface({ input })
      lines.on('line', line => {
        if (line === 'quit') stop()
        else if (line === 'pair' && pairing) pairing.issue()
        else if (line === 'forget' && pairing) pairing.forget()
        else if (line === 'hold') server.queue?.hold()
        else if (line === 'resume') server.queue?.resume()
        else if (line === 'pair') send({ event: 'pairing_disabled' })
      })
      lines.on('close', stop)
    }
  }
}
