# Executed in a short-lived Windows PowerShell STA. No Outlook data is written to disk.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$invariant = [Globalization.CultureInfo]::InvariantCulture
$Start = [DateTime]::ParseExact($env:QUICKTRACK_FROM, 'yyyy-MM-dd', $invariant)
$End = [DateTime]::ParseExact($env:QUICKTRACK_UNTIL, 'yyyy-MM-dd', $invariant)
try {
    $Outlook = New-Object -ComObject Outlook.Application
    $default = $Outlook.GetNamespace('MAPI').GetDefaultFolder(9)
    $query = ([string]$env:QUICKTRACK_CALENDAR).Trim()
    $sources = [Collections.Generic.List[object]]::new()
    $seen = @{}
    $skipped = 0
    function Test-CalendarName([string]$label) {
        $options = [Globalization.CompareOptions]::IgnoreCase -bor [Globalization.CompareOptions]::IgnoreNonSpace
        return $invariant.CompareInfo.IndexOf($label, $query, $options) -ge 0
    }
    function Add-CalendarSource($folder, [string]$label) {
        if (!$folder -or !$folder.EntryID) { throw 'Unavailable calendar' }
        $id = [string]$folder.StoreID + '/' + [string]$folder.EntryID
        if ($seen.ContainsKey($id)) { return }
        $seen[$id] = $true
        $sources.Add([pscustomobject]@{Folder=$folder;Label=$label})
    }
    if (!$query) {
        Add-CalendarSource $default $default.Name
    } else {
        # Only resolve navigation folders whose visible names match the literal query.
        if (Test-CalendarName $default.Name) { Add-CalendarSource $default $default.Name }
        try {
            $explorer = $Outlook.ActiveExplorer()
            if (!$explorer -or !$explorer.NavigationPane) { $explorer = $default.GetExplorer() }
            $module = $explorer.NavigationPane.Modules.GetNavigationModule(1)
        } catch { exit 13 }
        if (!$module) { exit 13 }
        foreach ($group in $module.NavigationGroups) {
            foreach ($link in $group.NavigationFolders) {
                try {
                    $label = [string]$link.DisplayName
                    if (Test-CalendarName $label) { Add-CalendarSource $link.Folder $label }
                } catch { $skipped++ }
            }
        }
    }
    $events = [Collections.Generic.List[object]]::new()
    $count = 0
    $loaded = 0
    foreach ($source in $sources) {
      $before = $events.Count
      try {
        $Items = $source.Folder.Items
        $Items.Sort('[Start]')
        $Items.IncludeRecurrences = $true
        $Filter = "[Start] < '$($End.ToString('g'))' AND [End] > '$($Start.ToString('g'))'"
        foreach ($appointment in $Items.Restrict($Filter)) {
            $count++
            if ($count -gt 5000) { exit 12 }
            $a = [datetime]$appointment.Start
            $b = [datetime]$appointment.End
            if ($a -ge $End -or $b -le $Start -or $b -le $a) { continue }
            $organizer = ''
            try { $organizer = [string]$appointment.Organizer } catch {}
            $uid = [string]$appointment.EntryID
            $invitees = @()
            try { $invitees = @($appointment.Recipients | ForEach-Object { [string]$_.Name }) } catch {}
            if (!$uid) { $uid = [string]$appointment.GlobalAppointmentID }
            $events.Add([pscustomobject]@{
                CalendarName = $source.Label
                Subject = [string]$appointment.Subject
                Start = $a.ToString('yyyy-MM-ddTHH:mm:ss', $invariant)
                End = $b.ToString('yyyy-MM-ddTHH:mm:ss', $invariant)
                Minutes = [int]$appointment.Duration
                Organizer = $organizer
                Invitees = $invitees
                AllDay = [bool]$appointment.AllDayEvent
                Cancelled = ([int]$appointment.MeetingStatus -band 4) -ne 0
                Uid = $uid
            })
        }
        $loaded++
      } catch {
        $events.RemoveRange($before, $events.Count - $before)
        $skipped++
      }
    }
    if (!$loaded -and $skipped) { exit 11 }
    $result = [pscustomobject]@{ Events=$events.ToArray(); Calendars=$loaded; Skipped=$skipped }
    ConvertTo-Json -InputObject $result -Depth 4 -Compress
} catch {
    exit 11
}

