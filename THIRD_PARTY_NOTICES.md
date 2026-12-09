# Third-party notices

Instant Multilingual Translator uses the following components. Each one keeps its own license.

| Component | Used for | License |
|---|---|---|
| [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) PP-OCRv5 models | Text detection and recognition (shipped as ONNX files) | [Apache 2.0](https://spdx.org/licenses/Apache-2.0.html) |
| [RapidOcrNet](https://github.com/BobLd/RapidOcrNet) | Runs the PaddleOCR models from .NET | [Apache 2.0](https://spdx.org/licenses/Apache-2.0.html) |
| [RapidOCR](https://github.com/RapidAI/RapidOCR) | ONNX conversions of the PaddleOCR models | [Apache 2.0](https://spdx.org/licenses/Apache-2.0.html) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | Model inference on the CPU | [MIT](https://spdx.org/licenses/MIT.html) |
| [SkiaSharp](https://github.com/mono/SkiaSharp) | Image decoding for the OCR | [MIT](https://spdx.org/licenses/MIT.html) |
| [System.Numerics.Tensors](https://github.com/dotnet/runtime) | Tensor math for ONNX Runtime | [MIT](https://spdx.org/licenses/MIT.html) |
| [Clipper2](https://github.com/AngusJohnson/Clipper2) | Polygon offsetting for the text boxes | [Boost Software License 1.0](https://spdx.org/licenses/BSL-1.0.html) |
| [.NET](https://github.com/dotnet/runtime) and [WPF](https://github.com/dotnet/wpf) | Runtime and user interface (included in the self-contained package) | [MIT](https://spdx.org/licenses/MIT.html) |

The full license texts travel with the app: the zip's `licenses` folder has the Apache License 2.0
([licenses/Apache-2.0.txt](licenses/Apache-2.0.txt) in this repository) and the license and third-party notice files
that ship with each NuGet package above and with the .NET runtime. `package.ps1` collects them on every build.

Translations are produced by the [Groq](https://groq.com) API with the user's own API key, under
[Groq's terms](https://console.groq.com/docs/legal). The app does not include any Groq software.
