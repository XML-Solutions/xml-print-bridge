// Writes a synthetic 4 x 2 inch label: border, 10 mm ruler and a Code 128 barcode.
import { writeFileSync } from 'node:fs'

const MM = 72 / 25.4
const PATTERNS = ('212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 ' +
  '122231 113222 123122 123221 223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 ' +
  '212123 212321 232121 111323 131123 131321 112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 ' +
  '113321 133121 313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 314111 221411 ' +
  '431111 111224 111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 ' +
  '241112 134111 111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 ' +
  '131141 114113 114311 411113 411311 113141 114131 311141 411131 211412 211214 211232 2331112').split(' ')

function barcode(text, x, y, height, module) {
  const values = [104, ...[...text].map(c => c.charCodeAt(0) - 32)]
  const check = values.reduce((sum, v, i) => sum + v * Math.max(i, 1), 0) % 103
  let out = ''
  for (const value of [...values, check, 106]) {
    ;[...PATTERNS[value]].forEach((width, i) => {
      const w = Number(width) * module
      if (i % 2 === 0) out += `${x.toFixed(3)} ${y} ${w.toFixed(3)} ${height} re f\n`
      x += w
    })
  }
  return out
}

const text = (size, x, y, value) => `BT /F1 ${size} Tf ${x} ${y} Td (${value}) Tj ET\n`
let page = `0.7 w ${MM} ${MM} ${288 - 2 * MM} ${144 - 2 * MM} re S\n`
page += text(13, 16, 118, 'XML Print Bridge') + text(9, 16, 104, 'Test label / Etiqueta de prueba, 101.6 x 50.8 mm')
// Two dots per module at 203 dpi.
page += barcode('XML-PRINT-TEST', 16, 48, 44, 72 / 203 * 2) + text(8, 16, 37, 'XML-PRINT-TEST')
for (let i = 0; i <= 8; i++) page += `${16 + i * 10 * MM} 14 m ${16 + i * 10 * MM} ${i % 4 ? 20 : 24} l S\n`
page += `16 14 m ${16 + 80 * MM} 14 l S\n` + text(7, 16 + 80 * MM + 4, 14, '80 mm')

const objects = ['<< /Type /Catalog /Pages 2 0 R >>', '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
  '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 288 144] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
  `<< /Length ${page.length} >>\nstream\n${page}endstream`, '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>']
let pdf = '%PDF-1.4\n'
const offsets = objects.map((body, i) => {
  const at = pdf.length
  pdf += `${i + 1} 0 obj\n${body}\nendobj\n`
  return at
})
const xref = pdf.length
pdf += `xref\n0 6\n0000000000 65535 f \n${offsets.map(o => String(o).padStart(10, '0') + ' 00000 n \n').join('')}`
pdf += `trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`
writeFileSync(process.argv[2], pdf, 'latin1')
