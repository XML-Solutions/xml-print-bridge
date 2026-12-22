# XML Print Bridge

An independent XML Solutions project. This first local build accepts PDFs from an authorized local process. It includes capture-to-disk for testing and a Linux CUPS adapter for 100 × 50 mm label queues. ABC-specific template rendering and ERP code do not belong here. Windows, direct browser pairing, persistent jobs and automatic retries are not implemented.

## Run without a printer

Requires Node.js 22+. Create a private capture directory and generate a local token:

```sh
umask 077
mkdir -p "$HOME/.local/state/xml-print/capture"
export XML_PRINT_CAPTURE_DIR="$HOME/.local/state/xml-print/capture"
export XML_PRINT_TOKEN="$(node -p "require('node:crypto').randomBytes(32).toString('base64url')")"
npm test
npm start
```

From a trusted local process with the same token in its environment, send a synthetic label PDF:

```sh
curl --fail-with-body http://127.0.0.1:17892/v1/jobs \
  -H "Authorization: Bearer $XML_PRINT_TOKEN" \
  -H 'Content-Type: application/pdf' \
  -H 'X-Print-Copies: 1' --data-binary @label.pdf
```

`GET /health` returns the selected mode. `POST /v1/jobs` requires a known-length PDF of at most 2 MiB and 1–100 copies. Capture writes one file per accepted job, regardless of copy count. In CUPS mode (set `XML_PRINT_MODE=cups` and `XML_PRINT_PRINTER`), success means accepted by the spooler, not physically printed. Do not automatically resend an unconfirmed job. Keep the token out of browser bundles and keep the service on loopback; requests with an Origin header are rejected intentionally. Only send PDFs from trusted local applications.

Licensed under Apache-2.0. Third-party printer drivers are not included.
