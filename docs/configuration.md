# Run from source and configure

You need Node.js 22.13 or newer. The bridge has no runtime dependencies.
On Windows, the [installer](windows.md) sets all of this up for you.

## Capture mode

Capture mode saves each PDF in a folder and never prints. Start here.

Linux or macOS:

```sh
npm ci --offline --ignore-scripts --no-audit --no-fund
export XML_PRINT_CAPTURE_DIR="$HOME/.xml-print-capture"
mkdir -p -m 700 "$XML_PRINT_CAPTURE_DIR"
export XML_PRINT_TOKEN="$(node -p "require('node:crypto').randomBytes(32).toString('base64url')")"
npm start -- --pair http://127.0.0.1:5187
```

Windows PowerShell:

```powershell
npm.cmd ci --offline --ignore-scripts --no-audit --no-fund
$env:XML_PRINT_CAPTURE_DIR = Join-Path $env:LOCALAPPDATA 'XMLPrintCapture'
New-Item -ItemType Directory -Force -Path $env:XML_PRINT_CAPTURE_DIR | Out-Null
$env:XML_PRINT_TOKEN = node -p "require('node:crypto').randomBytes(32).toString('base64url')"
npm.cmd start -- --pair http://127.0.0.1:5187
```

`--pair` takes the exact origin of your web app, without a path or trailing
slash. It needs an interactive terminal, because that is where the code appears.
Press Enter to end the open sessions and get another code. Type `forget` and press
Enter to remove the [remembered browsers](api.md#remembered-browsers). Without `--pair`, every
browser request is denied.

## Browser demo

With the bridge running as above, run `npm run demo` in another terminal and
open <http://127.0.0.1:5187/>. Enter the code, choose a PDF and click
**Capture**. The demo asks for capture on every job, so a bridge connected to a
printer rejects it.

## Print on Linux with CUPS

```sh
export XML_PRINT_MODE=cups XML_PRINT_PRINTER=Label_Printer
export XML_PRINT_STATE_DIR="$HOME/.xml-print-cups"
export XML_PRINT_MEDIA=w288h144
npm start -- --pair https://app.example.org
```

List the media names of your printer with `lpoptions -p Label_Printer -l`.

## Print on Windows without the installer

Install the printer driver and
[SumatraPDF](https://www.sumatrapdfreader.org/free-pdf-reader). Set the paper
size in the printer preferences.

```powershell
$env:XML_PRINT_MODE = 'windows'
$env:XML_PRINT_PRINTER = 'Your installed queue name'
$env:XML_PRINT_SUMATRA = 'C:\Program Files\SumatraPDF\SumatraPDF.exe'
$env:XML_PRINT_STATE_DIR = Join-Path $env:LOCALAPPDATA 'XMLPrintWindows'
npm.cmd start -- --pair https://app.example.org
```

## Settings

All settings are environment variables. `XML_PRINT_TOKEN` is always required.

| Variable | Default | Meaning |
| --- | --- | --- |
| `XML_PRINT_TOKEN` | none | Secret for local programs: 32 to 128 letters, digits, `_` or `-`. Never give it to a web page. |
| `XML_PRINT_MODE` | `capture` | `capture`, `cups` or `windows`. |
| `XML_PRINT_PORT` | `17892` | Port on 127.0.0.1. |
| `XML_PRINT_STATE_DIR` | `~/.xml-print-bridge/<port>` | Private folder for the queue. Use one per printer. |
| `XML_PRINT_CAPTURE_DIR` | none | Existing private folder for `capture`. |
| `XML_PRINT_PRINTER` | none | Exact queue name for `cups` and `windows`. There is no fallback to the default printer. |
| `XML_PRINT_MEDIA` | `w283h142` | CUPS media name. The default is 100 × 50 mm. |
| `XML_PRINT_ORIENTATION` | `4` | CUPS `orientation-requested`, from `3` to `6`. |
| `XML_PRINT_SUMATRA` | none | Absolute path to `SumatraPDF.exe`. |
| `XML_PRINT_ROTATE` | off | `1` lets SumatraPDF turn wide pages 90° when the driver needs it. |
| `XML_PRINT_HOLD` | off | `1` starts on hold: jobs are accepted but not printed. |
| `XML_PRINT_OPERATOR_TOKEN` | none | Second secret that enables [`/v1/queue`](api.md#operator-and-hold). |
| `XML_PRINT_ORIGIN` | none | Web origin when running with [`--managed`](api.md#supervised-mode). |
