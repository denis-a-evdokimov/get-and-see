# Desktop interface

`get-and-see-gui.exe` is the Windows WPF interface for the same transfer engine used by the CLI.

## Pages

- **Transfer:** choose an archive, layout, SHA-256 verification, AFC read timeout, or dry-run; monitor both
  total and current-file progress, throughput, ETA, counts, and the structured event log.
- **Archive:** view file/byte totals, media-type distribution, devices, recorded layout, last run, and
  recent run history. This page uses a read-only SQLite connection.
- **Search:** filter the completed manifest by calendar date, media type, camera, size, and GPS. Results
  are virtualized and can be revealed safely in Explorer.
- **Reorganize:** preview deterministic PC-side moves, collision suffixes, and already-placed files before
  explicitly confirming a resumable layout migration.
- **Settings:** switch System/Light/Dark theme and Turkish/English language immediately.

## Worker isolation and cancellation

The GUI launches itself with the private `--worker` switch. The first stdin line is a versioned JSON
request; stdout contains JSON Lines transfer events, while stderr is diagnostic only. Destination and
options are sent over stdin, never command-line arguments. Stop sends a cancellation message. If the
worker does not settle within five seconds, its process tree is terminated. The SQLite journal and
`.partial` staging design make the next run resumable.

Only interface preferences, window size, the last destination, and advanced copy options are stored in
`%LocalAppData%\get-and-see\settings.json`. Device identifiers, GPS data, media rows, and run history stay
inside the selected archive journal.
