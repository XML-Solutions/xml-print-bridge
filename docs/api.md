# API and recovery

The listener is IPv4 loopback only. XML_PRINT_PORT defaults to 17892.
Use a fresh random XML_PRINT_TOKEN (32–128 URL-safe characters) for trusted
local requests without Origin. The web session and local credential are
distinct and cannot be exchanged. Each web origin has its own job namespace.

## Local example

From a trusted local process with the same environment and a synthetic PDF:

```sh
curl --fail-with-body http://127.0.0.1:17892/v1/jobs \
  -H "Authorization: Bearer $XML_PRINT_TOKEN" \
  -H 'Content-Type: application/pdf' -H 'Prefer: respond-async' \
  -H 'Idempotency-Key: demo-001' -H 'X-Capture-Only: 1' \
  --data-binary @label.pdf
```

Remove X-Capture-Only only when physical output is intended.
Use the returned ID for GET or DELETE with the same authorization header.

| Method | Path | Result |
| --- | --- | --- |
| GET | /health | Service name, `version`, mode and `held`. Does not check the printer. |
| POST | /v1/pair | Web only. X-Pairing-Code grants a bearer token and expiry in epoch milliseconds. |
| POST | /v1/session | Web only. Opens a session for a [remembered browser](#remembered-browsers). |
| DELETE | /v1/session | Web only. Forgets the browser of this session. |
| POST | /v1/jobs | HTTP 202 with id and status. Web requests always return asynchronously. |
| GET | /v1/queue | Operator only. Pending jobs and the 20 most recent, of every origin, and `held`. |
| DELETE | /v1/queue | Operator only. Cancels every queued job and returns `cancelled`. |
| DELETE | /v1/queue/{id} | Operator only. Cancels one queued job of any origin. |
| GET | /v1/queue/{id}/pdf | Operator only. The document, while the job is pending or among the last 20 since startup. |
| GET | /v1/jobs/{id} | Status, copies, created and updated in epoch milliseconds. |
| DELETE | /v1/jobs/{id} | Cancel only while queued. Returns the updated receipt. |

Send application/pdf with Content-Length, maximum 2 MiB. The browser computes
length for a Blob. Optional X-Print-Copies is 1–100. Capture produces one file
per job regardless of copies. Idempotency-Key is required on web and recommended
locally. Use 1–128 ASCII letters, digits, dots, underscores, colons or hyphens.
A duplicate key returns the existing job. Changing bytes, copies or destination
with the same key returns 409. Cancellation does not free that key.

Local clients without Prefer: respond-async wait for the adapter, preserving
the 0.1 response. Use asynchronous mode for batches and poll at a moderate
interval. The browser client exposes connect, pair, forget, submit, status and cancel.
A typical first asynchronous response looks like this:

```json
{"ok":true,"id":"00000000-0000-4000-8000-000000000001","status":"queued","copies":1,"created":1797900000000,"updated":1797900000000}
```

## Remembered browsers

The browser client does all of this when `pair` receives `remember: true`.

1. The page creates an ECDSA P-256 key that cannot be exported and sends the public
   part, in SPKI and base64url, as `X-Device-Key` with the pairing code. The answer
   includes the `device` ID.
2. To open a session later, it sends `POST /v1/session` with `X-Device-Id` and
   receives a `challenge` that works once within 60 seconds.
3. It repeats the request with `X-Device-Challenge` and `X-Device-Signature`, the
   SHA-256 signature in IEEE P1363 format of these three lines joined by `\n`:
   `xml-print-bridge session`, the origin and the challenge. The answer has the same
   token and expiry as pairing.

The bridge keeps up to 20 browsers in `browsers.json`, in its state directory. One
that is not used for 180 days is forgotten. Each belongs to the origin that paired
it. A new code ends the open sessions, and remembered browsers open another one.

## Operator and hold

Set `XML_PRINT_OPERATOR_TOKEN` to a second secret to enable `/v1/queue`. It is
meant for the desktop application that supervises the bridge. It cannot submit
jobs, and other credentials cannot use it. `XML_PRINT_HOLD=1` starts on hold.
A job accepted on hold stays `queued`, also for clients that wait for the adapter.

## Supervised mode

`xml-print-bridge --managed` reads commands from stdin, one per line: `pair`
issues a code for `XML_PRINT_ORIGIN`, `forget` removes every remembered browser, `hold` keeps accepting jobs without printing,
`resume` continues, and `quit` finishes the job in progress and
exits. Closing stdin also stops the bridge. It writes JSON lines to stdout with
an `event` of `ready`, `code`, `devices` (with the `count` of remembered browsers), `pairing_disabled` or `error`. Pairing codes appear
in that stream, so do not log it.

## Failure handling

Errors have the form `{"ok":false,"code":"..."}`.

| HTTP | Codes |
| --- | --- |
| 400 | `invalid_device_key`, `invalid_idempotency_key`, `invalid_copies`, `invalid_pdf` |
| 401 | `pairing_denied`, `unauthorized`, `device_unknown`: pair again, `device_denied`: wrong signature or used challenge |
| 403 | `local_client_required`: wrong Host header, or an origin that is not paired |
| 404 | `device_unknown`, `not_found`, `document_unavailable` |
| 409 | `key_conflict`, `not_queued`, `capture_required` |
| 411, 413, 415 | `content_length_required`, `pdf_too_large`, `pdf_required` |
| 429 | `busy`: eight uploads in progress. `queue_full`: 100 unfinished jobs |
| 502 | `submission_unconfirmed`: the printer helper failed or timed out |
| 503 | `request_unconfirmed`, `storage_failure` |

After 502, 503 or a network timeout the outcome may be unknown. Check status or
resubmit with the same key within the retention window. Never retry with a fresh
key until an operator has verified the original outcome.

## Storage

The queue uses one SQLite file in XML_PRINT_STATE_DIR, defaulting to
`~/.xml-print-bridge/<port>`. Use a private local directory with a single
bridge instance. On restart queued jobs resume FIFO, including jobs from
previous sessions. A changed destination with pending work blocks startup.
Return to the original destination to drain the queue. Keep the state
directory stable across upgrades. Stop the process before moving it.

Jobs move from queued to submitting, then captured, spooled or unconfirmed.
A cancelled job never reaches the adapter. An interrupted handoff becomes
unconfirmed on restart. No automatic replay of ambiguous submissions.
The helper's success only acknowledges submission. Check the OS spooler
and physical output before deciding whether to print again.

PDF blobs are removed from job rows on terminal status. Receipt metadata and
deduplication keys are retained for 24 hours after completion, then pruned
on startup, hourly and on submission. A key can create a new job after expiry.
Capture files stay until manually removed. Monitor free disk space.
