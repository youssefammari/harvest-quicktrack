# QuickTrack 2.2.0 — Faster local meeting reports

Generate report now reuses the Qwen model through the report, fits grouped requests with its tokenizer, and saves each extraction and verification result separately. Grouped outputs that hit the token limit or omit results retry in smaller groups. Whisper processes batches of speech clips and saves individual checkpoints as each output becomes available.

On longer jobs the first run compares CPU thread settings within your configured limit. QuickTrack remembers the measured choice for that computer, model and runtime. See Advanced model settings to use a fixed thread count. Existing transcripts and completed analysis checkpoints can be reused.

Exit the older QuickTrack from its tray menu, extract the complete ZIP and launch HarvestQuickTrack.exe. Open **Record & report**, select the recording and click **Generate report**.

## QuickTrack 2.1.0 — Simple recording and report page

Record, choose/import a recording, generate its report, read/edit and save Word/PDF on the same page. Existing recordings, models and transcript checkpoints are reused. Progress and retry/cancel are inline; device/settings/history and detailed transcript/evidence tools move into optional sections.

The normal export flow now uses one explicit “I have checked this report” checkbox. Individual fact approval is optional. Whole-report approval is recorded separately and does not claim individual evidence was reviewed. Transcript/version/hash integrity checks remain in place. New reports use essential readable sections and preserve proposed/pending/completed statuses, without internal fact IDs or repeated review rows in the main text. Existing edited reports are preserved. The RAM preflight block remains removed.

Exit the older QuickTrack from its tray menu, extract the 2.1.0 ZIP and run HarvestQuickTrack.exe. Open Record & report, select your recording, and click Generate report. If a report was based on an older transcript, this updates it using the saved corrected transcript.

## Previous version 2.0.1 — Remove the RAM preflight restriction

ASR, chunk reprocessing and report generation now attempt the selected local model without blocking on an estimated available-RAM threshold. RAM display and runtime resource statistics remain informational. Model-file integrity checks and cancel/pause/resume continue to work.

Exit the older QuickTrack from its tray menu, extract the 2.0.1 portable ZIP and run HarvestQuickTrack.exe. Its meeting assistant title shows 2.0.1. Select the existing failed job and choose **Resume / generate report** to reuse its transcript and installed models. Native allocation failures still report the actual runtime failure.

Regression coverage includes an end-to-end ASR/report job with oversized model-size metadata, plus missing/tampered model checks. This remains a local AI preview with the accuracy/hardware validation limits described below.

## Previous version 2.0.0 — Local meeting assistant preview

Adds local multilingual transcription and report review to the existing Harvest agent, with exactly two recording modes retained.

- Recorder: synchronized microphone/system Opus sidecars and mixed playback; pause/resume; Ultra Light/Balanced/High/Custom profiles; gains/levels; explicit device tests and paused replacement; selected screen/window/desktop/area and preview; hotkeys/tray controls; storage limits; incomplete-capture recovery; optional MP4 copy and capability-probed Intel VP9 QSV with software fallback.
- Local AI: verified explicit runtime/model downloads/imports, CPU profiles/hardware/RAM guards, single-job persisted queue, cancellation/resume checkpoints, whisper.cpp and experimental separate fihrIA/projector adapters, per-chunk language estimates, immutable raw/versioned corrected transcripts and authorized terminology audit.
- Reports: bounded Qwen3 JSON extraction, referenced quotations/technical checks, fallible local semantic review, structured French/English templates, optional sampled local Tesseract evidence, human fact/report approval, DOCX/PDF/Markdown/TXT/JSON/clipboard/Outlook draft exports. Nothing is emailed or uploaded automatically.
- Integration: Outlook Record Meeting metadata with invitees distinct from attendance; reviewed Harvest time queue with recording/calendar duplicate protection. No timer changes or media/transcript uploads occur automatically.
- Local benchmark manifests and JSON/CSV reference/annotation/resource metrics; setup/user/troubleshooting/architecture/validation guides.

Extract the full portable ZIP and run HarvestQuickTrack.exe or Launch-QuickTrack.cmd. Use **Local meeting assistant → Model manager** for explicit model setup, then record/import, queue, review and approve. Models are not bundled. See MEETING-ASSISTANT.md and MEETING-VALIDATION.md.

Preview boundaries: automated integration tests use generated media and CLI protocol test processes. Native runtime package installation/version commands are checked separately. No authorized accuracy corpus/model-weight validation was supplied; multilingual/Darija quality, OCR accuracy, physical Bluetooth/USB routing, long sessions, mixed-DPI multi-monitor operation and hardware QSV remain unverified. Defaults are provisional. MoulSot, AV1, automatic diarization and ClickUp creation are not enabled. PDF uses rendered image pages. Human review is required. The build is unsigned.

## Previous recording release 1.9.0

Adds exactly two recording modes to the Harvest agent:

- Audio Recording: independent output-device and microphone choices, independent source switches, Opus output and no video capture.
- Screen & Audio Recording: a selected screen or application window, system audio and microphone on a shared timeline, saved as VP9/Opus WebM.

Recording controls, persistent settings, visible active status, tray starts/stop/history, failure handling and recording history are included. Windows.Graphics.Capture uses explicit source handles; WASAPI loopback captures the selected audio output, including headphones. Recordings stay local and are separate from Harvest time entries.

Use the portable recording ZIP with its bundled FFmpeg encoder. See RECORDING.md for usage, test coverage and remaining live-device checks. This is an unsigned release based on 1.8.0. The release workflow builds the portable encoder bundle and runs regression tests.

## Previous version 1.8.0

Includes the calendar bulk edit/remove functionality from 1.7.0.

Under 8 hours now allows selection of multiple work dates. Use Select all or individual rows, choose Add to dates, and review a shared project/task, notes and time worked. Each selected date receives its own normal Harvest time entry. Timestamp accounts use one same-day start/end interval for each date. The missing-hours calculation never supplies the worked amount automatically.

Successful submissions refresh the report. Pending or interrupted submissions clear stale totals and exports and show completed versus pending counts. Back discards the draft; filters remove hidden selections. Matching saved or queued entries are blocked, and failed local saves roll back the whole group.

Validation: application and test builds passed with 268 automated assertions, including simulated Harvest requests, recovery after interruption, failed persistence, offline submission and rendered WPF views. Live company authentication, live Outlook collection and live timesheet writes were not tested. The portable executable is unsigned.

Exit any running QuickTrack from the tray, then run HarvestQuickTrack-1.8.0.exe. Verify the file against SHA256SUMS-1.8.0.txt. Per-user settings and credentials are retained.
