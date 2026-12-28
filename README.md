<h1><img src="windows/assets/icon.svg" width="40" alt="" align="center"> XML Print Bridge</h1>

[![CI](https://fluxstats.xmls.app/api/badges/github/ci?owner=XML-Solutions&repo=xml-print-bridge&workflow=ci.yml&theme=xml-studio&style=outline)](https://github.com/XML-Solutions/xml-print-bridge/actions/workflows/ci.yml)
[![Release](https://fluxstats.xmls.app/api/badges/github/release?owner=XML-Solutions&repo=xml-print-bridge&theme=xml-studio&style=outline)](https://github.com/XML-Solutions/xml-print-bridge/releases)
[![License](https://fluxstats.xmls.app/api/badges/static?label=LICENSE&value=Apache-2.0&theme=xml-studio&style=outline)](LICENSE)

Print labels from your web app to the printer on the desk, without the browser's
print dialog. Your page creates a PDF, and a small program on that computer sends
it to the printer. No cloud account and no npm runtime dependencies.

![The Windows application: label preview, printer, web pairing and print queue](docs/images/windows.png)

## Why

Browsers cannot print silently to a chosen printer. Every label opens a dialog
where the size, scale or printer can be wrong. XML Print Bridge gives your page a
fixed printer and a queue that survives restarts and does not print twice when a
request is retried. You design the label: anything that produces a PDF works.

## How it works

```mermaid
flowchart LR
  A[Your web page] -- PDF --> B[Bridge<br>127.0.0.1:17892]
  B --> C[(Queue)]
  C --> D[Windows or CUPS driver]
  D --> E[Label printer]
```

1. The bridge runs on the computer with the printer and accepts one web origin.
2. A person types a one-time code in your page. The browser can be remembered, so
   this happens once per computer.
3. Your page sends the PDF with a key. The same key never creates a second job.
4. The bridge hands it to the driver and reports the result.

## Get started

**Windows:** download the installer from
[Releases](https://github.com/XML-Solutions/xml-print-bridge/releases/latest), choose a
printer and print the test label. It is in English and Spanish. See the [Windows guide](docs/windows.md).

**Linux, macOS or from source:** with Node.js 22.13 or newer, follow
[Run from source](docs/configuration.md). It starts by saving PDFs to a folder, so
you can try everything without a printer.

## Use it in your web app

```sh
npm install github:XML-Solutions/xml-print-bridge
```

```js
import { createPrintClient } from 'xml-print-bridge/client'

const printer = createPrintClient()
// Remembered browsers connect without a code.
if (!await printer.connect()) await printer.pair(codeTypedByTheUser, { remember: true })

// Save the key before sending. Reuse it to retry, change it to reprint.
const job = await printer.submit(pdfBlob, { key: savedRequestId, copies: 1 })
const { status } = await printer.status(job.id)
```

`spooled` means that the system accepted the label, not that it is on paper. If
your site has a Content-Security-Policy, allow `http://127.0.0.1:17892` in
`connect-src`. All requests are in the [API reference](docs/api.md).

## Want to integrate it into your workflow? Copy this to your LLM

Open your project in Claude Code, Codex, Cursor or a similar assistant and paste:

```text
Add label printing to this project with XML Print Bridge.

Before writing code, read this guide completely and follow its rules:
https://raw.githubusercontent.com/XML-Solutions/xml-print-bridge/main/docs/integrate-with-ai.md

If you cannot open it, stop and ask me to paste it. Do not guess the API.
Inspect this repository first, ask me only what you cannot find out, and show me
a short plan before changing files. Work in capture mode and never send anything
to a real printer without my approval. When you finish, go through the guide's
checklist and tell me what you verified and what is still pending.
```

The [guide](docs/integrate-with-ai.md) covers the questions to ask, the security
rules, the label format, each status and error, and the final checks.

## Status

| Output | Checked with |
| --- | --- |
| Capture | Automated tests and Chromium |
| Windows | Automated tests, and the installer under Wine with a virtual printer |
| Linux with CUPS | Automated tests with a simulated spooler |

It is a 0.x release. If you try a real printer, a
[printer report](https://github.com/XML-Solutions/xml-print-bridge/issues/new?template=printer.yml)
helps others.

Current limits:

- One web origin and one printer per bridge.
- The Windows installer is not code-signed.
- There is no macOS printing backend, only capture.
- The paper size comes from the driver. The loaded roll is not detected.

## What is in this repository

| Path | Purpose |
| --- | --- |
| [`src/`](src) | The bridge: HTTP server, pairing, queue, printer adapters and browser client |
| [`examples/`](examples) | Browser demo |
| [`windows/`](windows) | Tray application in C#, label preview and installer |
| [`test/`](test) | Automated tests. None of them prints |
| [`docs/`](docs) | [Configuration](docs/configuration.md), [Windows](docs/windows.md), [API](docs/api.md) and [AI guide](docs/integrate-with-ai.md) |

Read the [security model](SECURITY.md) before deploying it, and
[CONTRIBUTING](CONTRIBUTING.md) before sending changes.

## License

[Apache-2.0](LICENSE). The XML Studio name and logo are not covered by it: replace
them if you distribute a modified version. The Windows installer includes
[SumatraPDF](https://www.sumatrapdfreader.org/) (GPLv3), Node.js, PDFium, Plus
Jakarta Sans and JetBrains Mono under their own licenses, installed in `licenses`.

Made by [XML Studio](https://xmls.app).
