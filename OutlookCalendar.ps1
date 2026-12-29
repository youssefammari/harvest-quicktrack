# Executed in a short-lived Windows PowerShell STA. No Outlook data is written to disk.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$invariant = [Globalization.CultureInfo]::InvariantCulture
$Start = [DateTime]::ParseExact($env:QUICKTRACK_FROM, 'yyyy-MM-dd', $invariant)
$End = [DateTime]::ParseExact($env:QUICKTRACK_UNTIL, 'yyyy-MM-dd', $invariant)
try {
    $Outlook = New-Object -ComObject Outlook.Application
    $Calendar = $Outlook.GetNamespace('MAPI').GetDefaultFolder(9)
    $Items = $Calendar.Items
    $Items.Sort('[Start]')
    $Items.IncludeRecurrences = $true
    $Filter = "[Start] < '$($End.ToString('g'))' AND [End] > '$($Start.ToString('g'))'"
    $events = [Collections.Generic.List[object]]::new()
    $count = 0
    foreach ($appointment in $Items.Restrict($Filter)) {
        $count++
        if ($count -gt 5000) { exit 12 }
        $a = [datetime]$appointment.Start
        $b = [datetime]$appointment.End
        if ($a -ge $End -or $b -le $Start -or $b -le $a) { continue }
        $organizer = ''
        try { $organizer = [string]$appointment.Organizer } catch {}
        $uid = [string]$appointment.EntryID
        if (!$uid) { $uid = [string]$appointment.GlobalAppointmentID }
        $events.Add([pscustomobject]@{
            Subject = [string]$appointment.Subject
            Start = $a.ToString('yyyy-MM-ddTHH:mm:ss', $invariant)
            End = $b.ToString('yyyy-MM-ddTHH:mm:ss', $invariant)
            Minutes = [int]$appointment.Duration
            Organizer = $organizer
            AllDay = [bool]$appointment.AllDayEvent
            Cancelled = ([int]$appointment.MeetingStatus -band 4) -ne 0
            Uid = $uid
        })
    }
    ConvertTo-Json -InputObject ($events.ToArray()) -Depth 3 -Compress
} catch {
    exit 11
}
