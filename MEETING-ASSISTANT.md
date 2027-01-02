# Local meeting assistant 2.2.0 preview

This release extends the Windows Harvest agent with one recording/report page. Recording still has exactly two modes: **Audio Recording** and **Screen & Audio Recording**. AI accuracy and live device compatibility have not been validated on a reference meeting corpus.

## Everyday use — one page

Open **Record & report**. Choose the recording mode and press **Start recording**, then **Stop and save**. The saved recording is selected automatically. You can also select an earlier recording or click **Import video**.

Choose French or English and click **Generate report**. The app reuses installed models and any saved transcript. Progress, errors and retry/cancel controls stay on this page. Read/edit the finished report, tick **I have checked this report**, then **Save Word** or **Save PDF**. The save dialog lets you choose the filename/folder; **Open saved files** opens that folder. Text edits create saved draft versions and require checking the report again. Transcript changes show a single instruction to generate an updated report before export.

Individual fact acceptance is optional in the advanced tools. The normal workflow records explicit **whole-report review** without marking individual facts/evidence as accepted. Approval still binds the report and supporting transcript. Newly generated reports use a concise layout with useful sections, action owners/deadlines only when stated, and proposed/pending/completed statuses preserved. Uncertain information remains flagged for checking.

**Audio devices & capture source**, **Recording options**, **Advanced (optional)** and **All recordings & details** keep less frequent controls out of the main workflow. AI models are set up once under Advanced; downloads still require an explicit action. The **Record** button at the top returns to recording controls. Detailed transcript/evidence and the old workspace remain available under Advanced.

## Install and launch

1. Download `HarvestQuickTrack-2.2.0-recording.zip` from the [2.2.0 release](https://github.com/youssefammari/harvest-quicktrack/releases/tag/v2.2.0). Extract the entire ZIP to a stable local folder. Compare its SHA-256 with the release checksum if required by your software policy.
2. Exit the older QuickTrack using **Exit** in its Windows tray menu. Run `HarvestQuickTrack.exe` or `Launch-QuickTrack.cmd`. Keep the bundled encoder, probe, licenses and instructions with it. The portable program is unsigned. Existing per-user Harvest settings and credentials are retained.
3. From the connection screen choose **Record audio or screen** or **Local meeting assistant**. From the tracker choose **Recordings**, then **Local meeting assistant**. Recording/local AI do not require Harvest sign-in.

Windows 10/11 x64 and .NET Framework 4.8 are the intended platform. Screen capture needs Windows.Graphics.Capture support/permission. Classic Outlook is required for calendar reads and email drafts. The legacy MSI is app-only; use the portable recorder/assistant bundle.

## Set up offline AI once

Open **Local meeting assistant → Model manager**. No package is downloaded until you press **Download selected package** and confirm its displayed size/source/license. **Import verified local package** accepts the exact catalog file transferred offline; size and SHA-256 must match. Imported models remain where selected. Downloaded models and extracted runtimes use the configured model folder.

For a first multilingual setup, explicitly install:

1. **whisper.cpp CPU runtime v1.9.2**.
2. **Whisper Small Q5** (about 190 MB), or **Base Q5** (about 60 MB) for lower RAM use.
3. **llama.cpp CPU runtime b13808**.
4. **Qwen3 4B Q4** (about 2.50 GB), or **Qwen3 1.7B Q4** (about 1.28 GB) for lower RAM use.

Small + 4B are provisional defaults, not benchmark winners. CPU profile selection does not install missing models. **Transcribe only** needs ASR but does not load an LLM. Choose trusted local executables when using runtime overrides.

The manager shows installed packages, pinned versions/hashes, sizes and licenses. **Inspect hardware / memory** reads CPU, physical/logical cores, RAM, GPU names and AVX/AVX2 support. Starting with 2.0.1, available RAM is informational: the app starts the selected local model without an estimated-RAM preflight block. Threads, context, output budget, segmentation, energy threshold, priority, model folder and optional OCR paths are configurable. Files are verified before inference. Local processing requires no cloud account or user-provided API key.

To continue a job previously stopped by the 2.0.0 RAM check, exit that app, launch 2.2.0, select the existing failed job and choose **Resume / generate report**. Saved transcripts and model installations are reused. The assistant window title shows the running version.

Sources/revisions/checksums are in [MeetingModels.cs](MeetingModels.cs). Whisper packages come from the [official whisper.cpp repository](https://huggingface.co/ggerganov/whisper.cpp); Qwen packages use the Qwen/ggml-org repositories linked in the catalog.

### Darija and code switching

Whisper detects language independently for each adaptive chunk, rather than forcing a language on an entire meeting. Short intra-chunk switches can still be misrecognized. Arabic output does not establish accurate Moroccan Darija recognition. Decoder token scores are uncalibrated; unavailable language confidence remains unavailable.

The **experimental fihrIA adapter** supports 0.6B/1.7B Q4 packages, each with its **matching BF16 audio projector** and the pinned llama.cpp runtime. It invokes the separate `llama-mtmd-cli.exe` with an audio-only turn and CPU execution, following the [fihrIA model card](https://huggingface.co/fihriaLab/fihrIA-ASR-0.6B-GGUF). It provides approximate chunk timestamps and no token confidence. Its dialect label and accuracy require review. Model-card benchmark numbers are not QuickTrack measurements. MoulSot remains a candidate without an enabled Windows adapter; it cannot be loaded as Whisper GGML. No model is ranked best for Darija without corpus evidence.

## Record, import and process

1. Select **Audio Recording** for system audio and/or microphone without video. Select **Screen & Audio Recording** for a chosen screen/window and both audio sources. Choose the output endpoint your meeting actually uses, including headphones. Press **Start recording** explicitly.
2. **Quality, levels, devices & area** contains quality profiles, gains, explicit device tests, areas, hotkeys and storage limits. **Preview source** captures the selected video source only when requested. Pause/resume excludes paused time from audio/video and the duration offered to Harvest.
3. **Stop and save** writes mixed `.opus` or VP9/Opus `.webm`, plus synchronized `system.opus`/`microphone.opus` sidecars for enabled sources. System audio can contain several remote participants; it is never assumed to be one speaker.
4. Open **Transcript / report** from history, or import a local audio/video file in the assistant. Import creates a reference, without moving/deleting the original.
5. Choose French/English report language, document type, installed models and optional OCR. **Queue processing** explicitly creates a persisted job. New jobs wait during recording by default. One AI job runs at a time. Native ASR processes exit before an LLM loads.
6. Use **Pause**, **Cancel** and **Resume / generate report**. Finished chunk checkpoints survive cancellation/restart. Changed media or ASR model/projector requires a new job. Report regeneration uses the current corrected transcript and writes another draft version.

The queue shows stage, progress, estimated remaining ASR time, runtime peak RAM and errors. Estimates do not promise real-time processing. Each invocation reloads/unloads its model, favoring bounded memory/cancellation over maximum throughput.

## Transcript, dictionary and evidence

The first raw transcript preserves ASR segments in `transcript_raw.json`. Corrected versions have separate filenames, raw-file hashes and audit records. Exact overlapping duplicates can be removed from a corrected version with an audit entry; raw output stays intact.

**Transcript & evidence** provides search, original/current text, source/timestamps, language/dialect estimates, uncertainty flags, manually confirmed speaker labels, editing and timestamp playback. Edits/reprocessing create corrected versions. Whisper chunk reprocessing accepts `auto`, `fr`, `en` or `ar`; fihrIA uses `auto`. Windows must support the media codec for inline playback; **Open file** can use an associated player instead.

Flags identify low scores, text on low-energy audio, repetition/stock phrases, abnormal text density, possible code switching, unknown characters and uncertain terminology. The VAD is an energy heuristic, not a calibrated speech detector. Quiet speech can be missed and noise can still hallucinate. Review audio regions and listen around uncertain/missing passages. Lower the threshold and create a new job if needed.

Dictionary JSON/CSV uses `Term,Alias,Project`. Imported aliases start as suggestions. Only individually authorized terminology aliases apply automatically. Numbers, IPs, versions, ports, paths and commands remain manual. Corrections record original text, entry ID, actor, time and reason. Default product/protocol names are terminology seeds, not evidence that those products were discussed.

## Advanced reports and evidence (optional)

Local Qwen3 uses bounded non-thinking completion and JSON schemas. Long input is mapped into bounded groups of evidence-bearing facts; reduction keeps source references and status. Deterministic checks validate quotation substrings/IDs, critical values, explicit owners/deadlines, possible future/completion confusion and changing statuses. A second local semantic check is fallible too. OCR proves only visible text, not execution or completed configuration.

Document types include technical meeting report, summary, workshop, intervention, troubleshooting, action plan and follow-up email. They use a common structured template for objectives/topics, completed work, configuration, tests, issues, decisions, proposed/pending/scheduled actions and points to confirm. Email adds a greeting/closing. Descriptions are requested in French/English; exact identifiers, names, evidence and literal deadlines may retain their original language for review.

The following applies to the optional detailed workspace. The normal recording page uses the single whole-report checkbox described above. In **Review & export**:

1. Inspect every fact and supporting audio/frame. Correct description/status, owner/deadline and quotation where needed. **Accept fact** acknowledges warnings after review; **Reject fact** excludes it. Invalid IDs/quotation matches must be fixed before acceptance. Fact review rebuilds the draft, retaining previous saved versions.
2. Read/edit the complete report. Save a draft or **Approve report** after checking language, technical values, chronology and factuality. Every fact must be accepted/rejected. Transcript changes require a new draft. Approval binds text, facts and supporting transcript version/hash.
3. Export approved DOCX, PDF, Markdown, TXT or JSON; copy; or open a classic Outlook draft. Nothing is emailed automatically or uploaded. Original quotations are included only when the appendix is selected. JSON otherwise includes IDs/timestamps without quotations. PDF uses rendered image pages for Unicode/Arabic display; DOCX/TXT provide editable/searchable text.

## Outlook and Harvest

An Outlook event's **Record Meeting** prepares title, calendar identity, scheduled times, organizer, invitees and selected project/task. It does not start capture. Invitees stay separate from manually confirmed participants.

History's **Details / Add time** edits local metadata and participants. Review date, actual work duration/interval, assigned project/task and exact notes. **Review and queue Harvest entry** uses the existing queue/sync. Recorded active duration excludes pauses and is only a work-time suggestion. Recording receipts prevent repeat additions despite changed notes/duration; an already imported associated calendar event is blocked. No recording/transcript/report is submitted to Harvest and no timer changes automatically. ClickUp creation is not enabled; approved Markdown/text can be used in a separately authorized workflow.

## Storage, cleanup and recovery

Metadata remains in `%LOCALAPPDATA%\Harvest QuickTrack Personal\workspace.bin`, protected by Windows-user DPAPI. Credentials stay in Windows Credential Manager. Models default to `Models` under the data folder. Media/artifacts use the chosen recording folder with normal Windows permissions; the app does not separately encrypt them. Use appropriate personal/encrypted storage.

`Meeting-<id>` holds metadata, source sidecars and `Job-<id>` folders with provenance, checkpoints, raw/corrected transcripts, audits, OCR evidence, fact/check results and report versions. Names do not use meeting titles. Atomic writes protect completed output. Logs record error categories rather than credentials/meeting text. Temporary prompt files are removed after inference/cancellation.

Native PCM buffers can use 1–6 GB/hour depending on device formats, plus video and prepared PCM/chunks. Free-space/duration/temporary-size limits stop recording before reserves run out. Allow room for finalization. **Clean prepared audio** explicitly removes working PCM/chunks; existing transcript/report review and report regeneration remain possible. Single-chunk reprocessing then requires a new job from the original. There is no automatic retention deletion.

Interrupted capture appears as **Interrupted** after restart. **Recover partial** repairs RF64 payload sizes and attempts final encoding. Recovered output is explicitly marked incomplete. Missing/corrupt video may require separate audio import. Recovery cannot restore unwritten bytes. Imported-history deletion preserves original media; owned-recording deletion removes generated files after confirmation. Artifact removal verifies folder identity and refuses directory junctions/symbolic links.

## Local benchmarks

Use only authorized recordings and human references:

```powershell
$process = Start-Process .\HarvestQuickTrack.exe -ArgumentList '--benchmark "C:\Corpus\manifest.json" "C:\Corpus\results"' -Wait -PassThru -WindowStyle Hidden
$process.ExitCode
```

[benchmarks/example-manifest.json](benchmarks/example-manifest.json) documents the schema with placeholder paths. Empty `Runs` scores existing text/transcript JSON. [benchmarks/model-runs.example.json](benchmarks/model-runs.example.json) shows installed-model comparisons. Runs use the same local pipeline/dictionary and never download models. Paths can be relative to the manifest. Split recordings into bounded utterance cases; limits are 30,000 words and 80,000 normalized characters per case.

JSON/CSV results include WER/CER, optional explicit Darija normalization, technical-term recall, critical value precision/recall, timestamp language accuracy (coarse code-switch assessment), missed reference speech spans, silent-reference hallucinations, annotated fact/status/owner/deadline comparisons, model hashes/sizes and measured pipeline wall time/real-time factor/peak child RAM/CPU when models are run. Text-only hypotheses lack timing/language information. Fact keys are literal annotation comparisons, not semantic proof. CLI GPU and desktop responsiveness measurements are explicitly unavailable.

No authorized reference corpus was supplied. No WER/CER, Darija ranking, general technical accuracy or performance claim is published. Defaults remain provisional. Save corpus, normalization, dictionary, runtime/model provenance with any measured result.

## Build, validation and troubleshooting

Use Windows PowerShell `build.ps1` under your organization's script policy. Sources/references are listed explicitly; compilation uses Framework64 C#, with no new NuGet packages, Python service or GPU requirement. GitHub Actions builds/tests and publishes the portable encoder bundle/checksums/log. See [MEETING-VALIDATION.md](MEETING-VALIDATION.md).

Tests use generated noise/colors and local processes emulating CLI output. They do not capture personal devices/desktop or download weights. Native runtime archive imports/version commands are separately verified. Actual model outputs, multilingual/Darija accuracy, physical routing, OCR accuracy, long sessions, hardware QSV and mixed-DPI multiple screens require validation.

- Missing model: explicitly install/import the selected model and runtime; fihrIA also needs its matching projector.
- A historical RAM error from 2.0.0 clears when you resume its job in 2.2.0. Model startup is no longer blocked by estimated RAM. If a native runtime cannot allocate memory, its actual process error is reported; a smaller model/context or fewer other applications can help.
- Bad/truncated JSON: reduce chunk input or increase output within context. Invalid completions are not promoted to verified facts.
- Quiet/missing speech: inspect original audio, lower the energy gate and create another job. Overlap, code switching, noise and Darija remain challenging.
- Audio disconnect: capture pauses; select replacements, apply to the paused recording, then resume. Bluetooth profile changes are controlled by Windows/drivers and may alter endpoints/quality. Video-source closure/minimization stops capture.
- Playback failure: use a compatible local decoder/player. Media is never streamed to a remote transcription service.
- Storage failure: retain intermediates, free space and attempt partial recovery; failed output must not be assumed complete.
- Outlook failure: use classic Outlook with an accessible configured profile; new Outlook COM integration is unavailable.
- Protected content, remote desktops, multiple GPUs and mixed-DPI monitor layouts need hardware checks. No silent desktop fallback is used.
- Optional Intel VP9 QSV is selected only after a generated-frame capability check, with software fallback. Hardware operation is unverified here. Default VP9 is software. AV1 and automatic diarization are not enabled. OCR sampling/duplicate filtering can miss changes. Tesseract is an optional user-installed local runtime.

This is a preview with no claim of perfect transcription, translation, report accuracy, attendance detection or universal crash recovery.

## Faster local processing in 2.2.0

QuickTrack uses an authenticated worker on the loopback address while writing a report. It loads the selected model once, reuses common prompt text, and measures grouped requests with the model tokenizer. It can extract two transcript sections or check four claims together. Each result retains its own evidence and checkpoint. Smaller requests handle incomplete grouped output. The worker releases the model at the end of the job or on cancellation.

New runtime installations include the worker and CPU benchmark. On an older managed installation QuickTrack can recover both helpers from the saved, checksum-verified llama-b13808.zip in the model folder. With a custom runtime, put the matching llama-server.exe and llama-bench.exe beside llama-completion.exe. The single-request CLI remains available when the worker cannot start. Model downloads remain explicit.

Whisper processes up to 48 compatible clips in one invocation, with shorter batches for long Windows paths or changes of input language. Each finished clip retains its own timing and recovery checkpoint. First-use CPU tuning compares candidates up to the configured thread ceiling on jobs with at least 24 remaining speech clips or six report sections. Whisper measures the same clip on each candidate. Qwen measures prompt and generation speeds separately. Short jobs can use previously saved settings. Clear **Measure faster CPU thread settings on long meetings** in Advanced model settings to use a fixed count.
