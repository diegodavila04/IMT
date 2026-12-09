# Security

## Reporting a vulnerability

Please report security problems privately: open the repository's **Security** tab and choose
**Report a vulnerability**. Do not open a public issue for them.

## What the app does with your data

- **The snip** stays in memory on your PC. It is never saved to disk or uploaded; the OCR runs locally.
- **The recognized text** is the only thing sent out: over HTTPS to `api.groq.com`, with the target language.
  The app makes no other network requests (no telemetry, no update checks).
- **Your Groq API key** is stored in `%AppData%\IMT\settings.json`, encrypted with Windows DPAPI for your Windows
  account. Like a browser's saved passwords, any program running under your account can decrypt it. The app only
  ever sends it to `api.groq.com`.
- **`%AppData%\IMT\errors.log`** records error messages. It does not record your key or the text you translate.
- **Start with Windows** adds one value to `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Nothing in the
  app needs administrator rights.

## Known limits

- The text on screen goes to an AI model, so text written to look like instructions can change the translation
  that is shown (prompt injection). The model's reply is validated and only displayed as text; it can't run
  anything or reach other data.
- The executable is not code-signed. Download it only from this repository's
  [Releases](https://github.com/diegodavila04/IMT/releases) and compare its SHA-256, published with each release:

  ```powershell
  Get-FileHash .\InstantMultilingualTranslator-win-x64.zip
  ```

- Building from source downloads the OCR models; `phase0/download-models.ps1` checks each file against a pinned
  SHA-256 and deletes any file that doesn't match.
