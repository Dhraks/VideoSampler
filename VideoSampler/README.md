# VideoSampler

A modern WPF (.NET 8, Windows) desktop app that **resamples a long video** by
extracting one frame every *N* seconds and re-assembling those frames into a new,
fluent MP4 — perfect for turning hours of footage into a short timelapse.

All video processing is performed by **FFmpeg**, invoked as a subprocess
(`ffmpeg.exe` / `ffprobe.exe`). No native FFmpeg binding library is used.

---

## Features

- Drag-and-drop (or click-to-browse) MP4/MOV/MKV/AVI… input.
- Automatic metadata read-out (duration, resolution, FPS, file size) via `ffprobe`.
- Sampling interval from **1 to 3600 seconds**, with a synced slider + numeric box.
- Output frame rate selector: **1 / 5 / 10 / 25** (default 25).
- Live output estimate — frame count, resulting duration, approximate file size.
- Real-time progress bar, elapsed/remaining ETA, and a scrolling FFmpeg log.
- Cancellation that **kills FFmpeg and deletes the partial output**.
- Disk-space, writability, overwrite and metadata-error safeguards.
- Dark, flat, modern UI. Clean MVVM (CommunityToolkit.Mvvm), fully async.

---

## Prerequisites

- **Windows 10 or 11** (x64).
- **.NET 8 SDK** — https://dotnet.microsoft.com/download/dotnet/8.0
- **FFmpeg** binaries (`ffmpeg.exe` and `ffprobe.exe`) — see below.

---

## Adding FFmpeg

The app expects `ffmpeg.exe` and `ffprobe.exe` inside the project's **`/ffmpeg/`**
folder. They are copied next to the build output automatically
(`CopyToOutputDirectory = Always`).

1. Download the Windows build:
   **https://www.gyan.dev/ffmpeg/builds/** → **`ffmpeg-release-essentials.zip`**
2. Open the zip and go into its **`bin`** sub-folder.
3. Copy **`ffmpeg.exe`** and **`ffprobe.exe`** into:

   ```
   VideoSampler/ffmpeg/ffmpeg.exe
   VideoSampler/ffmpeg/ffprobe.exe
   ```

If the binaries are missing, the app shows a warning on startup and when you
try to load or process a video.

---

## Build

```powershell
cd VideoSampler
dotnet restore
dotnet build -c Release
```

## Run

```powershell
cd VideoSampler
dotnet run
```

(Or launch the built executable from `bin/Release/net8.0-windows/VideoSampler.exe`.)

---

## How it works

For each job the app runs:

```
ffmpeg -i "{input}" -vf "fps=1/{interval}" -r {outputFps} \
       -c:v libx264 -crf 23 -preset fast -an -y "{output}"
```

- `fps=1/{interval}` keeps exactly one frame every *interval* seconds.
- `-r {outputFps}` sets the playback rate of the assembled clip.
- `-c:v libx264 -crf 23 -preset fast` encodes a compact, high-quality H.264 MP4.
- `-an` drops audio; `-y` overwrites the output.

Progress is computed by parsing the `time=HH:MM:SS.ss` token from FFmpeg's stderr
and dividing by the source duration obtained from `ffprobe`.

Output size is *estimated* (before encoding) as:

```
frame_count × resolution_pixels × 0.1 / 1_000_000   → megabytes
```

---

## Example use case

> **Compress an 8-hour surveillance recording into an ~8-minute timelapse.**

1. Drop the 8-hour `.mp4` onto the window.
2. Set *“Extract 1 frame every”* to **`12` seconds**
   (8 h = 28 800 s → 28 800 / 12 = **2 400 frames**).
3. Leave **Output FPS = 25** → 2 400 / 25 = **96 s ≈ 1.5 min**.
   *(For an ~8-minute result at 25 fps you'd want ~12 000 frames, i.e. one frame
   every ~2.4 s — adjust the interval to taste; the live preview tells you the
   exact frame count and duration.)*
4. Pick an output path (auto-filled as `recording_sampled.mp4`).
5. Hit **▶ Start** and watch the progress bar.

---

## Project structure

```
VideoSampler/
├── VideoSampler.csproj
├── app.manifest
├── App.xaml / App.xaml.cs          # composition root + dark theme resources
├── MainWindow.xaml / .xaml.cs      # view + drag/drop & log auto-scroll wiring
├── Constants.cs                    # constants + centralised UI strings
├── Converters/
│   └── BoolToVisibilityConverter.cs
├── Models/
│   └── VideoInfo.cs
├── Services/
│   ├── FfmpegLocator.cs            # resolves bundled exe paths
│   ├── VideoInfoService.cs         # ffprobe JSON metadata probe
│   ├── VideoSamplerService.cs      # ffmpeg subprocess + progress + cancel
│   ├── IDialogService.cs / DialogService.cs
├── ViewModels/
│   └── MainViewModel.cs
└── ffmpeg/                         # <-- put ffmpeg.exe & ffprobe.exe here
```

---

## Notes / troubleshooting

- **“ffmpeg.exe / ffprobe.exe were not found”** — you skipped the *Adding FFmpeg*
  step, or copied them into the wrong folder.
- **“Cannot read video metadata”** — the file is corrupt, DRM-protected, or not a
  media file ffprobe understands.
- **Low-disk warning** — appears when free space on the destination drive is below
  twice the estimated output size; you can still proceed.
