# Third-party notices

Vox2AI is licensed under the PolyForm Strict License 1.0.0 (see [LICENSE](LICENSE)).
That license covers only the code written for this repository. The third-party
components below remain under their own licenses, listed here as declared by
each component's package metadata.

## 1. Windows application (`windows/`)

The application is published self-contained (`windows/VoxLocal.csproj`), so the
release build redistributes the .NET 8 runtime and WPF (Microsoft, MIT) together
with the NuGet packages below.

### 1.1 NuGet packages redistributed with the application

| Package | Version | License | Project |
|---|---|---|---|
| Anthropic | 12.39.0 | MIT | https://docs.anthropic.com/claude/reference/ |
| org.k2fsa.sherpa.onnx | 1.13.4 | Apache-2.0 | https://github.com/k2-fsa/sherpa-onnx |
| org.k2fsa.sherpa.onnx.runtime.win-x64 | 1.13.4 | Apache-2.0 | https://github.com/k2-fsa/sherpa-onnx |
| NAudio | 2.2.1 | MIT | https://github.com/naudio/NAudio |
| H.NotifyIcon.Wpf | 2.1.3 | MIT | https://github.com/HavenDV/H.NotifyIcon |
| SharpZipLib | 1.4.2 | MIT | https://github.com/icsharpcode/SharpZipLib |
| System.Security.Cryptography.ProtectedData | 8.0.0 | MIT | https://dot.net/ |
| Velopack | 1.2.0 | MIT | https://github.com/velopack/velopack |

Transitive dependencies declared for `net8.0` in the packages' `.nuspec` files,
all MIT: Microsoft.Extensions.AI.Abstractions 10.5.1, System.Text.Json 10.0.6,
System.Text.Encodings.Web 10.0.6, System.IO.Pipelines 10.0.6,
System.Net.ServerSentEvents 10.0.1, NAudio.Core / NAudio.Asio / NAudio.Midi /
NAudio.Wasapi / NAudio.WinMM 2.2.1, H.NotifyIcon 2.1.3,
H.GeneratedIcons.System.Drawing 2.1.3, System.Drawing.Common 8.0.7,
Microsoft.Win32.SystemEvents 8.0.0, Microsoft.Win32.Registry 4.7.0,
System.Security.AccessControl 4.7.0, System.Security.Principal.Windows 4.7.0.

### 1.2 Native libraries

- **sherpa-onnx** (`sherpa-onnx-c-api.dll`), by the Next-gen Kaldi development
  team (k2-fsa), Apache License 2.0. Apache-2.0 section 4 applies to any binary
  redistribution: include a copy of the Apache License 2.0 and, if the upstream
  project ships a `NOTICE` file, a readable copy of the attribution notices it
  contains.
- **ONNX Runtime** 1.27.0 (`onnxruntime.dll`, shipped inside
  `org.k2fsa.sherpa.onnx.runtime.win-x64`), Copyright (c) Microsoft Corporation,
  MIT License. Binary redistributions must include the MIT copyright and
  permission notice.

### 1.3 Speech models downloaded at runtime

These models are **not included in this repository**. The application downloads
them on first run from
`https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/`
(see `windows/Services/ModelDownloader.cs`) and stores them on the user's machine.

**Parakeet TDT 0.6B v3** (archive `sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2`)

- Original work: "parakeet-tdt-0.6b-v3" by NVIDIA,
  https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3
- License: Creative Commons Attribution 4.0 International (CC BY 4.0),
  https://creativecommons.org/licenses/by/4.0/
- Changes: converted to ONNX and quantized to int8 by the k2-fsa / sherpa-onnx
  project. Vox2AI uses that converted version unmodified.
- The model is provided as-is, without warranties, as stated in the CC BY 4.0
  license. Its use here does not imply any endorsement by NVIDIA.

**Silero VAD** (`silero_vad.onnx`)

- Original work: Silero VAD by the Silero team, https://github.com/snakers4/silero-vad
- License: MIT. Downloaded from the same sherpa-onnx release as above.

### 1.4 Development only (not redistributed)

Used by the test project `windows/Tests/VoxLocal.Tests.csproj`:

| Package | Version | License |
|---|---|---|
| Microsoft.NET.Test.Sdk | 17.11.1 | MIT |
| xunit | 2.9.2 | Apache-2.0 |
| xunit.runner.visualstudio | 2.8.2 | Apache-2.0 |

## 2. Landing page (`landing-page/`)

Dependencies are installed from the lockfiles; `vendor/`, `node_modules/` and
`public/build/` are not committed.

### 2.1 Composer (`composer.lock`)

Runtime packages (81), including laravel/framework v13.33.0:

| License | Count |
|---|---|
| MIT | 71 |
| BSD-3-Clause | 5 |
| Apache-2.0 | 3 (aws/aws-crt-php v1.2.7, aws/aws-sdk-php 3.397.0, phpoption/phpoption 1.10.0) |
| BSD-3-Clause OR GPL-2.0-only OR GPL-3.0-only | 2 (nette/schema v1.3.6, nette/utils v4.1.5), used under BSD-3-Clause |

Development packages (31): BSD-3-Clause 24 (PHPUnit and its sebastian/*,
phar-io/*, theseer/tokenizer, hamcrest/hamcrest-php, mockery/mockery), MIT 7.

### 2.2 npm (`package-lock.json`)

`package-lock.json` does not record license fields, so licenses are not restated
here; each package declares its own in its `package.json`.

- Runtime packages bundled into the site's JavaScript and CSS (9):
  @fontsource/inter 5.3.0, alpinejs 3.17.4, motion 13.4.1, framer-motion 13.4.1,
  motion-dom 13.4.1, motion-utils 13.3.0, tslib 2.8.1, @vue/reactivity 3.5.43,
  @vue/shared 3.5.43.
- Build-time packages (130), not shipped to visitors: Vite 7.3.6,
  Tailwind CSS 4.3.3, laravel-vite-plugin 2.1.0, concurrently 9.2.4 and their
  dependencies (esbuild, Rollup, lightningcss, PostCSS and platform binaries).

## 3. Original media

- The audio cues `windows/Assets/recording_sound.wav` and
  `windows/Assets/end_sound.wav`, the landing-page video
  `landing-page/public/videos/voice-wave-1080p.mp4` and its first-frame still
  `landing-page/public/images/voice-wave-poster.webp` were generated by the
  author with ElevenLabs under a commercial plan.
- The illustration `landing-page/public/images/voice-wave.webp` was generated
  by the author with OpenAI image generation.

These files were made for this project; the author holds the rights granted by
those services' terms. They are covered by this repository's LICENSE and are
not third-party content.
