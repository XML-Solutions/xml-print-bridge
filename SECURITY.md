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
  minutes or after five attempts. One in-memory session lasts eight hours.
  Press Enter in the interactive terminal to revoke it and issue a fresh code.
  Restarting clears browser sessions. Rotate the local token by restarting
  with a new secret. Revocation does not cancel accepted jobs.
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
  (GPLv3) builds pinned by SHA-256 in `windows/checksums.sh`. Rebuild it to
  ship their security updates.
- The tray application creates a new local token on every start and passes it
  only through the environment of the bridge process. It is never stored.
