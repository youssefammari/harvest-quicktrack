# Harvest QuickTrack 2.1.0 preview

Adds a local meeting assistant to the existing Windows Harvest agent: offline ASR, versioned transcript editing, structured French/English report drafts, evidence review, approved document exports, optional OCR, model management and local benchmarks. Recorder improvements include pause/resume, synchronized source sidecars, quality profiles, device replacement while paused, custom areas/preview, hotkeys, storage guards and partial recovery. Exactly two recording modes remain: Audio Recording and Screen & Audio Recording.

[Download 2.1.0 preview bundle](https://github.com/youssefammari/harvest-quicktrack/releases/download/v2.1.0/HarvestQuickTrack-2.1.0-recording.zip) · [Setup and user guide](MEETING-ASSISTANT.md) · [Validation and limits](MEETING-VALIDATION.md) · [Recording guide](RECORDING.md)

Version 2.1.0 puts recording and reports on one page: **select a recording → Generate report → read/edit → tick “I have checked this report” → Save Word or Save PDF**. Device options, model setup, transcript/evidence tools and detailed history are under optional sections. Existing models, recordings and transcripts are reused, and the RAM preflight block remains removed.

Extract the complete ZIP, exit the older QuickTrack from its tray menu and run `HarvestQuickTrack.exe` or `Launch-QuickTrack.cmd`. Open **Record & report**. Existing models are reused; first-time model setup is under **Advanced (optional) → AI setup & model settings**. Select a recording, generate, read/edit, check the report and save Word/PDF. No model weights are bundled or downloaded automatically. See `START-HERE.txt` in the bundle.

AI is a preview: real multilingual/Darija accuracy and physical audio/headset behavior remain unverified. The application builds and automated codec/workflow tests pass; tests use synthetic content and local CLI test processes, not model-quality measurements. Optional ClickUp, MoulSot and AV1 execution are not enabled. The portable app is unsigned. Existing Harvest time tracking, bulk calendar modification/removal and multi-date manual time remain available.

[Previous recording release 1.9.0](https://github.com/youssefammari/harvest-quicktrack/releases/tag/v1.9.0) remains available independently.

A compact Windows widget for tracking time in Harvest. This independent client is built with native WPF and .NET Framework. The binary requires no Node, Rust, WebView or separate application server.

## Previous Windows version 1.8.0

[Download QuickTrack 1.8.0 for Windows x64](https://github.com/youssefammari/harvest-quicktrack/raw/refs/heads/v1.8.0/HarvestQuickTrack-1.8.0.exe) · [SHA-256 checksum](SHA256SUMS-1.8.0.txt)

[Source ZIP](https://github.com/youssefammari/harvest-quicktrack/archive/refs/heads/v1.8.0.zip) · [Release notes](RELEASE-NOTES.md) · [Previous version 1.7.0](https://github.com/youssefammari/harvest-quicktrack/tree/v1.7.0)

The portable app is unsigned. Exit your existing public edition from the tray and run the new executable from a stable folder. It uses the same per-user settings and credentials. The older installer and updaters in the repository belong to earlier versions.

In **Reports**, select **Under 8 hours** to find short days in a custom date range. The results show hours logged, time missing and an Excel download.

![QuickTrack compact mode with sample data](screenshots/compact.png)

[Dark theme](screenshots/preview.png) · [Light theme](screenshots/light.png) · [Project reports](screenshots/report.png)

## Find days under eight hours

1. In the expanded tracker, open **Reports** and select **Under 8 hours**.
2. Set **From** and **Through** to any dates through today. Both endpoints count. The default is the first of this month through today.
3. Choose whether to include days with no time and weekends, then select **Search dates**. The default includes zero-hour weekdays and excludes Saturday and Sunday. Change either switch to filter the loaded results without another request.
4. Compare **Logged** and **Missing** for each day. Times use hours and minutes, with seconds shown when needed. Select **Download Excel report** to save the filtered dates, durations and totals.

The search adds all your projects and tasks for each Harvest work date. It uses a fixed eight-hour threshold independent of your tracker goal. Exactly eight hours or more is excluded. Extra time on one date does not offset missing hours on another. For example, a 6h 30m day contributes 1h 30m to the shortfall. Holidays, leave and reduced schedules are not detected automatically. Review zero-hour dates accordingly.

Running time is captured when you search. Search again to refresh it. Unsynced changes are excluded. An offline result shows the timestamp of the saved snapshot and requires complete coverage of the date range. The search makes no changes to Harvest.

![Custom search with sample data](screenshots/under-hours.png)

### Add manual time to several work dates

1. Search **Under 8 hours**, then check the dates you want to record time on. Click a row to toggle its checkbox, or use **Select all** and **Clear**. Only visible results are selected. Filtering out a date removes it from the selection; changing the date range or leaving Reports clears the selection.
2. Select **Add to dates** and choose one project and task. Enter the notes and **Minutes each**. For example, 90 minutes across two selected dates creates two separate 1h 30m entries, totaling three hours. The report's missing time is not used as the amount.
3. On timestamp accounts, enter one same-day interval such as `09:00-10:30` instead of minutes. It applies independently on each selected date. Review the dates and total before saving. **Back** discards the draft and keeps your date selection.
4. Choose **Add entries to Harvest** or **Queue entries for Harvest**. Successful submissions refresh the report and remove dates that reach eight hours. If some entries remain pending, the old report and export are cleared; return to the tracker to sync and review, then search again. Matching saved or pending entries are blocked, including during sync.

Enter only time actually worked. Offline submissions use your cached assignments and the normal protected journal. Reports opened with sample data from the connection screen cannot submit to a real account. Demo mode writes only to its sample timesheet.

![Select dates for manual time](screenshots/under-select.png)
![Review manual time across selected dates](screenshots/under-manual.png)

## Assign several calendar events at once

1. Open **Calendar**, choose a date range and search by event title or calendar name. To try this in demo mode, load a custom range from two days ago through today and search for `review`.
2. Check individual meetings or click **Select all** to select eligible results. **Clear** deselects them. Changing the event title search removes hidden selections. Reloading calendars or changing the date range clears the selection.
3. Click **Assign events** and choose one project and task. Type **120** in **Minutes each** to give every event two hours. Three meetings produce three separate two-hour entries, totaling six hours. Leave the field empty to keep each event’s duration.
4. Review the total, dates and notes. Each note starts with the meeting title and can be edited independently. Same-day meetings with identical titles include their start times to distinguish them. **Back** discards your assignment edits and keeps the selection.
5. Choose **Add entries to Harvest** or **Queue entries for Harvest**. Each event creates a separate entry on its original local date. After submission, check how many were added or are pending. If sync stops, return to the tracker and review pending entries before retrying.

![Selected search results](screenshots/batch-select.png)
![Review three meetings with 120 minutes each](screenshots/batch-review.png)

Only enter time actually worked. The minutes override accepts whole numbers from 1 through 1,440. On accounts that require timestamps, each meeting keeps its own start time and the shared minutes determine its end. Choose a shorter duration or handle the event separately if the interval reaches midnight. All-day events need explicit minutes on duration accounts. Handle all-day events on timestamp accounts and multi-day meetings individually. Future dates, cancelled meetings, and already added or pending occurrences cannot be selected.

## Modify or remove added calendar entries

1. Open **Calendar** and load the events. Set **Action** to **Modify added** or **Remove added**. Check individual events marked **Added**, or use **Select all** for the eligible results. Changing the action clears the selection.
2. Select **Modify events** to review the saved Harvest notes, dates, assignments and durations. Edit notes independently. Leave project/task and **Minutes each** blank to keep each entry's saved values, or choose one assignment and/or minutes override for all selected entries. On timestamp accounts, a minutes override keeps each saved Harvest start time.
3. Select **Update entries in Harvest** to change the existing entries. Their Harvest IDs and calendar links are kept; no replacement entries are created. **Back** discards the draft and keeps the selection.
4. For removal, select **Remove events**, review the saved entries, then select **Remove entries from Harvest** and confirm. This deletes the Harvest time entries. The Outlook appointments remain. A confirmed deletion clears the local import receipt so the event can be added again.

Only events linked by this device's import receipts can be managed this way. Pending, locked and running entries cannot be selected. Online review fetches each saved entry, including older dates outside the tracker cache. Offline review requires a cached entry; changes are queued and checked against the saved Harvest version before syncing. A changed, locked or running server entry pauses the queue for review. A connection failure can leave only part of the selection completed; check the result counts and pending actions before retrying. Calendar filters and selection rules also apply to these actions.

![Select added entries for modification](screenshots/batch-manage-select.png)
![Review changes to added entries](screenshots/batch-modify.png)
![Review entries for removal](screenshots/batch-remove.png)

## Built-in descriptions

Choose a project and task. Select **Improve notes** for a task or Outlook event, or **Manual meeting** for an unscheduled call. Type a title and optional key points. The suggestion updates in the same form. It works immediately offline, including in demo mode.

For example, enter “weekly sync - Cloud security” with “reviewed access controls” and “2 approvals pending” on separate lines. The suggested note reads “Weekly check-in — Cloud security. Reviewed access controls. 2 approvals pending.”

- Professional retains the title and points. Short keeps only the title. Technical includes the assigned task. Client-facing expands selected abbreviations in the key points.
- English and French control the recognized activity labels. Other details remain in the original language. The built-in writer uses examples and rules. It cannot translate arbitrary prose, infer decisions or summarize a conversation.
- Check the suggestion, edit it if needed, then select **Use description**. To resume automatic wording after editing, clear the suggestion and change a point. Cancel discards the draft. A new manual meeting continues to the time form. Review the date and duration before saving. Outlook keeps its selected date and assignment.
- No draft starts a timer or submits time. Accepted notes are included only when you save or start tracking. The built-in writer uses no network, external application, API key or separate model.

## Optional generative model

For free-form rewriting, enable **Show optional AI model setup** in Preferences, save and reopen **Improve notes**. The separate, optional model requires a one-time 1.15 GB download. The built-in writer works with this option off. The advanced model uses [llama.cpp for Windows](https://github.com/ggml-org/llama.cpp/releases/tag/b13808) with [Qwen2.5 1.5B](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF). Follow company software policies. The setup validates the downloads and runs the model locally. It uses your entered text, selected project and task names, style and language. Check generated text for errors. Exit the app and remove only the LocalAI subfolder from the data directory below to remove the model. Model outputs were simulated during testing.

## Outlook calendar

1. Open **classic Outlook for Windows** with the profile you want. QuickTrack uses Windows PowerShell 5.1 and starts with the default calendar. New Outlook alone is unsupported.
2. Click **Calendar** beside Reports. Choose Today, Week, Month or Custom. Both custom dates are inclusive. Click **Load events** after picking custom dates. Weeks follow the configured Harvest week start. **View Outlook calendar** on the connection screen lets you check the calendar before linking Harvest.
3. Pick an occurrence and select its project and task. Review the date, time worked and notes. The subject is copied into notes and can be edited or removed. Outlook and Windows should use the same local time as your Harvest profile.
4. Choose **Add to Harvest** to submit a completed time entry, or **Queue for Harvest** when offline. Return to the tracker to retry pending changes. An active timer keeps running independently.

### Filter calendars and events

Use **Calendar name** to select an Outlook calendar by its full display name or any part of it. For example, type `team` and press **Enter** or **Load events**. QuickTrack reads all matching calendars in the Outlook calendar navigation pane that your profile can access. The calendar name is shown on each row. An empty name reads only your default calendar. The × button beside the field restores the default and reloads the date range.

Use **Event title** to search the collected meeting titles as you type. For example, `arch` finds “Cloud architecture review”. This search runs on your computer without reloading Outlook. The × button beside the title shows all collected events.

Both searches ignore capitalization and accents and treat wildcard characters literally. You can combine them and switch between Today, Week, Month and Custom. Going back from a meeting or saving an entry keeps your filters. Leaving the calendar view clears the filters and cached calendar results. Filter text and calendar names are excluded from Harvest writes.

If you cannot find a shared calendar, open classic Outlook with the correct profile, verify that it is listed in Calendar and that you have read access, then retry. If some calendars are unavailable, QuickTrack flags the incomplete results. In preview mode, search for `team` to try the two sample calendars.

![Calendar filters on sample events](screenshots/calendar-filter.png)

Future dates and cancelled meetings are view-only. All-day events require an explicit amount. For overnight or multi-day meetings, select each work date separately. The app suggests just the portion on that date. Use minutes for duration accounts and a local start/end interval for timestamp accounts. Review elapsed time for in-progress meetings.

Reading the calendar does not change appointments. The organizer stays local. Only the reviewed notes, date, hours or times, and project/task IDs are submitted. Calendar contents are held in memory while the view is open. The protected local cache stores queued entries, time records and an occurrence fingerprint mapped to the submitted entry ID. Repeated imports are blocked on this device. Deleting the entry through QuickTrack clears its receipt. If you remove an entry directly on Harvest, use Add time to replace it after checking the timesheet.

If the calendar cannot load, open classic Outlook and resolve any sign-in or security prompt. If your organization restricts COM automation or PowerShell, contact your administrator. A request stops after 60 seconds or 5,000 items. Select a shorter custom range if needed. Preview mode uses fictional appointments.

[Calendar preview](screenshots/calendar.png) · [Assign an event](screenshots/assign.png)

## Quick start

Build locally on Windows with Windows PowerShell. Run `.\build.ps1` in the repository root. The portable executable and MSI appear in `dist`. Try the sample workspace with `.\dist\HarvestQuickTrack.exe --demo`. No Harvest login is needed for this preview.

## Install and connect

1. Use a Windows 10 or 11 x64 PC with .NET Framework 4.8 or later. The files are unsigned. Follow your company’s software approval and personal access token policies before running them.
2. Run **HarvestQuickTrack-1.8.0.exe** directly from a stable folder. Use one copy at a time.
3. In the wizard, open [Harvest developer settings](https://id.getharvest.com/developers) and create a personal access token if your organization permits it. Leave Account ID blank for automatic discovery and paste the token into the app. If prompted, enter the numeric Harvest account ID for your workspace. Keep the token private. Press **Verify and connect**. If the company blocks tokens, consult your Harvest administrator.
4. Ensure the Windows date, time zone and Harvest profile time zone agree. Verify assignments and totals. Start and stop a legitimate work session, then use Sync to confirm the entry. No ongoing browser session is required.

For a disconnected sample, run `.\HarvestQuickTrack.exe --demo` from PowerShell. Demo changes stay in memory. Global shortcuts are disabled in preview.

## Appearance and controls

Drag the header to move. The red button exits the app, yellow hides it in the tray, and green toggles compact mode on the tracker or returns from a secondary view. The chevron also toggles details. The pin controls always-on-top.

Open the gear for Preferences. Switch between light and dark appearances and adjust Window transparency from 0% to 50% with a live preview. The default is 24%. Only the background is translucent. Desktop content remains visible without blur. Choose Save preferences to keep the changes.

## Track time

- Open **Quick start** and select an assignment. The menu places starred project/task pairs first, then recent tasks and remaining assignments. Selecting another task while tracking switches timers. From compact mode expand with the chevron first.
- For an activity description, select client/project and task separately, enter notes and use **Start timer**. Star the selected combination for next time. The large orange control always stops the current timer when one is active.
- Select **Add time**, choose today or an earlier date and enter decimal hours (1.5 for 90 minutes) or a same-day interval (09:00-10:30) as directed by your account. Use the pencil or trash icon on today’s unlocked, stopped entries. Deletion requires confirmation. Past entries contribute to this week’s total but the list shows today only.
- Drag the header to move. Pin toggles always-on-top. Minimize hides to the tray. Left-click the tray icon to restore or right-click to exit. Exiting the app leaves a running timer in place.
- **Ctrl + Alt + H** shows or hides the widget. **Ctrl + Alt + T** starts or stops from the tracking screen, including while minimized. Check Preferences if another program owns a shortcut.
- The gear opens theme, daily goal, startup and two-hour reminders. Windows notification settings apply. Enable startup to reopen and recover at sign-in.

## Connectivity and recovery

The first connection requires internet access. The app then uses a protected assignment and time cache. It normally polls every 45 seconds while the tracking panel is active, including in the tray. Sync requests an immediate refresh. If company settings are restricted, check Preferences. Member defaults are Monday and decimal hours. Change them to match Harvest before adding time. Totals include pending work and may differ from rounded reports.

Offline starts stay local until stopped, even if the connection returns sooner. Stopping creates a completed entry for upload, with a one-minute minimum for local durations. Avoid tracking the same time on a second device. For start/end accounts keep local intervals within one day. If a server timer is stopped offline it can remain running on other devices until reconnection. QuickTrack tries to correct the stop time when it syncs.

**Review** appears under Today’s entries for pending actions. Safe requests retry automatically. An ambiguous delivery, stale edit or duplicate match pauses the queue. Check the refreshed timesheet before discarding the local action. For an older date or an uncertain write you may need to check [Harvest](https://id.getharvest.com/). Discarding never reverses a change already applied by Harvest. If a change is missing, re-enter it after confirming. Check project permissions, required notes, locked dates and connectivity for repeated rejections. Replace expired credentials in Preferences.

## Data and removal

The token is in Windows Credential Manager under Harvest QuickTrack/Personal. The user-scoped DPAPI cache and a small diagnostic log live under `%LOCALAPPDATA%\Harvest QuickTrack Personal`. Logs contain UTC timestamps with HTTP codes or error categories. Never send your token, cache or private timesheet details in support tickets.

Before removing the app, finish local tracking, sync pending changes, disable startup and use **Disconnect and clear cached data** to clear the local credential and reset the workspace. Exit from the tray and uninstall from Windows Settings or remove the portable executable. Uninstall alone preserves the credential and cache. Revoke an unused token in Harvest.

## Build and test

Extract the source ZIP. From Windows PowerShell in that folder run `.\build.ps1` under your organization’s script execution policy. It uses the in-box Framework64 compiler, Windows Installer COM and makecab. Outputs go to dist. The build compiles and runs Tests.exe with simulated HTTP, encrypted test files and rendered sample views. The optional `.\Tests.exe --shell` also opens an invisible preview and briefly initializes a tray icon. Tests use no company credentials. See Architecture.md and API.md.

This is an unsigned release candidate. Automated checks passed with simulated Outlook appointments and Harvest responses, including Windows UI checks, as did MSI administrative extraction and payload comparison. A normal install/uninstall cycle, live Outlook calendar collection, live company authentication, actual timesheet writes, startup after reboot and company endpoint security compatibility remain unverified.



## Project reports

In the expanded tracker, select **Reports** beside Sync. Select any past date or today, then choose Day, Week or Month. If you type the date, press Refresh. Current periods end today. Weeks follow the configured Harvest week start. Monthly totals cover calendar months. Each project bar represents its share of the period. Totals use recorded hours before billing adjustments, grouped by project ID across tasks.

**Download Excel report** opens a Save As window. The .xlsx includes three project summaries for the selected date and an Entries tab for the combined date range. The first and last few days may fall outside the month when a week crosses a month boundary. Entries include the client, project, task and hours. Notes and credentials are omitted. Reports are ordinary unencrypted files. Save them in an approved location. No Excel installation is required to export.

Reporting reads your Harvest time entries without posting pending changes. Sync first if you have offline work. Running entries are included as of the report timestamp. Refresh to update them. The last complete snapshot is protected in the local cache and can be reused offline if it covers the date range. On the connection screen, Preview reports with sample data lets you test downloads before sign-in.

## Legacy updater builds

The updater scripts retained in this repository target version 1.6.0. They do not package this release. For 1.8.0, exit QuickTrack from the system tray and run the new portable executable from a stable folder. Existing per-user settings and credentials are retained. Only the portable executable and source are published for this version.
