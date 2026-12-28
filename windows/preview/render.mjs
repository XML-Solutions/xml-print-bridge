// Reads a PDF from stdin. Writes one JSON line (page count, size in mm) and then the first page as PNG.
import { crc32, deflateSync } from 'node:zlib'
import { PDFiumLibrary } from '@hyzyla/pdfium'

const MAX_SIDE = 1200

function chunk(type, data) {
  const body = Buffer.concat([Buffer.from(type), data])
  const out = Buffer.alloc(body.length + 8)
  out.writeUInt32BE(data.length, 0)
  body.copy(out, 4)
  out.writeUInt32BE(crc32(body), body.length + 4)
  return out
}

export function png(rgba, width, height) {
  const rows = Buffer.alloc((width * 3 + 1) * height)
  for (let y = 0, i = 0, o = 0; y < height; y++) {
    o++
    for (let x = 0; x < width; x++, i += 4) {
      rows[o++] = rgba[i]
      rows[o++] = rgba[i + 1]
      rows[o++] = rgba[i + 2]
    }
  }
  const header = Buffer.alloc(13)
  header.writeUInt32BE(width, 0)
  header.writeUInt32BE(height, 4)
  header.set([8, 2, 0, 0, 0], 8)
  return Buffer.concat([Buffer.from('89504e470d0a1a0a', 'hex'), chunk('IHDR', header),
    chunk('IDAT', deflateSync(rows)), chunk('IEND', Buffer.alloc(0))])
}

const parts = []
for await (const part of process.stdin) parts.push(part)
const library = await PDFiumLibrary.init()
const document = await library.loadDocument(Buffer.concat(parts))
const page = document.getPage(0)
const { originalWidth: w, originalHeight: h } = page.getOriginalSize()
const image = await page.render({ scale: Math.min(4, MAX_SIDE / Math.max(w, h)), render: 'bitmap' })
const mm = points => Math.round(points / 72 * 254) / 10
process.stdout.write(JSON.stringify({ pages: document.getPageCount(), width: mm(w), height: mm(h) }) + '\n')
process.stdout.write(png(image.data, image.width, image.height))
document.destroy()
library.destroy()
