# 2.2.0 preview validation

Synthetic regression cases cover Whisper batching and source/timestamp mapping, grouped claim-to-verdict association, partial group fallback, checkpoint reuse, invalid verdict rejection and CPU thread ceilings. The release workflow attaches its full Windows regression results. Report speed varies with the installed models, available memory, recording and CPU load.

## 2.1.0 preview validation

Application and test builds use the Windows x64 .NET Framework64 C# compiler, WPF and System.Management. The full local regression suite passed **400 assertions**, including existing Harvest/Outlook/calendar/under-eight-hour behavior and the recorder/assistant paths. The published workflow repeats the suite on Windows and attaches its actual `validation.txt` result to the release.

## Automated scope

- The single-page workflow loads a saved report on the recording page, exposes generation/import, enables Word/PDF with one explicit review checkbox, invalidates acknowledgement after editing, versions drafts and directs stale reports to regeneration. Whole-report approval is tested without changing individual evidence review states. Approval binds the review method; JSON includes non-rejected facts. Simple report rendering preserves proposal status while excluding internal IDs/review rows/rejected facts.
- An additional focused layout check passed: the Word/PDF controls are outside the scroll area and remain inside the visible page. The combined release CI runs this with the regression suite.

- The 2.0.1 RAM restriction removal is covered by an end-to-end ASR/report job with model-size metadata larger than physical memory. It reaches both adapters and completes without a memory preflight refusal. Missing and changed model files remain rejected. Existing-transcript resume still avoids repeating ASR.

- Real FFmpeg encodes generated noise/colors into Opus-only Ogg and VP9/Opus WebM; FFprobe checks streams, timestamps and duration. No personal microphone, headphones or desktop is captured.
- Recording clock pause intervals, source parts/device replacement while paused, source sidecar decoding, RF64 alignment/header recovery, partial/incomplete labels, storage/gain validation, two-mode UI/tray behavior and history persistence failure cleanup.
- Per-chunk Whisper JSON parsing and language/source/timestamp preservation; explicit unavailable/uncalibrated confidence; experimental fihrIA prefix parsing; dictionary audit and critical-value safeguards.
- UTF-8 local CLI adapters use test processes that emit known synthetic protocol output. Tests check CPU/auto-language/non-thinking/schema arguments, temporary-file removal and cancellation that waits for child exit.
- Real FFmpeg preparation plus test ASR/writer adapters exercise pipeline ordering, immutable raw/corrected versions, report drafts, evidence/status checks, checkpoint cancellation/resume, changed-input rejection and report regeneration after prepared-audio cleanup without ASR reload.
- Reference/quotation/IP/owner/deadline checks, future/completed confusion, OCR-only execution rejection, export approval gates bound to text/facts/transcript, and valid Unicode DOCX/PDF/Markdown/TXT/JSON generation. JSON quotation omission is tested.
- Benchmark edit-distance/technical metrics, silence hallucination accounting, explicit Darija normalization, quoted CSV dictionary imports and JSON/CSV manifest output.
- WPF assistant/recording views and calendar metadata preparation preserve explicit capture start and invitees versus confirmed attendance. Harvest recording receipts prevent repeated queued/acknowledged time additions without starting a timer.

## Native dependency checks

The pinned whisper.cpp v1.9.2 and llama.cpp b13808 CPU archives were downloaded without model weights, hash verified, imported through the actual model-manager extraction code and invoked for version checks. The llama package extraction includes the separate `llama-mtmd-cli.exe` required by the experimental fihrIA adapter.

The generated-window graphics smoke test records only a nonactivating solid-color test form, with synthetic audio, through the real Windows.Graphics.Capture/VP9/Opus path and validates decoded colors. It must run with desktop graphics permission; the restricted sandbox denies this API. Read-only device inventory does not start capture.

## Unverified / unavailable

No authorized human-reference meeting corpus or model weights were supplied for accuracy testing. Protocol tests do not establish that a selected model produces accurate or complete output. There are no claimed WER/CER/Darija rankings, factuality scores or real-time/resource guarantees on real meetings. Use the benchmark manifests with authorized local data before choosing production defaults.

Live Bluetooth/USB/internal/external microphone routing and profile switching, long-session drift/crash recovery, actual QSV hardware, multiple/mixed-DPI monitors, protected/remote desktop content, Tesseract/OCR accuracy, language/code-switch boundaries and Qwen translation/factual accuracy still require validation. Energy VAD, sampled OCR and semantic checks are fallible. Speaker labels are manual/source-based, not automatic diarization. CLI GPU and desktop responsiveness measurements are unavailable. MoulSot, AV1 and ClickUp creation are not enabled. Outlook/Harvest live writes were not performed in tests. The portable build is unsigned and labeled a preview.

## Reproduce

Build with `build.ps1` under the applicable Windows script policy, with the verified FFmpeg package under `tools/ffmpeg`. The script compiles/runs the complete suite. For focused checks:

```powershell
.\Tests.exe --meeting-tests
.\Tests.exe --recording-devices
.\Tests.exe --graphics-smoke
.\Tests.exe --runtime-import whisper-runtime C:\Packages\whisper-bin-x64.zip
.\Tests.exe --runtime-import llama-runtime C:\Packages\llama-b13808-bin-win-cpu-x64.zip
```

The runtime-import commands require existing matching archives, never fetch weights, and create temporary test installations. See MEETING-ASSISTANT.md for the benchmark CLI and known limitations.
