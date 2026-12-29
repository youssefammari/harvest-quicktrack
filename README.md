# Harvest QuickTrack 1.2

A compact Windows widget for tracking time in Harvest. This independent client is built with native WPF and .NET Framework. The binary requires no Node, Rust, WebView or separate application server.

![QuickTrack compact mode with sample data](screenshots/compact.png)

[Dark theme](screenshots/preview.png) · [Light theme](screenshots/light.png) · [Project reports](screenshots/report.png)

## Windows installer

[Download QuickTrackSetup.msi for Windows x64](https://github.com/youssefammari/harvest-quicktrack/raw/refs/heads/main/QuickTrackSetup.msi) (v1.2.0, unsigned, 100 KiB)

SHA-256 `E0211D0E8A3650EC4C2464566BD3037CF447BE452BC84AF4528DBF45833F2155`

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

This is an unsigned release candidate. Simulated integration and Windows UI checks passed, as did MSI administrative extraction and payload comparison. A normal install/uninstall cycle, live company authentication, actual timesheet writes, startup after reboot and company endpoint security compatibility remain unverified.



## Project reports

In the expanded tracker, select **Reports** beside Sync. Select any past date or today, then choose Day, Week or Month. If you type the date, press Refresh. Current periods end today. Weeks follow the configured Harvest week start. Monthly totals cover calendar months. Each project bar represents its share of the period. Totals use recorded hours before billing adjustments, grouped by project ID across tasks.

**Download Excel report** opens a Save As window. The .xlsx includes three project summaries for the selected date and an Entries tab for the combined date range. The first and last few days may fall outside the month when a week crosses a month boundary. Entries include the client, project, task and hours. Notes and credentials are omitted. Reports are ordinary unencrypted files. Save them in an approved location. No Excel installation is required to export.

Reporting reads your Harvest time entries without posting pending changes. Sync first if you have offline work. Running entries are included as of the report timestamp. Refresh to update them. The last complete snapshot is protected in the local cache and can be reused offline if it covers the date range. On the connection screen, Preview reports with sample data lets you test downloads before sign-in.

To update the portable version, exit the old tray app and launch the new executable. Reapply the Windows startup preference if the executable path changed. For an existing MSI installation, exit and uninstall the older version before installing 1.2. Keep your saved credentials and workspace when upgrading.
