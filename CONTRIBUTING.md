# Contributing

Use synthetic fixtures. Never include real PDFs, third-party brand assets, printer
configuration, credentials or application-specific templates in patches.
Hardware integration must remain opt-in. All automated tests must work
without access to a physical printer or external service.

1. Use Node.js 22.13 or newer. Run `npm ci --offline --ignore-scripts --no-audit --no-fund`.
2. Add tests for success, failure, duplicate submission and cleanup as appropriate.
3. Run `npm test`, `npm pack --dry-run --ignore-scripts` and the capture demo.
4. Document protocol changes and add an entry under Unreleased in CHANGELOG.md.
5. Describe OS, Node version and whether a real device was used in the PR.

Adapters receive an object with id, pdf and copies. Resolve only when the
external helper reports success. Reject on uncertainty. Do not retry an
ambiguous handoff, infer physical delivery or accept executable paths from
HTTP clients. Keep authentication, queueing and rendering separate.

## Release checklist

- Confirm the owner, public repository and package name. Enable private
  vulnerability reporting. Check history and the package file list for
  credentials, personal data and third-party assets before publication.
- Verify independent review, Linux, macOS and Windows CI, a fresh installation
  from the tarball, browser pairing and startup recovery on a private directory.
- With a designated test printer, verify a single synthetic page, scale,
  barcode readability, copy count and offline behavior. Record the exact
  OS, driver, helper and printer versions. Keep untested backends experimental.
- Update both manifests and CHANGELOG.md. Build with `npm pack --ignore-scripts`.
  Publish only after explicit maintainer approval. Keep the release independent
  of applications that use the bridge.
