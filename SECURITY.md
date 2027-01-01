# Security and privacy

Please report security issues privately through [GitHub's vulnerability reporting page](https://github.com/felirami/TrayScope/security/advisories/new) when available. If that page is unavailable, open an issue asking for a private contact channel without including sensitive details.

## Boundaries

- The public executable uses an as-invoker manifest. Ordinary monitoring needs no administrator privileges. The supported Legion fan interface requires a user-approved elevated instance. When elevated, the entire process, including its file picker and log writer, runs with that access. Use files you trust, run from a protected location and return to a standard instance when done.
- The application does not install a service or kernel driver, change startup settings or require a network account. No remote endpoint, update client or analytics uploader is included. Optional sensor applications have their own security and privacy policies.
- External sensor values are for display and warnings only. A temperature reading cannot trigger a power plan or fan change. Never use this software as a substitute for firmware thermal protections.
- Treat locally saved recordings as private. They include activity patterns and timestamps. Process and peripheral names appear in local views but stay out of CSV output.
- Releases are unsigned. Verify hashes against the release and review or build the source when provenance matters. A checksum alone does not establish who wrote the software.
