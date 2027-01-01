# Recording encoder

QuickTrack invokes FFmpeg as a separate local process. This bundle uses the Windows essentials build provided by Gyan Doshi, FFmpeg 9.1. The downloaded package was verified against the checksum published by its provider.

- Build provider and package details: https://www.gyan.dev/ffmpeg/builds/
- Source revision linked by the provider: https://github.com/FFmpeg/FFmpeg/commit/74e4393595
- FFmpeg source and licensing information: https://ffmpeg.org/download.html and https://ffmpeg.org/legal.html
- Included encoder license: `FFMPEG-LICENSE.txt` in the portable recording bundle, or `tools/ffmpeg/LICENSE` in the development workspace. The provider identifies its static build as GPLv3.
- The original downloaded package SHA-256 is in `tools/ffmpeg/DOWNLOAD-SHA256.txt` in the development workspace.

This changes neither the formats requested by the app nor its two recording modes. FFprobe is used only by development tests. No FFmpeg libraries are linked into the QuickTrack executable.
