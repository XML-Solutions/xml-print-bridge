import { createBridge } from './server.mjs'
import { captureAdapter, cupsAdapter } from './adapters.mjs'

const mode = process.env.XML_PRINT_MODE ?? 'capture'
const port = Number(process.env.XML_PRINT_PORT ?? '17892')
if (!Number.isSafeInteger(port) || port < 1 || port > 65535) throw new Error('Invalid XML_PRINT_PORT.')
if (!['capture', 'cups'].includes(mode)) throw new Error('XML_PRINT_MODE must be capture or cups.')
const submit = mode === 'capture'
  ? captureAdapter(process.env.XML_PRINT_CAPTURE_DIR)
  : cupsAdapter(process.env.XML_PRINT_PRINTER)
const server = createBridge({ token: process.env.XML_PRINT_TOKEN, mode, submit })
server.listen(port, '127.0.0.1', () => console.log('XML Print Bridge: http://127.0.0.1:' + port + ' (' + mode + ')'))
