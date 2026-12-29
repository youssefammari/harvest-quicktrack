# Harvest QuickTrack 1.3

A compact Windows widget for tracking time in Harvest. This independent client is built with native WPF and .NET Framework. The binary requires no Node, Rust, WebView or separate application server.

![QuickTrack compact mode with sample data](screenshots/compact.png)

[Dark theme](screenshots/preview.png) · [Light theme](screenshots/light.png) · [Project reports](screenshots/report.png)

## Windows downloads

**Already on 1.2?** [Download the offline updater](https://github.com/youssefammari/harvest-quicktrack/raw/refs/heads/main/QuickTrack-Update-1.2-to-1.3.exe) · [Upgrade instructions](#upgrade-from-12)

[Portable EXE](https://github.com/youssefammari/harvest-quicktrack/raw/refs/heads/main/HarvestQuickTrack-1.3.0.exe) · [MSI installer](https://github.com/youssefammari/harvest-quicktrack/raw/refs/heads/main/QuickTrackSetup.msi)

The Windows x64 downloads are unsigned. The portable file is named `HarvestQuickTrack-1.3.0.exe`. Local builds use `HarvestQuickTrack.exe`.

| File | SHA-256 |
| --- | --- |
| EXE | `0B3D6D9425A9DE1C9D50507367CA1E7F760708E339DE2AD4DA91FAA10FDDAA76` |
| MSI | `F6526AB60DFF166D1C774C9DFA8CBD27D7A4D6E33DAACE2953857DD239EE469C` |
| Updater | `D94159D8663267E988750CC6C89CD2FE065C44D6F0224AF485EE2ECCDA2CB46C` |

## Outlook calendar in 1.3

1. Open **classic Outlook for Windows** with the profile you want. This feature uses its default calendar and Windows PowerShell 5.1. New Outlook alone is unsupported.
2. Click **Calendar** beside Reports. Choose Today, Week, Month or Custom. Both custom dates are inclusive. Click **Load events** after picking custom dates. Weeks follow the configured Harvest week start. **View Outlook calendar** on the connection screen lets you check the calendar before linking Harvest.
3. Pick an occurrence and select its project and task. Review the date, time worked and notes. The subject is copied into notes and can be edited or removed. Outlook and Windows should use the same local time as your Harvest profile.
4. Choose **Add to Harvest** to submit a completed time entry, or **Queue for Harvest** when offline. Return to the tracker to retry pending changes. An active timer keeps running independently.

Future dates and cancelled meetings are view-only. All-day events require an explicit amount. For overnight or multi-day meetings, select each work date separately. The app suggests just the portion on that date. Use minutes for duration accounts and a local start/end interval for timestamp accounts. Review elapsed time for in-progress meetings.

Reading the calendar does not change appointments. The organizer stays local. Only the reviewed notes, date, hours or times, and project/task IDs are submitted. Calendar contents are held in memory while the view is open. The protected local cache stores queued entries, time records and an occurrence fingerprint mapped to the submitted entry ID. Repeated imports are blocked on this device. Deleting the entry through QuickTrack clears its receipt. If you remove an entry directly on Harvest, use Add time to replace it after checking the timesheet.

If the calendar cannot load, open classic Outlook and resolve any sign-in or security prompt. If your organization restricts COM automation or PowerShell, contact your administrator. A request stops after 60 seconds or 5,000 items. Select a shorter custom range if needed. Preview mode uses fictional appointments.

[Calendar preview](screenshots/calendar.png) · [Assign an event](screenshots/assign.png)

## Quick start

Build locally on Windows with Windows PowerShell. Run `.\build.ps1` in the repository root. The portable executable and MSI appear in `dist`. Try the sample workspace with `.\dist\HarvestQuickTrack.exe --demo`. No Harvest login is needed for this preview.

## Install and connect

1. Use a Windows 10 or 11 x64 PC with .NET Framework 4.8 or later. The files are unsigned. Follow your company’s software approval and personal access token policies before running them.
2. Run **QuickTrackSetup.msi** and launch **Harvest QuickTrack** from Start. The installer targets the current user under `%LOCALAPPDATA%\Programs\Harvest QuickTrack`. Alternatively run **HarvestQuickTrack.exe** directly from a stable folder. Use one copy at a time.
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

This is an unsigned release candidate. 59 checks passed with simulated Outlook appointments and Harvest responses, including Windows UI checks, as did MSI administrative extraction and payload comparison. A normal install/uninstall cycle, live Outlook calendar collection, live company authentication, actual timesheet writes, startup after reboot and company endpoint security compatibility remain unverified.



## Project reports

In the expanded tracker, select **Reports** beside Sync. Select any past date or today, then choose Day, Week or Month. If you type the date, press Refresh. Current periods end today. Weeks follow the configured Harvest week start. Monthly totals cover calendar months. Each project bar represents its share of the period. Totals use recorded hours before billing adjustments, grouped by project ID across tasks.

**Download Excel report** opens a Save As window. The .xlsx includes three project summaries for the selected date and an Entries tab for the combined date range. The first and last few days may fall outside the month when a week crosses a month boundary. Entries include the client, project, task and hours. Notes and credentials are omitted. Reports are ordinary unencrypted files. Save them in an approved location. No Excel installation is required to export.

Reporting reads your Harvest time entries without posting pending changes. Sync first if you have offline work. Running entries are included as of the report timestamp. Refresh to update them. The last complete snapshot is protected in the local cache and can be reused offline if it covers the date range. On the connection screen, Preview reports with sample data lets you test downloads before sign-in.

## Upgrade from 1.2

1. Save any unfinished edits and exit QuickTrack from the tray. Keep the original 1.2 application installed. Do not disconnect the Harvest account.
2. Run **QuickTrack-Update-1.2-to-1.3.exe**. For portable installations, put the updater next to your old EXE or use **Browse** to choose it.
3. Check the selected path and click **Update to 1.3**. Reopen QuickTrack from the same shortcut or location after success. If Windows Installer asks for a restart, restart first.

The unsigned offline updater accepts only the exact 1.2 executable for this edition. It never reads the Harvest token, calendar or time cache. It checks for the running app and refuses a mismatched build. It keeps the portable filename even if it includes “1.2”, so existing shortcuts and startup settings still point to it. Check for **Calendar** in the expanded tracker to identify version 1.3.

Portable updates save a uniquely named `.bak` next to the original and automatically restore it if file verification fails. To roll back manually, exit QuickTrack, move the 1.3 executable aside, then rename the backup to the old executable name. Avoid running 1.2 on a workspace with pending 1.3 calendar entries.

For the original per-user MSI installation the updater uses Windows Installer's in-place reinstall and checks the installed version and binary after success. Its repair source stays in `%LOCALAPPDATA%\QuickTrack Updates\1.3.0`. Portable rollback was tested on copies of the original application. The MSI payload and command were verified without upgrading a live installation.

### Build the updater

Run `.\build.ps1` and then `.\build-updater.ps1` in Windows PowerShell. The second script embeds both artifacts from dist and runs packaging checks. Pass `-Original 'path\to\original-1.2.exe'` for replacement and rollback tests on disposable copies. Only a matching original release binary is accepted.


