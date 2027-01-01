# Harvest API v2 integration

## Authentication and identity

The setup wizard uses a [Harvest personal access token](https://help.getharvest.com/api-v2/authentication-api/authentication/authentication/) and numeric account ID. Automatic lookup calls https://id.getharvest.com/api/v2/accounts with the bearer token and no account header. It filters for Harvest accounts. The timesheet HTTPS origin is https://api.harvestapp.com/v2/. Authorization uses the Bearer scheme. Requests also send Harvest-Account-Id and a QuickTrack User-Agent. Redirects and cookies are disabled. No token is included in URLs, logs or the workspace. Saving a new token follows identity and assignment checks.

- [GET company](https://help.getharvest.com/api-v2/company-api/company/company/) reads the company domain, week_start_day and wants_timestamp_timers. For a 403 or 404 the client checks the account ID against Harvest ID. Member settings are then editable in Preferences.
- [GET users/me](https://help.getharvest.com/api-v2/users-api/users/users/) identifies the authenticated user. Cached changes are bound to this user. A different profile requires disconnecting first.
- [GET users/me/project_assignments](https://help.getharvest.com/api-v2/users-api/users/project-assignments/) requests active assignments and filters active task links. The menu pairs each client and project with its tasks. Assignments refresh every 20 minutes and on explicit Sync.
- [GET time_entries](https://help.getharvest.com/api-v2/timesheets-api/timesheets/time-entries/) is scoped to user_id. A rolling 15-calendar-day range covers recent tasks, today and week-to-date. A separate is_running=true query includes older running timers. Pagination follows next_page on the same host.

## Writes

POST time_entries sends project_id, task_id, spent_date and notes. For a new running timer the app omits duration and end time. For manual or completed work it includes hours or started_time and ended_time according to company settings. Starting again creates a new session. Switching stops the current timer before starting a different assignment.

PATCH time_entries/{id}/stop stops the active timer. An offline stop can require a second PATCH to time_entries/{id} to reconcile hours or ended_time. Edits use the same resource with project, task, date, notes and duration or interval. DELETE time_entries/{id} follows explicit user confirmation. GET time_entries/{id} checks updated_at before mutating an existing record.

## Delivery semantics

The client persists pending actions before transmission. On creation it checks for running timers or matching completed entries, including previous dates. Each write is marked sent before HTTP dispatch. On success the journal is updated and a snapshot is fetched. A failure before dispatch can retry. Uncertain delivery blocks replay until manual review. Serial execution and duplicate comparisons reduce risk but cannot guarantee exactly-once delivery across independent devices.

Requests time out after 15 seconds. A 401 prompts credential replacement, 403 indicates access restrictions, 422 calls for data review and 429 delays requests using Retry-After seconds or a two-minute fallback. Network and service errors retain local state. Response bodies are excluded from diagnostic logs.

## Verification scope

Tests.cs uses a custom HttpMessageHandler to exercise the real HTTP client, request bodies, pagination and synchronization logic. No live API is called in test or preview mode. For a controlled acceptance run, compare account totals, check timer visibility on another authorized client, verify stop and edit, then confirm deletion only for an authorized disposable record. Repeat offline, restart the app and confirm a single uploaded entry after reconnection.



## Project reports

Reports use GET time_entries scoped to the verified user. The inclusive range is the union of the selected calendar month and week, capped at today. Each page is fetched before replacing the encrypted snapshot. ProjectReport removes repeated entry IDs, separates projects by ID, and snapshots active timers at a single instant. Reports.cs contains the view, data model and aggregation. ExcelExport.cs generates a four-sheet XLSX archive with typed detail cells and cached Excel formulas, using the framework compression library.

## Calendar time entries

OutlookCalendar.ps1 runs as an embedded resource in a short-lived Windows PowerShell STA. It sorts each selected calendar by Start, expands recurring appointments and restricts results to those overlapping the requested half-open date range. The inclusive end date in the UI is converted to the next midnight. Calendar.cs parses JSON, prepares a per-date change and computes a local fingerprint for the occurrence and work date. CalendarView.cs handles selection and submission. No Graph or Exchange credentials are collected.

The Calendar button reads only. The explicit save action uses the same personal time entry endpoint, journal, duplicate preflight and uncertainty handling as manual registration. The search fields, calendar name, organizer, appointment ID and local fingerprint are excluded from the HTTP payload. Tests replace only the COM collection in the embedded script and use mocked HTTP responses.

## AI-assisted notes

Draft generation makes no Harvest API request. The project and task are used as local context. Once approved, the draft enters the existing notes field. Only the ordinary user-initiated timer, manual save or calendar submission can include it in a Harvest write. The model cannot set IDs, dates, durations, or API operations. Local AI installation uses independent HTTPS downloads without Harvest credentials.

## Multiple event submission

QuickTrack validates every selected occurrence before writing the group to the local queue. Each entry has its own calendar key, local spent_date, notes and duration. For duration accounts 120 minutes becomes 2 hours per entry. For timestamp accounts each event uses its own started_time and a calculated ended_time. The review total is never sent as the duration of an individual entry.

A single local save persists the group before synchronization. A failed local save rolls back the additions in memory. The normal synchronization loop checks for existing entries on each date before sending a separate POST for that event. Each acknowledged import has its own receipt. The remote writes are independent. A connection failure can leave part of a group pending. The existing uncertain-delivery safeguard prevents automatic replay of an unconfirmed POST. Review unresolved entries in the tracker.

## Multiple event modification and removal

The Calendar action selector limits selection to new events or saved import receipts. For modification and removal, online review reads each receipt's ID with GET time_entries/{id}; offline review uses the cached entry. The review uses saved Harvest notes, spent_date, assignment, duration and updated_at, rather than rebuilding those values from the Outlook appointment. A blank edit assignment or minutes override preserves the existing values. Timestamp overrides retain the saved start time.

CalendarBatch creates edit or delete changes with the original ID, version and local calendar fingerprint. The entire plan is validated and persisted to the normal journal before sync. Modifications use PATCH time_entries/{id}, removals use DELETE time_entries/{id}. Sync checks the current server version and blocks locked or running entries before either operation. Successful edits keep the receipt; only acknowledged deletion removes it. Pending edits/removals display Pending and cannot be selected again. Completion counts come from remaining journal changes, so an existing import receipt cannot falsely count a pending modification as complete. Interrupted groups follow the existing retry and uncertain-delivery rules.

## Under-eight-hour report

The date search reads GET time_entries with the verified user_id and inclusive from and to filters. It paginates the entire selection in consecutive windows of up to 365 dates. Each nonzero entry ID counts once. All projects and tasks contribute to the sum of recorded hours by spent_date. Running time uses the same snapshot calculation as project reports. No local queue is flushed. The client never creates a time entry from the missing hours.

The most recent complete search stores daily totals, dates with running timers, range and capture time in the encrypted workspace. Partial requests do not replace this snapshot. Network failures can use a complete daily search or project report snapshot covering every selected date. An uncovered range requires a connection. Authentication and permission errors remain visible.

The result list supports multiple selected work dates. UnderManualView.cs opens a separate explicit manual-entry form with a shared assignment, notes and amount. ManualDayBatch.cs validates every selected date and constructs one ordinary add change per date. It never infers worked time from the missing-hours calculation and creates no calendar receipts. Duration accounts use whole minutes; timestamp accounts use the same reviewed same-day interval on every selected date. Duplicate dates and matching saved or pending entries are rejected before enqueueing.

The entire manual plan is journaled in one local save with rollback on persistence failure, then uses the normal duplicate preflight and individual POST time_entries requests. Successful completion searches the report again. Pending or interrupted submissions clear stale results and exports and show acknowledged versus pending counts. Back discards only the draft; filtering preserves visible selected dates and removes hidden ones. Changing the date range or leaving Reports clears the selection and draft. Sample reports outside demo mode cannot submit entries.
