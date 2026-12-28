import { createPrintClient } from './client.mjs'

const client = createPrintClient()
const byId = id => document.getElementById(id)
const show = text => { byId('result').textContent = text }
const send = byId('send')
let key
byId('pdf').onchange = () => { key = undefined }
byId('pair').onclick = async () => {
  send.disabled = true
  try {
    await client.pair(byId('code').value, { remember: byId('remember').checked })
    send.disabled = false
    show('Paired. Select a PDF to capture.')
  } catch (error) { show(error.message) }
  finally { byId('code').value = '' }
}
byId('forget').onclick = async () => {
  try {
    await client.forget()
    send.disabled = true
    show('Forgotten. Enter a code to pair again.')
  } catch (error) { show(error.message) }
}
// A remembered browser needs no code after a reload.
client.connect().then(expires => {
  if (!expires) return
  send.disabled = false
  show('Connected. Select a PDF to capture.')
}, error => show(error.message))
send.onclick = async () => {
  const pdf = byId('pdf').files[0]
  if (!pdf) return show('Choose a PDF first.')
  send.disabled = true
  byId('pdf').disabled = true
  key ??= crypto.randomUUID()
  try {
    let job = await client.submit(pdf, { key, captureOnly: true })
    while (['queued', 'submitting'].includes(job.status)) {
      show(job.status + ' ' + job.id)
      await new Promise(resolve => setTimeout(resolve, 500))
      job = await client.status(job.id)
    }
    show(job.status + ' ' + job.id)
    if (job.status === 'captured') key = undefined
  } catch (error) { show(error.message) }
  finally { send.disabled = false; byId('pdf').disabled = false }
}
