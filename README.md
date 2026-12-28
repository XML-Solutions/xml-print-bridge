# XML Print Bridge

Submit PDFs to a local print queue from a trusted process or a paired web app.
The bridge runs on 127.0.0.1 and uses Node.js and SQLite. No cloud account,
printer driver bundle or npm runtime dependencies. Apache-2.0.

| Output | Requirements | Validation |
| --- | --- | --- |
| Capture (default) | Private folder | Local PDF round trip in Chromium |
| CUPS | Linux with a configured queue and `lp` | Simulated spooler |
| Windows (experimental) | Installed Windows printer and SumatraPDF | Simulated executable |

## Windows installer

`XML-Print-Bridge-Setup-0.4.0.exe` needs Windows 10 or 11 (64-bit) and the
printer driver. It includes Node.js and SumatraPDF, installs for the current
user and leaves an icon next to the clock. Choose a printer, click **Guardar**
and print the test label. The window previews each label and can hold, cancel
or purge the queue. The generic one has a ruler that must measure 80 mm
on paper. The installer
is not code-signed, so Windows may ask for confirmation. Settings, queue, log
and captured PDFs live in `%LOCALAPPDATA%\XML Print Bridge` and remain after
uninstalling. Build it on Linux with [`windows/build.sh`](windows/build.sh).

## Run from source

Use Node.js 22.13+ with built-in SQLite. Run the following from a checkout.
For a packaged installation use `npm install ./xml-print-bridge-0.4.0.tgz`
and replace `npm start --` with `npx --no-install xml-print-bridge`.

## First capture on Linux or macOS

```sh
npm ci --offline --ignore-scripts --no-audit --no-fund
npm test
export XML_PRINT_MODE=capture
export XML_PRINT_CAPTURE_DIR="$HOME/.xml-print-capture"
mkdir -p -m 700 "$XML_PRINT_CAPTURE_DIR"
export XML_PRINT_TOKEN="$(node -p "require('node:crypto').randomBytes(32).toString('base64url')")"
npm start -- --pair http://127.0.0.1:5187
```

## First capture on Windows (PowerShell)

```powershell
npm.cmd ci --offline --ignore-scripts --no-audit --no-fund
npm.cmd test
$env:XML_PRINT_MODE = 'capture'
$env:XML_PRINT_CAPTURE_DIR = Join-Path $env:LOCALAPPDATA 'XMLPrintCapture'
New-Item -ItemType Directory -Force -Path $env:XML_PRINT_CAPTURE_DIR | Out-Null
$env:XML_PRINT_TOKEN = node -p "require('node:crypto').randomBytes(32).toString('base64url')"
npm.cmd start -- --pair http://127.0.0.1:5187
```

## Try the browser demo

In another terminal run `npm run demo` (PowerShell: `npm.cmd run demo`).
Open <http://127.0.0.1:5187/>. Enter the code from the bridge terminal,
choose a synthetic PDF up to 2 MiB and click **Capture**. Compare the job ID
to the PDF filename. This demo always requests capture-only mode.

The code expires in two minutes or after five attempts. Press Enter in the
bridge terminal to revoke the current session and issue a new code.
Ctrl+C stops the bridge. Without `--pair`, browser requests are denied.

## Integrate a web app

Start the bridge with `--pair https://app.example.org` instead of the demo
origin. Use an exact trusted origin without a path or trailing slash. Serve
the client module yourself or import it from the installed package.

```js
import { createPrintClient } from 'xml-print-bridge/client'

const bridge = createPrintClient()
await bridge.pair(codeFromUser)
const job = await bridge.submit(pdfBlob, { key: savedPrintRequestId, copies: 1 })
const receipt = await bridge.status(job.id)
console.log(receipt.status)
```

Generate a unique key per intended print, e.g. with `crypto.randomUUID()`,
and save it before the first request. Reuse that key for the same PDF and
copy count if the response is lost. Keep the client in memory. A page reload
requires a fresh pairing code. Allow the loopback endpoint in your app's
`connect-src` policy. Browser local network permission may be required.
Validate your deployed HTTPS origin and browser policy before rolling out.
Never put XML_PRINT_TOKEN in browser code or build variables.

## Print to a device

Stop capture mode first. Keep the token in the local process environment.
Use a dedicated state directory per destination. Confirm paper size,
orientation and scaling with a single synthetic label before printing batches.

### Windows

Install the printer and [SumatraPDF](https://www.sumatrapdfreader.org/free-pdf-reader)
separately. Set the correct paper size in printer preferences. The helper
keeps the PDF orientation unless `XML_PRINT_ROTATE=1`. It uses [silent named printing](https://www.sumatrapdfreader.org/docs/Command-line-arguments)
with actual size and an explicit copy count. No default-printer fallback.

```powershell
$env:XML_PRINT_MODE = 'windows'
$env:XML_PRINT_PRINTER = 'Your installed queue name'
$env:XML_PRINT_SUMATRA = 'C:\Program Files\SumatraPDF\SumatraPDF.exe'
$env:XML_PRINT_STATE_DIR = Join-Path $env:LOCALAPPDATA 'XMLPrintWindows'
npm.cmd start
```

### Linux CUPS

```sh
export XML_PRINT_MODE=cups XML_PRINT_PRINTER=Label_Printer
export XML_PRINT_STATE_DIR="$HOME/.xml-print-cups"
export XML_PRINT_MEDIA=w283h142 XML_PRINT_ORIENTATION=4
npm start
```

The sample media and orientation are the defaults for a 100 × 50 mm label.
Choose a supported media name with `lpoptions -p Label_Printer -l`.
A 4 × 2 inch label is 101.6 × 50.8 mm and needs a matching driver profile.

See the [API and recovery guide](docs/api.md), [security model](SECURITY.md)
and [contribution guide](CONTRIBUTING.md). An accepted job is not proof of
physical output. Check the device before reissuing any uncertain job.
