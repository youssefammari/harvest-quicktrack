# Recording encoder

QuickTrack invokes FFmpeg as a separate local process. This bundle uses the Windows essentials build provided by Gyan Doshi, FFmpeg 9.1. The downloaded package was verified against the checksum published by its provider.

- Build provider and package details: https://www.gyan.dev/ffmpeg/builds/
- Source revision linked by the provider: https://github.com/FFmpeg/FFmpeg/commit/74e4393595
- FFmpeg source and licensing information: https://ffmpeg.org/download.html and https://ffmpeg.org/legal.html
- Included encoder license: `FFMPEG-LICENSE.txt` in the portable recording bundle, or `tools/ffmpeg/LICENSE` in the development workspace. The provider identifies its static build as GPLv3.
- The original downloaded package SHA-256 is in `tools/ffmpeg/DOWNLOAD-SHA256.txt` in the development workspace.

FFprobe is also used for local media duration inspection when bundled. No FFmpeg libraries are linked into the QuickTrack executable.

# Optional local AI dependencies

Model weights/native AI runtimes are not bundled or downloaded automatically. Explicit model-manager setup verifies the pinned catalog in `MeetingModels.cs`:

- whisper.cpp CPU runtime v1.9.2 and ggerganov multilingual GGML Whisper models: MIT, [whisper.cpp](https://github.com/ggml-org/whisper.cpp).
- llama.cpp CPU runtime b13808: MIT, [llama.cpp](https://github.com/ggml-org/llama.cpp).
- Qwen3 1.7B/4B/8B Q4 GGUF models: Apache-2.0, [Qwen3](https://huggingface.co/Qwen) / [ggml-org Qwen3 1.7B](https://huggingface.co/ggml-org/Qwen3-1.7B-GGUF).
- Experimental fihrIA 0.6B/1.7B Q4 and matching BF16 audio projectors: Apache-2.0, [fihrIA model card](https://huggingface.co/fihriaLab/fihrIA-ASR-0.6B-GGUF). This is a separate Qwen3-ASR adapter, not a Whisper model.
- Optional user-installed Tesseract OCR and its selected traineddata: consult [Tesseract licenses and distribution](https://github.com/tesseract-ocr/tesseract). No OCR runtime or language data is bundled here.

Upstream model-card results are not measurements of this application's accuracy or performance.
