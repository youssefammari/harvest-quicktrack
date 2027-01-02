# Local meeting assistant architecture

The implementation extends the Windows x64 C#/.NET Framework WPF application. Existing Harvest requests, Outlook COM reads, protected workspace cache and timer workflows are reused. No framework rewrite, database server, Python service or cloud inference service is introduced.

## Recorder and timeline

`Recording.cs`, `RecordingSession.cs`, `CaptureAudio.cs`, `CaptureVideo.cs` and `GraphicsCaptureSource.cs` keep exactly two modes. Native WASAPI endpoints and explicit graphics-capture handles use one monotonic QPC timeline. Pause intervals are removed from audio packet timestamps and video frame scheduling. Replacing a paused audio endpoint creates another source part with leading silence on the same timeline. Finalization combines parts per role, writes source Opus sidecars and the mixed Opus/WebM file. `RecorderTools.cs` and `RecorderViewTools.cs` provide resource limits, RF64 recovery, profiles, preview, hotkeys and optional capability-probed Intel VP9 encoding.

## Data, processes and models

`MeetingData.cs` defines workspace/job metadata, local artifact formats and atomic writes. Workspace metadata remains Windows-user DPAPI protected. Media/artifacts use normal local Windows permissions. Raw transcripts, corrected versions, correction audits and report versions are separate. Approval binds report text/facts and a supporting transcript version/hash.

`LocalProcess.Run` uses local executables, argument quoting, UTF-8 output, bounded CLI options, stripped model-download environment overrides, optional lower priority, cancellation and awaited process exit. Inference never uses HTTP. The new HTTP client exists only in the explicit package downloader.

`MeetingModels.cs` pins HTTPS sources, revisions, sizes, hashes and licenses for Whisper Base/Small/Large Turbo, Qwen3 1.7B/4B/8B and experimental fihrIA model/projector pairs. Import/download verifies integrity; runtime extraction selects expected executables/DLLs and flattens paths into managed folders. Native overrides are explicit user trust decisions. Hardware information is informational; model loading is attempted without an estimated available-RAM threshold. Installed status does not imply benchmarked accuracy.

## Local pipeline

`MeetingSpeech.cs` provides 16 kHz PCM preparation, bounded energy VAD/adaptive chunks, an ASR interface, Whisper JSON parsing and a separate fihrIA audio-only Qwen3-ASR/mtmd adapter. It preserves original text, per-chunk language/source/timestamps and unavailable versus uncalibrated scores. Authorized dictionary corrections are versioned/audited; critical values remain manual.

`MeetingPipeline.cs` persists one job at a time. Checkpoints permit cancel/pause/resume after completed chunks. ASR processes finish before LLM loading. Corrected transcripts can regenerate reports without prepared audio or an ASR reload. Input/model/data hashes distinguish reusable results. Optional Tesseract OCR samples bounded saved-video frames and filters duplicates; its evidence remains distinct from transcript evidence.

`MeetingIntelligence.cs` implements bounded non-thinking Qwen3 JSON extraction, reference/quotation/value checks, fallible local semantic checks, status/conflict warnings and structured French/English rendering. No automatic check approves a report. Human review remains mandatory.

## UI, integrations and validation

`SimpleMeetingView.cs` provides the default recording-page selector/import, generation/progress, editable report and Word/PDF export flow. One explicit whole-report review acknowledgement replaces individual-fact acceptance in the default workflow. The review method is recorded and approval remains bound to report/facts/transcript hash/version. Individual evidence review states are preserved. Older approval digests remain readable. Transcript changes invalidate export and direct a report refresh. Draft edits are versioned before selection changes/exit, and model work disables editing until completion.

`MeetingView.cs` supplies queue/history, transcript edit/search/playback, fact/report review, dictionary, model manager and export controls. Calendar Record Meeting prepares metadata without capture. Invitees do not become confirmed attendees automatically. Reviewed recording time enters the existing Harvest queue with recording receipts/duplicate checks; only normal reviewed time-entry fields leave the machine. Outlook export displays a draft without sending it. ClickUp/MoulSot execution and AV1 are not enabled.

`MeetingExport.cs` writes approved DOCX/OpenXML, rendered-page PDF, Markdown, text and JSON locally. Original quotations are optional in exported appendices. `MeetingBenchmark.cs` accepts authorized corpus manifests, existing hypotheses or installed-model runs and writes explicit reference/annotation metrics and measured CPU pipeline resources. CLI GPU/UI measurements remain unavailable.

Automated tests use generated media and CLI test processes, with separate native runtime archive/version checks. Actual model quality, physical device routing, OCR accuracy, long sessions, hardware QSV and mixed-DPI multiple displays require further validation. The release is therefore labeled a preview. See `MEETING-ASSISTANT.md` and `MEETING-VALIDATION.md`.
