# Harvest QuickTrack 1.5.0

A compact Windows widget for tracking time in Harvest. This independent client is built with native WPF and .NET Framework. The binary requires no Node, Rust, WebView or separate application server.

## Windows download

[Download the portable Windows x64 app](https://github.com/youssefammari/harvest-quicktrack/raw/refs/heads/v1.5.0/HarvestQuickTrack-1.5.0.exe) · [SHA-256 checksum](SHA256SUMS-1.5.0.txt)

The 1.5.0 download is an unsigned portable executable. Exit the existing public edition from the tray and run this file from a stable folder. The public edition uses the same local settings and saved credentials as 1.4.2. Avoid running both copies together.

Version 1.5 lets you select multiple Outlook events, assign them to one project and task, and set minutes per event. Each entry keeps its own date. The installer and update executables from older versions in this repository are for prior releases only.

![QuickTrack compact mode with sample data](screenshots/compact.png)

[Dark theme](screenshots/preview.png) · [Light theme](screenshots/light.png) · [Project reports](screenshots/report.png)

## Assign several calendar events at once

1. Open **Calendar**, choose a date range and search by event title or calendar name. To try this in demo mode, load a custom range from two days ago through today and search for `review`.
2. Check individual meetings or click **Select all** to select eligible results. **Clear** deselects them. Changing the event title search removes hidden selections. Reloading calendars or changing the date range clears the selection.
3. Click **Assign events** and choose one project and task. Type **120** in **Minutes each** to give every event two hours. Three meetings produce three separate two-hour entries, totaling six hours. Leave the field empty to keep each event’s duration.
4. Review the total, dates and notes. Each note starts with the meeting title and can be edited independently. Same-day meetings with identical titles include their start times to distinguish them. **Back** discards your assignment edits and keeps the selection.
5. Choose **Add entries to Harvest** or **Queue entries for Harvest**. Each event creates a separate entry on its original local date. After submission, check how many were added or are pending. If sync stops, return to the tracker and review pending entries before retrying.

![Selected search results](screenshots/batch-select.png)
![Review three meetings with 120 minutes each](screenshots/batch-review.png)

Only enter time actually worked. The minutes override accepts whole numbers from 1 through 1,440. On accounts that require timestamps, each meeting keeps its own start time and the shared minutes determine its end. Choose a shorter duration or handle the event separately if the interval reaches midnight. All-day events need explicit minutes on duration accounts. Handle all-day events on timestamp accounts and multi-day meetings individually. Future dates, cancelled meetings, and already added or pending occurrences cannot be selected.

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
2. Run **HarvestQuickTrack-1.5.0.exe** directly from a stable folder. Use one copy at a time.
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

This is an unsigned release candidate. 143 checks passed with simulated Outlook appointments and Harvest responses, including Windows UI checks, as did MSI administrative extraction and payload comparison. A normal install/uninstall cycle, live Outlook calendar collection, live company authentication, actual timesheet writes, startup after reboot and company endpoint security compatibility remain unverified.



## Project reports

In the expanded tracker, select **Reports** beside Sync. Select any past date or today, then choose Day, Week or Month. If you type the date, press Refresh. Current periods end today. Weeks follow the configured Harvest week start. Monthly totals cover calendar months. Each project bar represents its share of the period. Totals use recorded hours before billing adjustments, grouped by project ID across tasks.

**Download Excel report** opens a Save As window. The .xlsx includes three project summaries for the selected date and an Entries tab for the combined date range. The first and last few days may fall outside the month when a week crosses a month boundary. Entries include the client, project, task and hours. Notes and credentials are omitted. Reports are ordinary unencrypted files. Save them in an approved location. No Excel installation is required to export.

Reporting reads your Harvest time entries without posting pending changes. Sync first if you have offline work. Running entries are included as of the report timestamp. Refresh to update them. The last complete snapshot is protected in the local cache and can be reused offline if it covers the date range. On the connection screen, Preview reports with sample data lets you test downloads before sign-in.

## Local updater builds for 1.3 through 1.4.2

These instructions apply to locally built updater packages. Save edits and exit QuickTrack from the tray before running a local updater. Choose the original executable if it is not detected. Keep the account connected. The updater checks the original binary and refuses a mismatched edition. Portable updates retain the file name and save a backup beside it. Windows Installer installations use an in-place reinstall. Only the package and upgrade command were tested for MSI installations. Reopen the same shortcut and open Calendar to find the selection boxes.

Use the updater only with the matching public edition.

### Build the updater

After running build.ps1, run build-updater.ps1. The updater embeds the executable and MSI. Supply -Original with the path to an original 1.3, 1.4, 1.4.1 or 1.4.2 release executable to test portable replacement and rollback using disposable copies.