using System.Drawing;
using RapidOcrNet;
using SkiaSharp;

namespace Imt.Core;

/// PaddleOCR PP-OCRv5 (chosen in Fase 0): Chinese/Japanese/English recognizer, plus the Latin one for snips without CJK text.
public sealed class OcrEngine : IDisposable
{
    readonly RapidOcr _cjk = new(), _latin = new();
    // 4 threads + lines in parallel took a snip from ~1.2 s to ~0.12 s on the i7-1255U in Fase 0.
    readonly RapidOcrOptions _options = RapidOcrOptions.Default with { RecMaxDegreeOfParallelism = 4 };
    readonly Lock _gate = new();

    public OcrEngine(string modelsDir)
    {
        string M(string file) => Path.Combine(modelsDir, "v5", file);
        var shared = RapidOcrModelSet.PPOCRv5Latin with
        {
            DetModelPath = M("ch_PP-OCRv5_mobile_det.onnx"),
            ClsModelPath = M("ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"),
        };
        _cjk.InitModels(shared with { RecModelPath = M("ch_PP-OCRv5_rec_mobile.onnx"), KeysPath = M("ppocrv5_dict.txt") }, 4);
        _latin.InitModels(shared with { RecModelPath = M("latin_PP-OCRv5_rec_mobile_infer.onnx"), KeysPath = M("ppocrv5_latin_dict.txt") }, 4);
    }

    /// Encoded image (PNG, JPG...) -> text lines in reading order, boxes in image pixels.
    public List<OcrLine> Read(byte[] image)
    {
        using var bmp = SKBitmap.Decode(image) ?? throw new ArgumentException("No es una imagen válida.", nameof(image));
        lock (_gate)
        {
            var lines = Run(_cjk, bmp);
            // The CJK recognizer drops ¿ ¡ ñ and spaces in Spanish, so snips with only Latin text are re-read with the Latin model.
            if (lines.Count > 0 && !lines.Any(l => HasCjk(l.Text)) && Run(_latin, bmp) is { Count: > 0 } latin) lines = latin;
            return ReadingOrder.Sort(lines);
        }
    }

    List<OcrLine> Run(RapidOcr ocr, SKBitmap bmp) => ocr.Detect(bmp, _options).TextBlocks
        .Where(b => !string.IsNullOrWhiteSpace(b.Text))
        .Select(b => new OcrLine(b.Text.Trim(), Bounds(b.BoxPoints.Select(p => new PointF(p.X, p.Y)))))
        .ToList();

    static RectangleF Bounds(IEnumerable<PointF> points)
    {
        var p = points.ToArray();
        return RectangleF.FromLTRB(p.Min(q => q.X), p.Min(q => q.Y), p.Max(q => q.X), p.Max(q => q.Y));
    }

    /// Hiragana/katakana, CJK ideographs or Hangul.
    public static bool HasCjk(string s) => s.Any(c => c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '鿿' or >= '가' and <= '힯' or >= '豈' and <= '﫿');

    // Under the lock: pausing the app frees the models, and must wait for a read still in progress.
    public void Dispose()
    {
        lock (_gate)
        {
            _cjk.Dispose();
            _latin.Dispose();
        }
    }
}
