# Instant Multilingual Translator (IMT)

A Windows screen translator: press **Win+Shift+Q**, drag a rectangle over any text on the screen, and the
translation is painted **on top of the original text**, keeping the layout and the background colors.
It reads Chinese (Simplified and Traditional), Japanese, English and Spanish, and translates into 80+ languages.

| Before | After (about 1 second later) |
|---|---|
| ![Chinese chat](phase0/test-images/02_zh_hans_chat_dark.png) | ![Translated in place](docs/translation.png) |

## Features

- **In-place translation**: each block is drawn over the text it replaces, with the background color sampled from
  the screen and the largest font that fits. "Show original" switches back.
- **Local OCR**: the snip never leaves the PC. [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) PP-OCRv5 runs
  on the CPU through ONNX Runtime in about 0.1 s.
- **Manga and vertical text**: columns are read right to left, and the columns of one speech bubble are merged and
  translated as a whole.
- **Automatic language detection**, with a Google-style picker (recent languages, search) for the source and the
  target.
- **Tray app with a settings panel**: shortcut, target language, start with Windows, pause (frees the OCR models),
  and appearance (toolbar theme, frame color, font, text size, screen dimming) with a live preview.

![Settings panel](docs/panel.png)

## How it works

```
Win+Shift+Q → frozen screenshot per monitor (per-monitor DPI aware)
            → drag a rectangle
            → PaddleOCR PP-OCRv5 (Chinese/Japanese/English model; Latin model re-reads snips with no CJK text)
            → lines sorted in reading order (vertical manga: right to left, bubble columns merged)
            → Groq chat completions (qwen/qwen3.8-27b), JSON reply validated before use
            → translated blocks painted over the frozen snip
```

Only the recognized **text** is sent to Groq. The API key is stored with Windows DPAPI, so only the same Windows
user on the same PC can decrypt it. [SECURITY.md](SECURITY.md) has the details and how to report a vulnerability.

## Engineering notes

Before writing the app, a [phase 0 spike](phase0/OcrSpike/Program.cs) measured the options on 10 synthetic
screenshots with known text (chats, web, game UI, vertical manga, 11 px text), on a laptop Core i7-1255U running on
battery:

| OCR configuration | Time per snip | Characters read correctly |
|---|---|---|
| PP-OCRv5 Chinese, default ONNX threads | 1,215 ms | 99% |
| **PP-OCRv5 Chinese, 4 threads + lines in parallel** | **118 ms** | **99%** |
| PP-OCRv6 small (best setting) | 434 ms | 98%, mixed Simplified glyphs into Traditional text |

| Groq model | Time per translation | Notes |
|---|---|---|
| **qwen/qwen3.8-27b** | ~0.6 s | Told Simplified, Traditional, Cantonese and Japanese apart |
| openai/gpt-oss-20b | ~0.5 s | Confused Traditional with Simplified Chinese |
| openai/gpt-oss-120b | ~1.0 s | Good quality, but used more of the free per-minute token limit |

Problems found while testing on the real screen, and their fixes:

- The Chinese OCR model drops `¿ ¡ ñ` and spaces in Spanish, which once turned "¿Ya llegaste?" into "Did you
  leave?". Snips without CJK text are now re-read with the Latin model.
- With Spanish language names in the prompt (for example "Inglés"), the model sometimes answered in Spanish.
  Language names are now sent in English.
- The OCR dictionary has no Cantonese `哋` or `喺`; the prompt tells the model how they usually come out.
- A `Viewbox` stretched the result window to the default window width at 125% scaling; it was replaced with a
  `LayoutTransform` that maps snip pixels 1:1 onto screen pixels.

## Getting started

**Use it:** download the zip from [Releases](../../releases) (it includes .NET, nothing else to install), unzip it
and open `IMT.exe`. The [user guide](docs/USER_GUIDE.txt) covers getting a free Groq API key, setup, usage and
common problems.

**Build from source** (Windows 10/11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)):

```powershell
git clone https://github.com/diegodavila04/IMT.git
cd IMT
powershell -ExecutionPolicy Bypass -File .\phase0\download-models.ps1   # PaddleOCR models, checked with SHA-256
dotnet build IMT.slnx
dotnet run --project tests\Imt.Tests                                    # add "-- --groq" for one live API call
powershell -ExecutionPolicy Bypass -File .\install.ps1                  # installs for the current user + shortcuts
powershell -ExecutionPolicy Bypass -File .\package.ps1                  # self-contained zip in dist\
```

The live test reads the key from the `GROQ_API_KEY` environment variable; the app itself asks for it in its panel.

## Project structure

```
src/Imt/            WPF app: tray, snip screen, result window, settings panel
src/Imt/Core/       UI-free logic: OCR engine, reading order, layout, Groq client, languages, shortcuts
tests/Imt.Tests/    Plain checks for Core (no test framework), plus OCR on the phase 0 images
phase0/             Research spike, synthetic test images and the model download script
docs/               User guide and screenshots
install.ps1         Installs the app in %LOCALAPPDATA%\Programs and creates shortcuts
package.ps1         Builds the self-contained zip to share
```

## Limitations

- Translation needs internet and a Groq account; the free plan allows about 1,000 translations a day and has a
  per-minute limit (short waits are retried automatically).
- Exclusive full-screen games can cover the overlay; borderless window mode works.
- DRM-protected video is captured as black.
- The executable is not code-signed, so Windows SmartScreen warns the first time it runs.

## License

[MIT](LICENSE). Third-party components and their licenses are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
