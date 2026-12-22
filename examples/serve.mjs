import { createServer } from 'node:http'
import { readFileSync } from 'node:fs'

const routes = new Map([
  ['/', ['text/html', './index.html']],
  ['/demo.mjs', ['text/javascript', './demo.mjs']],
  ['/client.mjs', ['text/javascript', '../src/client.mjs']]
])
createServer((req, res) => {
  const route = routes.get(req.url)
  if (req.headers.host !== '127.0.0.1:5187' || !route || req.method !== 'GET') {
    return res.writeHead(404).end()
  }
  res.writeHead(200, {
    'Content-Type': route[0] + '; charset=utf-8',
    'Content-Security-Policy': "default-src 'none'; script-src 'self'; connect-src http://127.0.0.1:17892; frame-ancestors 'none'; form-action 'none'",
    'Cache-Control': 'no-store'
  })
  res.end(readFileSync(new URL(route[1], import.meta.url)))
}).listen(5187, '127.0.0.1', () => console.log('Open http://127.0.0.1:5187/'))
