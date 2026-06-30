# 🎬 VideoSampler

A modern **WPF (.NET 8, Windows)** desktop app that turns a long video into a smooth
timelapse by extracting one frame every *N* seconds and re-assembling them into a new
MP4. All processing is done by **FFmpeg** (`ffmpeg.exe` / `ffprobe.exe`) called as a
subprocess — with **NVIDIA GPU acceleration** (NVDEC/NVENC) for very fast encoding.

> Example: compress an 8-hour surveillance recording into a ~6-minute timelapse in a
> couple of minutes on a modern NVIDIA GPU.

---

## ✨ Features

- 🎯 Drag-and-drop input (MP4/MOV/MKV/AVI…), instant metadata read-out via `ffprobe`
  (duration, resolution, FPS, file size).
- ⏱ Sampling interval from **1 to 3600 s** (slider + numeric box), output FPS **1 / 5 / 10 / 25**.
- 🔮 Live preview of the result: frame count, output duration, estimated size.
- ⚡ **GPU acceleration (NVIDIA NVDEC + NVENC)** — frames stay on the GPU end to end,
  with automatic fallback to the CPU encoder (libx264 / libx265) if it fails.
- 🗜 **H.264** or **H.265 / HEVC** output (smaller files).
- 📊 Real-time progress bar, elapsed/remaining ETA and a scrolling FFmpeg log.
- 🛑 Cancellation that kills FFmpeg **and** deletes the partial output.
- 🛡 Safeguards: missing-binary check, metadata-error dialog, output writability test,
  overwrite confirmation, low-disk-space warning.
- 🌙 Clean, flat, dark UI. Full MVVM (CommunityToolkit.Mvvm), async throughout,
  auto-sizing window.

---

## 🚀 Quick start (use it)

Grab the **standalone build** (everything bundled — no install of .NET or FFmpeg needed):

1. Download / build the `VideoSampler-Standalone` package (see *Build* below).
2. Unzip it anywhere and run **`VideoSampler.exe`**.
3. Drop a video, set the interval and FPS, tick **GPU acceleration**, hit **▶ Start**.

---

## 🛠 Build from source

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows 10 / 11 (x64)
- `ffmpeg.exe` and `ffprobe.exe` — the app looks for them in a `ffmpeg\` sub-folder
  next to the executable first, then on the system `PATH`.

### Add FFmpeg
Download **`ffmpeg-release-essentials.zip`** from <https://www.gyan.dev/ffmpeg/builds/>,
then copy `bin\ffmpeg.exe` and `bin\ffprobe.exe` into `VideoSampler\ffmpeg\`
(or just have FFmpeg on your `PATH`).

### Build & run
```powershell
cd VideoSampler
dotnet restore
dotnet run -c Release
```

### Publish a single-file self-contained .exe
```powershell
dotnet publish VideoSampler/VideoSampler.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -o publish
```

---

## ⚙️ How it works

GPU pipeline (NVIDIA):
```
ffmpeg -hwaccel cuda -hwaccel_output_format cuda -i "<input>" \
       -vf "setpts=PTS/(<interval>*<fps>),fps=<fps>" \
       -c:v hevc_nvenc -preset p5 -cq 23 -an -y "<output>"
```
- `setpts=PTS/(interval*fps)` speeds the source up so that **one output frame spans
  `interval` source-seconds**, then `fps` sets the constant output rate. (No `-r`, which
  would otherwise duplicate frames back onto the original timeline.)
- CPU fallback uses `libx264` / `libx265` with `-crf 23 -preset fast`.

---

## 📁 Project structure

```
VideoSampler/
├── VideoSampler.csproj
├── app.manifest · app.ico
├── App.xaml / .cs            # dark theme resources + composition root + crash logging
├── MainWindow.xaml / .cs     # view + drag/drop & log auto-scroll wiring
├── Constants.cs              # constants + centralised UI strings
├── Converters/
├── Models/VideoInfo.cs
├── Services/                 # FfmpegLocator, VideoInfoService, VideoSamplerService, DialogService
├── ViewModels/MainViewModel.cs
└── ffmpeg/                   # put ffmpeg.exe & ffprobe.exe here (git-ignored)
```

---

## 📜 License

Application code: free to use and modify.
**FFmpeg** is a separate project distributed under the GPL — see
<https://www.gyan.dev/ffmpeg/builds/>. FFmpeg binaries are **not** included in this
repository; download them separately as described above.
