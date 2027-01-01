# Security and privacy

Please report security issues privately through [GitHub's vulnerability reporting page](https://github.com/felirami/TrayScope/security/advisories/new) when available. If that page is unavailable, open an issue asking for a private contact channel without including sensitive details.

## Boundaries

- TrayScope starts with the caller's privileges. Use **Use basic monitoring** or launch with `--basic` to skip the built-in CPU reader. A normal launch of the dashboard can stay unelevated while a separate copy of the same EXE reads CPU sensors with user-approved administrator access.
- The reader only accepts sample and shutdown signals. It checks the parent process path and session, then publishes numeric CPU readings through a bounded local memory mapping restricted to the user and administrators. It exits when the parent exits. It has no interface for reading arbitrary hardware addresses, receiving paths or changing fan settings.
- The optional CPU reader uses [BlackSharp.Driver](https://github.com/Blacktempel/BlackSharp.Driver) to load the embedded, Microsoft-signed HAWK kernel driver through an on-demand service. Kernel software has system-level access. Review [the pinned packages](sensors.lock.json) and [their sources](THIRD-PARTY-NOTICES.txt) before enabling it. Keep Memory Integrity, driver blocklists and antivirus protections enabled. Use basic monitoring if Windows blocks access.
- Normal exit closes the reader and requests removal of the temporary driver service and file when TrayScope created them. It leaves a pre-existing HAWK installation intact. Crashes, driver errors and other active clients can prevent cleanup. TrayScope creates no login task or automatic startup entry.
- The optional Legion fan controls still need the dashboard itself to run as administrator. If you explicitly run the entire app elevated, the file picker, log writer and built-in sensor run at that level. Use trusted local files in a dedicated, protected location. Return to a normal launch when done.
- There is no remote endpoint, update client, account or analytics uploader. The application loads sensor dependencies from its own executable. Only building from source requires fetching the pinned packages or supplying an offline package directory.
- External sensor values are for display and warnings only. A temperature reading cannot trigger a power plan or fan change. Never use this software as a substitute for firmware thermal protections.
- Treat locally saved recordings as private. They include activity patterns and timestamps. Process and peripheral names appear in local views but stay out of CSV output.
- The TrayScope executable is unsigned. Release packaging checks the embedded driver signature and the SHA-256 hashes of all bundled libraries. Verify hashes against the release and review or build the source when provenance matters. A checksum alone does not establish who wrote the software.
