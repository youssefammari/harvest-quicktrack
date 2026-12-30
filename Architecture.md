# Harvest QuickTrack

The desktop process uses WPF on the Windows .NET Framework 4.8 runtime. A transparent borderless window hosts a rounded dashboard, animated details panel and first-run connection form. The title strip drags the window. A notification icon and a native hotkey hook provide access while hidden. A session mutex prevents duplicate widgets.

- Widget.xaml defines the visual hierarchy, shared controls and theme resources.
- Desktop.cs owns navigation, timers, keyboard and system integration. One dispatcher serializes actions. Network calls yield to the dispatcher.
- Harvest.cs owns authenticated, user-scoped Harvest API v2 calls and pagination.
- Sync.cs models assigned tasks, remote snapshots, local timers and pending changes. A durable journal separates local acceptance from remote acknowledgement.
- Windows.cs handles Credential Manager and atomic user-protected storage.
- package.ps1 installs an embedded executable under the Windows user profile.
- Tests.cs exercises the same service and sync code using a simulated HTTP handler. Preview mode uses synthetic data only.

Data flow follows user action → durable intent → remote check → mutation → reconciliation. A write with uncertain delivery must be reviewed before any retry that could duplicate work. A locally started offline timer records wall time until stopped. The resulting duration or interval can then be posted safely.

## Local descriptions

DescriptionView.cs places one inline editor directly in the task card or event form. InlineWriter.cs uses a bilingual example vocabulary with a nearest-neighbor classifier for short activity labels and formatting rules for details. Free text stays local. Hand edits take precedence over automatic suggestions. Applying returns only the reviewed text. A new manual meeting opens the existing date and amount editor. The project, selected event and time fields remain outside the model's control. The editor ignores late results after cancellation. Style and language indices are saved with the protected workspace.

For optional generative rewriting only, Descriptions.cs downloads pinned HTTPS files with a separate unauthenticated client after confirmation. Files are checked by length and SHA-256. Generation verifies the files, extracts the native runtime into a unique run folder and invokes llama-completion on the CPU. It passes UTF-8 input over a random named pipe after verifying the reader process ID. No model server is opened. Child output is captured in memory and diagnostics are discarded. The timeout is two minutes for generation and 45 minutes for setup.

Tests simulate downloads and AI outputs and use a native Windows binary file reader in a child process for the pipe. They do not evaluate the model itself.

## Calendar filters

CalendarView.cs keeps both inputs in memory for the current calendar session. Changing the calendar query invalidates old rows. The reader passes the name as a process environment variable, keeping user text out of the PowerShell code, command line and Outlook date restriction. Blank queries preserve the original default calendar path. For named calendars the reader uses Outlook navigation display names and compares literal substrings ignoring case and diacritics. It resolves matching folders once per store and folder ID. See [NavigationFolder.DisplayName](https://learn.microsoft.com/en-us/office/vba/api/outlook.navigationfolder.displayname) and [Folder.GetExplorer](https://learn.microsoft.com/en-us/office/vba/api/outlook.folder.getexplorer).

The reader discards partial rows from a failed folder, reports unavailable sources, and limits the total to 5,000 appointments. Event title filtering reuses in-memory row controls and original occurrences. A full list refresh after saving rebuilds badges. Neither query affects the import fingerprint or the Harvest request. The automated tests use a simulated Outlook object model and synthetic appointments.

## Batch calendar assignment

BatchView.cs manages selection, scope, preview and submission. CalendarBatch.cs validates times, notes and per-occurrence identity, then prepares normal Change objects. Only eligible appointments in the current results may enter the review. The selected task and duration override are shared, while each date and note comes from its own event. BatchTests.cs covers filtered selection, per-date writes, timestamp handling, duplicates, offline persistence and interrupted sync with synthetic data. No live timesheets are needed.

## Days under eight hours

UnderHours.cs aggregates time entries by work date and filters the complete calendar range at a fixed eight-hour threshold. The sum is compared before display rounding. Missing days can be included even when no time entries exist. UnderHoursView.cs provides the Reports subview and virtualized list. A shared workbook writer creates a one-sheet Excel export with typed dates and durations, formulas for remaining hours and cached totals. Days without entries, weekends and running time use the same rules for the view and export. UnderHoursTests.cs exercises interval boundaries, cache coverage, pagination and the UI with synthetic data.
