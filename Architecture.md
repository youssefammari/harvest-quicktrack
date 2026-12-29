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
