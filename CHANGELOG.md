# Changelog

## [Unreleased]

## [0.6.0] - 2026-12-28

### Added

- Remembered browsers: with `remember: true` a computer pairs once and connects again after a reload, after eight hours or after a restart. The browser keeps a key that cannot be exported.
- `connect` and `forget` in the browser client, `/v1/session`, and `version` in `/health`.
- Count of remembered browsers in the Windows application, with a way to forget them.

### Changed

- The taskbar shows the XML Studio icon without the status dot, at its native size.
- Several tabs of a remembered browser can have a session at the same time.

## [0.5.1] - 2026-12-28

### Added

- English in the Windows application and installer. Both follow the language of Windows, and the application has a link to switch.
- Integration guide with strict rules for AI coding assistants, `llms.txt`, and separate configuration and Windows guides.
- Tests that keep settings, error codes and links in the documentation in step with the code.

### Changed

- The Windows application groups its controls with space instead of boxes and shows a larger label.
- Keyboard focus is always visible in the Windows application.

### Fixed

- A rejected upload, such as a PDF over 2 MiB, always returns its error code instead of sometimes resetting the connection.
- The Windows application no longer reports a missing paper size before a printer is chosen.
- The web address and pairing code are no longer cut off in their fields.

## [0.5.0] - 2026-12-28

### Added

- Paper size configured in the Windows driver, with a warning when it differs from the label.

### Changed

- XML Studio identity in the Windows application and installer: isotype, brand palette, Plus Jakarta Sans and JetBrains Mono (both OFL).
- The window scales with the display setting.

## [0.4.0] - 2026-12-28

### Added

- Live preview of the newest or selected label in the Windows application, including the effect of **Girar 90°**.
- Queue controls: hold printing while still accepting jobs, cancel one job, and purge. Purging also removes this program's labels from the Windows spooler and leaves other documents alone.
- `/v1/queue` for a desktop operator with its own `XML_PRINT_OPERATOR_TOKEN`, `hold` and `resume` in managed mode, and `held` in `/health`.

### Changed

- `GET /v1/jobs`, added in 0.3.0, is now `GET /v1/queue`. Local and web credentials keep seeing only their own jobs.

## [0.3.2] - 2026-12-28

### Fixed

- Windows labels no longer print sideways and cut in half when the driver uses wide paper in portrait.

### Added

- `XML_PRINT_ROTATE=1` and the **Girar 90°** option restore the 90 degree turn for drivers that need it.

## [0.3.1] - 2026-12-28

### Added

- `XML_PRINT_TEST_LABEL` builds the Windows installer with a consumer's own test label, kept outside this repository.

## [0.3.0] - 2026-12-28

### Added

- Windows installer for one user, without administrator rights, that bundles Node.js and SumatraPDF.
- Tray application in Spanish: printer selection, test label, recent jobs, pairing code, pause, log and start with Windows.
- `--managed` mode for a supervising desktop process, and a local-only list of recent jobs at `GET /v1/jobs`.

Not yet validated on a physical printer.

## [0.2.0] - 2026-12-22

### Added

- Opt-in browser pairing for one origin, short-lived pairing codes, revocable in-memory sessions, browser client and capture demo.
- Persistent FIFO queue, idempotency keys, status lookup, cancellation and restart recovery.
- Windows printing via a separately installed SumatraPDF executable.
- Configurable CUPS media and orientation, capture-only request guard, packaging and cross-platform CI.

### Changed

- Requires Node.js 22.13+ with built-in SQLite and a private, writable state directory.
- Capture directories on POSIX must be owned by the current user and private.
- Concurrent submissions are queued. Local requests still wait for adapter acknowledgement by default.

## [0.1.0]

### Added

- Loopback-only PDF intake for authenticated local processes.
- Capture-to-disk and a Linux CUPS adapter for 100 × 50 mm labels.
- Automated HTTP, capture and simulated-CUPS tests.
