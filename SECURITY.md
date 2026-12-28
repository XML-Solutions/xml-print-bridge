# Security policy

Report security issues privately to the maintainer via the repository's
private vulnerability reporting channel when enabled. If unavailable, request
a private contact without posting reproduction details. Include the bridge,
Node and OS versions and a synthetic reproduction. Never share pairing codes,
tokens, databases, customer PDFs, printer addresses or production logs.

## Trust model

Run as an ordinary user on a trusted workstation. Do not expose the port
through a proxy, shared tunnel, container port mapping or network listener.
Loopback HTTP assumes local processes and the operating system are trusted.
The protocol does not authenticate the bridge to clients against other local
programs impersonating it. Check the terminal before pairing.

- Browser access is off by default. Trust the entire configured origin,
  including its scripts. Never allow an origin serving untrusted content.
  Never expose the local bearer token to websites. Avoid logging requests.
- A pairing code works once for the configured origin. It expires in two
  minutes or after five attempts. In-memory sessions last eight hours.
  Press Enter in the interactive terminal to revoke it and issue a fresh code.
  Restarting clears browser sessions. Rotate the local token by restarting
  with a new secret. Revocation does not cancel accepted jobs.
- A page can ask to be remembered. The browser then keeps a signing key that scripts
  can use but not export, and the bridge stores its public part. Scripts of the
  trusted origin can print while a page is open, so protect the application against
  injected scripts. Anyone who uses that browser profile can print. Forget the
  browsers from the bridge if a computer changes hands. It takes effect at once.
- Any paired page can send PDFs to the configured destination. The PDF header
  check is a format hint, not a sanitizer. Use only trusted documents and
  updated printer drivers and renderers. A PDF may contain many pages.
- Keep capture and state directories out of synchronized, public or shared
  folders. Restrict Windows ACLs to the operator. Use disk encryption if
  required. SQLite, temporary files and spoolers can contain plaintext.
  Completed job rows retain metadata and a content digest for deduplication.
  Use opaque request keys without personal data. Inspect temporary folders
  after abnormal termination and manage capture retention separately.
- Configure an absolute path to a trusted local SumatraPDF installation.
  The npm package does not download, install or redistribute third-party
  programs. The Windows installer bundles unmodified Node.js and SumatraPDF
  (GPLv3) builds pinned by SHA-256 in `windows/checksums.sh`, and PDFium for the
  preview, pinned in `windows/preview/package-lock.json`. Rebuild it to
  ship their security updates.
- The operator token can read recent documents and cancel jobs of every origin.
  The bridge keeps the last 20 PDFs in memory for the preview and drops them on exit.
- The tray application creates new local and operator tokens on every start and passes them
  only through the environment of the bridge process. They are never stored.
