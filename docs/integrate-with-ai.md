# Integration guide for AI coding assistants

You are adding label printing to the user's web application with XML Print
Bridge. Follow this file in order. If it conflicts with your prior knowledge,
this file wins. If it conflicts with the bridge's source code, the code wins:
tell the user.

## What the bridge is

A program on the computer that has the printer. It listens on
`http://127.0.0.1:17892`, accepts PDFs and sends them to one configured printer.

```text
web page in the user's browser -> bridge on the same computer -> printer
```

It is not a cloud service. The application's server, serverless functions and
other computers cannot reach it. Only code running in the browser of that
computer can.

## Rules

1. NEVER call the bridge from server-side code. Submit from the browser.
2. NEVER put `XML_PRINT_TOKEN` or `XML_PRINT_OPERATOR_TOKEN` in browser code,
   build variables, a repository or a chat. The browser authenticates only with a
   pairing code typed by a person.
3. NEVER store the session token or the pairing code in cookies, localStorage,
   URLs, logs or analytics. To avoid asking again, use `remember: true`: the client
   keeps a key that cannot be exported.
4. ALWAYS create one idempotency key per intended print and store it before the
   first request. Reuse the same key, PDF and copies when retrying. Use a new
   key only when a person asks for a reprint.
5. NEVER retry automatically with a new key. It can print twice.
6. NEVER tell the user that a label "was printed". `spooled` means that the
   operating system accepted it. Say "sent to the printer".
7. NEVER print on a real printer during development or tests. Use capture mode
   and `captureOnly: true`. Ask before the first physical label.
8. NEVER expose the bridge through a tunnel, proxy or `0.0.0.0`, and never weaken
   its origin check.
9. Do not invent endpoints, options or statuses. All of them are in this file.
10. Follow the conventions of the user's repository. Do not add a dependency if
    the application can already create the PDF.

## Step 1: Inspect, then ask

Read the repository first and find out:

- the framework, and where a print action belongs;
- how it already creates PDFs or labels, if it does;
- where the Content-Security-Policy is set;
- where a print request could be stored.

Then ask the user, in one message, only what you could not find:

- the exact production origin, for example `https://app.example.org`;
- the label width and height in millimeters;
- which data goes on the label;
- the operating system of the computer with the printer.

Show a short plan with the files you will change and wait for approval.

## Step 2: Set up a bridge that only captures

- Windows: install the application, choose **Save PDF without printing
  (test)** as the printer, type the development origin in **Address** and click
  **Save**. In Spanish: **Guardar PDF sin imprimir (prueba)**, **Dirección** and
  **Guardar**.
- Linux or macOS: clone the repository and follow "Capture mode" in
  `docs/configuration.md`, passing the development origin to `--pair`.

The origin must match exactly: scheme, host and port, without a path or trailing
slash. Plain `http` is accepted only for `localhost` and `127.0.0.1`. A bridge
accepts one origin at a time.

## Step 3: Add the client

```sh
npm install github:XML-Solutions/xml-print-bridge
```

Import it from `xml-print-bridge/client`. It has types. Without npm, copy
`src/client.mjs` (and `src/client.d.mts` for TypeScript) into the application and
keep the license notice. It is one file without dependencies. Import it only in
code that runs in the browser.

```ts
createPrintClient(port = 17892): {
  connect(): Promise<number | null>            // null: this browser needs a code
  pair(code: string, options?: { remember?: boolean }): Promise<number> // session expiry, epoch milliseconds
  forget(): Promise<void>                      // remove this browser from the bridge
  submit(pdf: Blob | ArrayBuffer | Uint8Array, options: {
    key: string                                // 1 to 128 of A-Z a-z 0-9 _ . : -
    copies?: number                            // 1 to 100
    captureOnly?: boolean                      // rejected if the bridge can print
  }): Promise<Receipt>
  status(id: string): Promise<Receipt>
  cancel(id: string): Promise<Receipt>         // only while queued
}
// Receipt: { ok, id, status, copies, created, updated }
```

Failures throw an `Error` whose `message` is a code from the table below. If the
bridge is not running or the browser blocks the request, `fetch` throws a
`TypeError`.

Create a single client for the whole application. When the print view opens, call
`connect()`. If it returns `null`, ask for a code and call `pair(code, { remember:
true })`. Ask the user before remembering a shared computer. The client renews the
session by itself after a reload, 8 hours or a bridge restart. A browser is
forgotten after 180 days without use. `connect` and `remember` need bridge 0.6.0 or
newer: `GET /health` returns its `version`.

## Step 4: Create the PDF

- One page per label. The page size must equal the label size.
- 2 MiB at most. Prefer vector text and barcodes to images.
- Black on white. Thermal printers have no gray: thin or light strokes vanish.
- Make barcode modules a whole number of printer dots. One dot is 0.125 mm at
  203 dpi and 0.085 mm at 300 dpi.

## Step 5: Connect the interface

```js
import { createPrintClient } from 'xml-print-bridge/client'

export const printer = createPrintClient()
const wait = ms => new Promise(resolve => setTimeout(resolve, ms))

// request: { key, copies } stored by the application before calling this function.
export async function sendLabel(pdf, request, { captureOnly = false } = {}) {
  let job = await printer.submit(pdf, { ...request, captureOnly })
  for (let i = 0; i < 60 && ['queued', 'submitting'].includes(job.status); i++) {
    await wait(1000)
    job = await printer.status(job.id)
  }
  return job
}
```

The interface needs:

- a field for the pairing code, shown when `connect()` returns `null` or after
  `pairing_required` or `unauthorized`;
- a disabled button while a request is in progress;
- a message for each status and for "the bridge is not running";
- a way to disconnect this computer, which calls `forget()`;
- a separate reprint action, which creates a new key.

| Status | Meaning | What to tell the person |
| --- | --- | --- |
| `queued` | Waiting, or the bridge is paused | In the queue |
| `submitting` | Being handed to the system | Sending |
| `spooled` | The system accepted it | Sent to the printer |
| `captured` | Saved as a PDF, nothing printed | Test saved |
| `cancelled` | Cancelled before sending | Cancelled |
| `unconfirmed` | The result is unknown | Check the printer before printing again |

Add `http://127.0.0.1:17892` to `connect-src` if the application has a
Content-Security-Policy. The browser may ask permission to reach the local
network: tell the user to allow it.

## Step 6: Verify

Run these checks and report each result. Do not claim one you did not run.

- [ ] Pairing works with a fresh code and fails with a wrong one.
- [ ] A label ends as `captured`, and the saved PDF has the right size and data.
- [ ] Sending the same request twice returns the same job `id`.
- [ ] With the bridge stopped, the interface explains it and stays usable.
- [ ] After a page reload and a bridge restart, it prints without a new code.
- [ ] After `forget()`, the interface asks for a code.
- [ ] No token or code appears in the bundle, storage, URLs or logs.
- [ ] The application's own tests, type check and linter pass.

Then ask the user to switch to the real printer, print **one** label and check its
size, orientation and barcode before enabling batches. Remember that
`captureOnly: true` is rejected there, so it must not be on in production.

## Error codes

| Code | Cause | Action |
| --- | --- | --- |
| `TypeError` from `fetch` | Bridge stopped, or blocked by the policy or the browser | Check that it runs, then `connect-src` and browser permission |
| `local_client_required` | The page origin is not the configured one | Fix the origin in the bridge |
| `pairing_denied` | Wrong, used or expired code: 2 minutes, 5 attempts | Get a new code |
| `pairing_required`, `unauthorized` | No session and this browser is not remembered | Pair again, then retry with the same key |
| `device_denied` | The signature or its challenge is not valid | Call `connect()` again. If it repeats, `forget()` and pair |
| `invalid_device_key` | The browser key is not P-256 | Use the client without changes |
| `invalid_idempotency_key` | Missing or invalid key | Fix the key |
| `key_conflict` | Same key with other bytes, copies or printer | Send the original PDF, or a new key if it is a new print |
| `capture_required` | `captureOnly` against a real printer | Switch the bridge to capture for tests |
| `invalid_pdf`, `pdf_too_large` | Not a PDF, or over 2 MiB | Fix the document |
| `invalid_copies` | Outside 1 to 100 | Fix the number |
| `queue_full`, `busy` | 100 unfinished jobs or 8 uploads | Wait and retry with the same key |
| `request_unconfirmed`, timeout | The result is unknown | Retry with the same key |
| `not_queued` | It already left the queue | Too late to cancel |
| `not_found` | Unknown job, or finished over 24 hours ago | Do not reprint without asking |

A PDF generator that embeds the current time produces different bytes on each
run and causes `key_conflict` on retries. Keep the PDF of a pending request.

## Finish

Tell the user which files changed, which checks you ran and which are pending on
the real printer. Include the steps for each computer: install the bridge, choose
the printer, type the production origin and pair.
