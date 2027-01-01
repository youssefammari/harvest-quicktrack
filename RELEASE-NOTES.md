# QuickTrack 1.7.0

Calendar now supports Modify added and Remove added for multiple imported events. Select the action, check events marked Added and review the linked Harvest entries. Edits preserve existing IDs and saved values by default. Removal requires confirmation and leaves Outlook appointments in place.

Pending, locked and running entries are blocked. Older entries load by their saved Harvest ID. Offline changes use the protected journal and version checks. Successful deletion clears the local receipt; interrupted groups retain only unfinished changes.

Validation: application and test builds passed with 223 automated assertions, including simulated Harvest requests, interruption/recovery, offline behavior and rendered WPF views. Live company authentication, live Outlook collection and live timesheet writes were not tested. The portable executable is unsigned.

Exit any running QuickTrack from the tray, then run HarvestQuickTrack-1.7.0.exe. Verify the file against SHA256SUMS-1.7.0.txt. Per-user settings and credentials are retained.
