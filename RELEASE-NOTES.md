# QuickTrack 1.8.0

Includes the calendar bulk edit/remove functionality from 1.7.0.

Under 8 hours now allows selection of multiple work dates. Use Select all or individual rows, choose Add to dates, and review a shared project/task, notes and time worked. Each selected date receives its own normal Harvest time entry. Timestamp accounts use one same-day start/end interval for each date. The missing-hours calculation never supplies the worked amount automatically.

Successful submissions refresh the report. Pending or interrupted submissions clear stale totals and exports and show completed versus pending counts. Back discards the draft; filters remove hidden selections. Matching saved or queued entries are blocked, and failed local saves roll back the whole group.

Validation: application and test builds passed with 268 automated assertions, including simulated Harvest requests, recovery after interruption, failed persistence, offline submission and rendered WPF views. Live company authentication, live Outlook collection and live timesheet writes were not tested. The portable executable is unsigned.

Exit any running QuickTrack from the tray, then run HarvestQuickTrack-1.8.0.exe. Verify the file against SHA256SUMS-1.8.0.txt. Per-user settings and credentials are retained.
