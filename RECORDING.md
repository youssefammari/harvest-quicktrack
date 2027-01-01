# Harvest agent recording

The recorder has exactly two modes. Open **Recordings** from the Harvest tracker or **Record audio or screen** from the connection screen. Recording does not require a Harvest sign-in and does not start or stop a Harvest timer.

## Audio Recording

Choose the output device carrying your meeting audio, including headphones, and choose your microphone independently. Enable system audio, microphone, or both; at least one must be enabled. Start recording, then use **Stop and save**. The final file is `.opus` (Opus audio in an Ogg container). This mode never creates a video capture worker or opens a screen/window for recording.

## Screen & Audio Recording

Choose a screen or application window, the meeting's audio output device, and your microphone. Both audio sources are required in this mode. Start recording, then use **Stop and save**. The final file is `.webm`, with VP9 video and an Opus mix containing system audio and microphone.

Video records at 15 fps, scaled proportionally to a maximum edge of 1,280 pixels. Capture workers prepare before a common start gate opens. Video frame indices and native WASAPI audio packet timestamps use the same monotonic QPC timeline. Source startup gaps and silence are retained; missing video frames are duplicated to preserve duration. Limiting prevents summing both audio sources from clipping. Opus encoder delay is compensated by the muxer/filter chain.

Screen and application-window capture use Windows.Graphics.Capture through FFmpeg's gfxcapture source, selected by an explicit monitor/window handle. No title matching or silent fallback to the desktop is used. Keep the selected window unminimized. Windows can show its capture border. Protected content and unavailable graphics-capture APIs may appear black or fail. Closing, hiding, minimizing or disconnecting the selected source stops the recording with an error. Live headset compatibility and long-session drift still need validation on your hardware.

## Controls, settings and history

- Recording settings retain the mode, separate device IDs, audio-only source switches, recording folder and optional FFmpeg path. Screen mode temporarily requires both audio sources; returning to Audio Recording restores its independent switches. Missing saved devices require explicit reselection after **Refresh devices and windows**.
- Settings and devices are fixed during a recording. A visible status and **Stop and save** control remain available when navigating or minimizing to the tray. The tray contains only the two recording starts, stop/save and recording history; the Harvest timer action is labeled separately.
- Stop/save finishes the sources and encodes/muxes the final file. Repeated stop actions share the same finalization task. Exit prompts to stop/save; normal window closure is blocked while capture or saving is active.
- History records the actual mode, format, timestamps, duration and completion/failure state. Open a completed file in its associated player or open its folder. Delete requires confirmation and removes the final file and known intermediate files belonging to that recording.
- Files remain local and are never submitted to Harvest. Settings and history metadata use the existing protected workspace cache. Media files and temporary source files use the selected recording folder and are not encrypted by QuickTrack. Keep free disk space for uncompressed audio until saving finishes. Successful saving removes intermediates; failed/interrupted recordings retain their `.recording-<id>` folder. History marks an unclean shutdown as Interrupted; it does not resume capture automatically.
- Demo mode displays the controls but never captures real microphones, system audio or screens.

## Encoder and build

The recording bundle contains `HarvestQuickTrack.exe`, `ffmpeg.exe`, its license and these instructions. Keep them together. Alternatively, select an FFmpeg executable in recording settings or place it on PATH. The build must provide `libopus`, `libvpx-vp9`, and the Windows `gfxcapture` filter. No encoder download happens automatically inside the app. The legacy MSI packaging script includes the app only; use the portable recording bundle or configure an external encoder after installation.

For a source build, obtain the Windows essentials package from [Gyan's FFmpeg builds](https://www.gyan.dev/ffmpeg/builds/), verify its published SHA-256, and place `ffmpeg.exe`, `ffprobe.exe` and `LICENSE` under `tools/ffmpeg`. FFprobe is used by the automated codec tests. Run `build.ps1` with Windows PowerShell under your organization's script policy. The app uses the Windows Framework64 C# compiler and no new managed packages. The portable bundle is unsigned.

Tests generate synthetic noise and solid-color frames; they do not record personal audio or desktop content. They inspect actual Opus and WebM files with FFprobe, verify stream types/codecs and timestamps, test the mixing of independent source offsets, validate RF64 gap/overlap handling, exercise both session lifecycles with fake audio/video sources and the real encoder, and check mode controls, settings, tray actions and history. Existing Harvest, calendar and reporting tests are retained. `Tests.exe --recording-devices` performs read-only device/target enumeration. `Tests.exe --graphics-smoke` creates a small nonactivating test window, records only that window with synthetic audio, and checks actual decoded colors; this test passed outside the sandbox, whose graphics-capture permissions deny the API. Physical microphone/headphone capture, personal application windows and long recordings still need validation.

Native API reference: [Microsoft WASAPI loopback recording](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording). Encoder reference: [FFmpeg documentation](https://ffmpeg.org/documentation.html).
