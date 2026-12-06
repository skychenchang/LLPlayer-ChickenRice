# LLPlayer-ChickenRice 0.3.9

<p align="center"><img height="96" src="./LLPlayer.png"></p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6?logo=windows&logoColor=white" alt="Windows">
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white" alt=".NET">
  <img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License">
</p>

**Open a Japanese video, read Chinese subtitles.** Built on [LLPlayer](https://github.com/umlx5h/LLPlayer) with the [TransWithAI ChickenRice](https://github.com/TransWithAI/Faster-Whisper-TransWithAI-ChickenRice) Japanese-to-Chinese engine. The UI is fully localized in Chinese.

[Releases](https://github.com/skychenchang/LLPlayer-ChickenRice/releases) · [简体中文](./README.md) · [ChickenRice guide](#chickenrice-ja--zh)

![Main window](./LLPlayer-screenshot.jpg)

---

## Why this one

**Japanese speech to Chinese text in one step**
ChickenRice is a fine-tuned Whisper large-v2 model that maps Japanese audio straight to Chinese text — no "ASR first, machine translation second" pipeline.

**Fully offline**
Recognition and translation run on your machine. No uploads, no online translation quota, no cost.

**Subtitles appear while you watch**
No need to wait for the whole file. Segments already produced show up immediately; the rest follows playback. Progress is shown on screen.

**A fallback when no subtitles exist**
If embedded, sidecar and local subtitles all miss, the player searches SubtitleCat for Chinese subtitles automatically and silently falls back when it fails.

---

## Features

| Feature | Description |
|---|---|
| **ChickenRice JA → ZH** | Whole-file offline processing; Japanese audio produces simplified Chinese subtitles; exportable as SRT |
| **One-click engine setup** | Detects GPU, VRAM, driver and CUDA, recommends the matching `-translate` package and installs it: split download, checksum, extraction, atomic replace |
| **Online subtitles (SubtitleCat)** | Searches by title, attaches on hit; multiple candidates, traditional-to-simplified conversion, watermark removal, retry |
| **Live ASR** | `whisper.cpp` and `faster-whisper` engines; streaming subtitles for live streams and online video |
| **Subtitle translation** | Google / DeepL / OpenAI / Claude / Ollama / LM Studio and more |
| **Dual subtitles** | Primary and secondary tracks shown together, e.g. original plus translation |
| **Word lookup** | Click a word in the subtitles; integrates with Yomitan, 10ten, PDIC and similar |
| **Bitmap subtitle OCR** | Converts PGS / VobSub image subtitles to text in real time |
| **Online video** | Built-in yt-dlp plugin; paste a URL to play |
| **Recording** | Video menu → Record (toggle); stream copy only, no re-encode |
| **Update check** | Settings → About → Check for updates, compared against the latest GitHub release |

---

## Requirements

| Item | Requirement |
|---|---|
| OS | Windows 10 x64 1903+ / Windows 11 |
| Runtime | .NET 10 Desktop Runtime (required assemblies ship with the release) |
| Redistributable | Microsoft Visual C++ 2022+ |
| GPU | NVIDIA (CUDA 11.8 / 12.2 / 12.8); AMD discrete (ROCm, gfx101x–gfx120x); CPU works without a discrete GPU |
| VRAM | GPU mode recommended at ≥ 6 GB; 4–5.9 GB uses the low-VRAM path; below 4 GB prefer CPU |
| Disk | ~500 MB for the player; ~8 GB after the ChickenRice engine is installed |

---

## Download and install

1. Download `LLPlayer-ChickenRice-v0.3.9.zip` from [Releases](https://github.com/skychenchang/LLPlayer-ChickenRice/releases).
2. Extract anywhere (avoid special characters in the path) and run `LLPlayer.exe`.
3. Configuration files are created in the program folder on first run.
4. The ChickenRice engine is downloaded in-app on first use; no manual unzip or placement needed.

### Build from source

Requirements: Windows + .NET SDK 10.

```bash
git clone https://github.com/skychenchang/LLPlayer-ChickenRice.git
cd LLPlayer-ChickenRice

dotnet publish LLPlayer/LLPlayer.csproj -c Release -o ./publish \
  -p:SourceRevisionId=local-build

# FFmpeg runtime DLLs must be copied next to the executable
cp -r FFmpeg ./publish/FFmpeg
```

Run the tests:

```bash
dotnet test FlyleafLibTests/FlyleafLibTests.csproj -c Release
```

> `-p:SourceRevisionId=...` is written into `ProductVersion` (e.g. `0.3.9+local-build`). Building without it still runs; only the commit hash on the About page stays empty.

---

## Quick start

1. **Open a video**: drag it into the window, press `Ctrl+O`, or paste a URL for online video.
2. **For Chinese subtitles**: Settings → Subtitles → ASR, select `ChickenRice (JA -> ZH, whole file)`, install the engine when prompted, then play.
3. **Enable the track**: click the CC button in the bottom bar and check the ASR entry, or right-click → Subtitles → ASR.
4. **Export**: right-click → Subtitles → Subtitle export, save as SRT.

Examples:

- Japanese drama: open a local `mp4` → ChickenRice produces Chinese subtitles → watch while it works → export SRT afterwards.
- A film with no subtitles: leave ChickenRice unconfigured and let SubtitleCat search first; fall back to ASR only if nothing is found.
- Only interested in part of a file: use right-click → Subtitles → Restart from here instead of reprocessing everything.

---

## ChickenRice (JA → ZH)

### One-click engine setup

Open Settings → Subtitles → ASR, select `ChickenRice (JA -> ZH, whole file)` and click **Download engine**.

The player first inspects the machine — OS and architecture, RAM, free disk space, GPU model, VRAM, driver version and CUDA capability — then recommends one package and explains why. The rules match the upstream release page:

| Hardware | Recommended package |
|---|---|
| GTX 10 / 16 series | `cu118` |
| RTX 20 / 30 series | `cu122` (falls back to `cu118` on older drivers) |
| RTX 40 series | `cu128` (driver ≥ 570) or `cu122` |
| RTX 50 series | `cu128` only, driver must be ≥ 570 |
| RX 5000 / 6000 / 7000 / 9000 | `gfx101x_dgpu` / `gfx103x_dgpu` / `gfx110x_all` / `gfx120x_all` |
| gfx115x iGPU, no discrete GPU, VRAM < 4 GB | CPU mode (`cu118` package with `device=cpu`) |

Install steps: read the official `.manifest` → download split parts (resumable) → verify the SHA-256 of the whole archive → extract in the background → atomically replace `Whisper\ChickenRice` → write device and precision settings. The download is about 4.9–6.0 GB depending on the runtime; the installed engine takes about 8 GB.

Failures are reported explicitly instead of hanging: GitHub unreachable, not enough disk space, no matching package, incomplete part, checksum mismatch, corrupt archive, engine folder in use. Other runtimes can be picked manually, or you can open the release page.

> Manual installation also works: download the matching `-translate` package, extract it into `Whisper\ChickenRice`, make sure `infer.exe`, `models\` and `generation_config.json5` are present, then click **Check engine**.

### Settings

| Setting | Default | Notes |
|---|---|---|
| Device | `cuda` | Use `cpu` without a discrete GPU; AMD also uses `cuda` (CTranslate2 HIP convention) |
| Compute type | `auto` | On ≥ 6 GB VRAM keep `auto` and let the engine pick (bf16 on Ampere); use `int8_float16` for 4–5.9 GB |
| Task | `translate` | Must be `translate` for JA → ZH; `transcribe` needs a transcription model |
| Model directory | `models` | Relative to the engine folder, or an absolute path |
| Progressive subtitles | on | Off = show everything only after the final SRT is ready |
| Lead seconds | `30` | How far ahead of the playhead subtitles may be released |
| Timeout (minutes) | `60` | Raise it for long files |
| Extra arguments | empty | Appended verbatim; the media path is always last |

### How it works

```
Playback starts (one engine process in the background, playback is not blocked)
   │
   ├─ engine prints one DEBUG line per segment ──► parsed ──► released by
   │   "playhead + lead time" ──► attached to the subtitle track
   │
   └─ process exits ──► read the final SRT (merged / de-duplicated / retimed)
                     ──► replace preview subtitles and re-align to the playhead
```

- **Whole-file processing**: ChickenRice has its own VAD and segment merge; the ~3 GB model is loaded once per file, not per audio chunk.
- **Progressive release**: results are buffered by timestamp and released only when playback reaches them, so seeking never reorders subtitles.
- **Final result wins**: the preview is for "watching now"; the authoritative SRT replaces it when the engine exits.

### Notes

1. **Turn off auto-translate.** ChickenRice already outputs Chinese; leaving auto-translate on translates it again.
2. **Local files only.** Live streams, `http(s)` and `m3u8` are rejected; use `faster-whisper` for real-time cases.
3. **First run is slow.** Loading the ~3 GB model takes from ten seconds to a minute depending on disk and VRAM; playback is unaffected.
4. **Network shares are slow.** Reading from SMB is usually the bottleneck; copy the file to a local disk for a large speed-up.
5. **Not enough VRAM**: drop to `int8_float16` or `device=cpu`; below 4 GB prefer CPU.
6. **One file at a time**: switching media cancels the previous job.
7. **Licensing**: the engine and models follow their upstream licenses; check before commercial use.

### Troubleshooting

| Symptom | Fix |
|---|---|
| Check engine reports missing files | Verify `infer.exe`, `models\`, the VAD model and `generation_config.json5` |
| "Cannot process online streams" | Use a local file, or switch to `faster-whisper` |
| Subtitles stay English/Japanese | Turn off auto-translate; make sure Task is `translate` |
| Progress but no subtitles | Clear extra arguments; confirm the engine prints DEBUG segment lines |
| CUDA / VRAM errors | Use the matching CUDA package; set `int8_float16`; or `device=cpu` |
| Install fails at the last step | The engine folder is in use; stop recognition and retry |

---

## Online subtitles (SubtitleCat)

When a local file has no embedded, sidecar or local subtitles, the player searches [SubtitleCat](https://www.subtitlecat.com/) by title for simplified Chinese subtitles. On a hit it downloads and attaches them; on miss, timeout or rate limiting it **silently falls back**.

- **Entry points**: Settings → Subtitles → Online subtitles (SubtitleCat) for the switch, timeout and candidate count; right-click → Subtitles → `SubtitleCat search`.
- **Policy**: serial requests, 2 s minimum interval, 10 s total budget; a 10-minute cooldown after consecutive failures; results cached 6 hours on hit, 10 minutes on miss.
- **Post-processing**: traditional-to-simplified conversion, timeline normalization, watermark/ad removal, UTF-8 normalization.
- **Alternatives**: up to 4 Chinese candidates are attached under Subtitles → External, best first.
- **Status**: the top of the subtitle menu shows searching / loaded / not found / site timeout / cooling down, plus a retry entry.
- **Manual**: Settings → Subtitles → Subtitle download, with an `OpenSubtitles` / `SubtitleCat` source switch.

> The site has no official API and is protected by Cloudflare, so automatic search is best-effort.

---

## Other features

| Action | Where |
|---|---|
| Primary / secondary subtitle switch | Two CC buttons in the bottom bar |
| Audio / video track switch | Audio and video buttons in the bottom bar |
| Subtitle position, size, dual-subtitle separator | Settings → Subtitles |
| Subtitle sidebar (original/translation list) | Sidebar button in the bottom bar |
| Word lookup | Click a word; configure under Settings → Subtitles |
| Subtitle export / download | Right-click → Subtitles |
| Recording | Video menu → Record (toggle) |
| Debug overlay | Right-click → Show debug info |
| Update check | Settings → About → Check for updates |
| Full shortcut list | Right-click → Keyboard shortcuts |

**UI language**: Chinese by default. Settings → Player → Interface → Interface language switches between `English` and `中文`; the change applies and is saved immediately to `LLPlayer.Config.json`.

**Common shortcuts**:

| Action | Key |
|---|---|
| Open file | `Ctrl+O` |
| Settings | `Ctrl+,` |

**Subtitle activity**: during recognition the screen shows `Identifying subtitles... N%`, then `Subtitles ready`, or `Subtitle generation failed (click retry)` on failure.

---

## Configuration

Three JSON files live in the program folder and are created on first run:

| File | Contents |
|---|---|
| `LLPlayer.Config.json` | Application settings such as UI language (`MenuUILanguage`) |
| `LLPlayer.PlayerConfig.json` | Player, subtitle, translation and ASR settings; ChickenRice lives under `Subtitles.ChickenRiceConfig` |
| `LLPlayer.Engine.json` | Playback engine settings |

Frequently used `ChickenRiceConfig` keys:

| Key | Default | Notes |
|---|---|---|
| `Device` | `cuda` | `cuda` / `cpu` |
| `ComputeType` | `auto` | `auto` / `int8_float16` / `float16` / `int8` |
| `Task` | `translate` | `translate` / `transcribe` |
| `ModelDirectory` | `models` | Relative to the engine folder or absolute |
| `ProgressiveEnabled` | `true` | Progressive subtitle switch |
| `ProgressiveLeadSeconds` | `30` | Release lead time |
| `TimeoutMinutes` | `60` | Per-file timeout |
| `ExtraArguments` | empty | Extra engine arguments |
| `UseManualEngine` / `ManualEnginePath` | off / empty | Point at a custom engine |
| `InstalledPackageId` | — | Last auto-installed package, e.g. `cu122` |

---

## FAQ

**Does it need the internet?**
ChickenRice recognition does not. Engine downloads, online subtitles, online video and online translation do.

**Can it subtitle live streams in real time?**
No. ChickenRice processes whole files offline; use `faster-whisper` for live content.

**Task Manager shows `infer.exe` at 0% GPU — is it using the CPU?**
CUDA compute is often not attributed to the 3D/Video GPU engines in Task Manager, and the GPU idles while the file is being read. Check the process list in `nvidia-smi` instead.

**Can I run it with only 4 GB of VRAM?**
Yes. The installer selects the low-VRAM path (`int8_float16`); CPU mode is safer still.

**Can I show Japanese and Chinese together?**
Yes. Use ChickenRice for the primary Chinese track and attach a Japanese subtitle as the secondary track.

**I closed the player mid-processing. What happens?**
The job ends with the process and temporary files are cleaned up; the next playback starts over.

**Why does the About page point to skychenchang/LLPlayer-ChickenRice?**
This project is a derivative of LLPlayer; code and issues live in this repository.

---

## Changes

**0.3.9** (since 0.3.5)

- Added: one-click ChickenRice engine installation (hardware detection → recommendation → resumable split download → SHA-256 → extraction → atomic replace)
- Added: on-screen subtitle activity status (progress, failure message, retry)
- Added: Subtitle menu entries **Restart from here** and **Retry**
- Added: source-language hint from the file name; **Model Status** panel (Whisper models / ChickenRice engine / translation target)
- Added: **Record (toggle)** in the video menu
- Online subtitles: multiple candidates, traditional-to-simplified conversion, timeline normalization, watermark removal, status line, retry, dual-source manual downloader
- Fixed: XAML crash from the dialog window style, missing ViewModel injection, read-only two-way binding on the progress bar, misplaced reads in the split-part stream, cross-volume staging
- Changed: GPU compute type now defaults to the engine's own choice (≥ 6 GB); only the low-VRAM path forces `int8_float16`

**0.3.5**: update check, ChickenRice download entry point, stability fixes.

---

## Layout

```
LLPlayer-ChickenRice/
├─ LLPlayer/                       # WPF application
│  ├─ Controls/Settings/           # Settings pages
│  ├─ Services/                    # Config, actions, online subtitles, engine installer, localization
│  └─ ViewModels/ Views/           # MVVM layer (incl. the ChickenRice install dialog)
├─ FlyleafLib/
│  ├─ MediaPlayer/                 # ASR service, progressive buffer, subtitles
│  ├─ Online/                      # SubtitleCat client, parser, cache
│  └─ ChickenRice/                 # Package rules, manifest parser
├─ FlyleafLibTests/                # Unit and integration tests
├─ Plugins/YoutubeDL/              # Online video plugin
├─ FFmpeg/                         # FFmpeg runtime libraries
├─ Whisper/ChickenRice/            # Engine and models (auto-installed)
└─ LLPlayer.slnx
```

---

## Special Thanks

LLPlayer would not exist without the following.

### Libraries

- [SuRGeoNix/Flyleaf](https://github.com/SuRGeoNix/Flyleaf) — playback core. LLPlayer uses Flyleaf instead of libmpv or libVLC; its sample WPF player was reused heavily.
- [openai/whisper](https://github.com/openai/whisper), [sandrohanea/whisper.net](https://github.com/sandrohanea/whisper.net), [ggerganov/whisper.cpp](https://github.com/ggerganov/whisper.cpp) — subtitle generation.
- [Sicos1977/TesseractOCR](https://github.com/Sicos1977/TesseractOCR) — OCR.
- [MaterialDesignInXAML/MaterialDesignInXamlToolkit](https://github.com/MaterialDesignInXAML/MaterialDesignInXamlToolkit) — UI.
- [searchpioneer/lingua-dotnet](https://github.com/searchpioneer/lingua-dotnet) — language detection.
- [CharsetDetector/UTF-unknown](https://github.com/CharsetDetector/UTF-unknown) — charset detection.
- [sskodje/WpfColorFont](https://github.com/sskodje/WpfColorFont) — font selection.

### Apps

- [Language Reactor](https://chromewebstore.google.com/detail/language-reactor/hoombieeljmmljlkjmnheibnpciblicm) — the main inspiration for LLPlayer's functionality and interface.

---

## Credits and license

Interface, playback and subtitle framework come from [umlx5h/LLPlayer](https://github.com/umlx5h/LLPlayer); Japanese-to-Chinese capability comes from
[TransWithAI/Faster-Whisper-TransWithAI-ChickenRice](https://github.com/TransWithAI/Faster-Whisper-TransWithAI-ChickenRice);
the playback core is [SuRGeoNix/Flyleaf](https://github.com/SuRGeoNix/Flyleaf).

Additional dependencies and thanks are listed under Special Thanks above.

License: [GPL-3.0](./LICENSE). The ChickenRice engine and models carry their own upstream licenses.
