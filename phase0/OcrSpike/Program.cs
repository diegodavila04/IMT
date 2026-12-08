using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RapidOcrNet;
using SkiaSharp;

// Phase 0 spike: compares PaddleOCR configurations (PP-OCRv5 Chinese/Latin vs PP-OCRv6 small) on synthetic screenshots whose
// text is known, and with --translate sends the text of the first configuration to Groq to time the whole snip -> translation path.
// Usage: OcrSpike [phase0 folder] [--only=<configuration name prefix>] [--translate] [--options]
Console.OutputEncoding = Encoding.UTF8;
SelfCheck();

var phase0 = args.FirstOrDefault(a => !a.StartsWith("--")) ?? FindPhase0();
var translate = args.Contains("--translate");

// phase0 is the folder that holds this project, a few folders above the build output.
static string FindPhase0()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (Directory.Exists(Path.Combine(dir.FullName, "test-images")) && Directory.Exists(Path.Combine(dir.FullName, "OcrSpike"))) return dir.FullName;
    throw new DirectoryNotFoundException("phase0 folder not found: pass its path as the first argument.");
}
if (args.Contains("--options"))
{
    foreach (var (label, o) in new[] { ("Default", RapidOcrOptions.Default), ("PPOCRv6", RapidOcrOptions.PPOCRv6), ("PythonCompat", RapidOcrOptions.PythonCompat) })
        Console.WriteLine($"{label}: {JsonSerializer.Serialize(o)}");
    Console.WriteLine($"PPOCRv6Small: {JsonSerializer.Serialize(RapidOcrModelSet.PPOCRv6Small)}");
    return;
}
var models = Path.Combine(phase0, "models");
var bundled = Path.Combine(AppContext.BaseDirectory, "models", "v5"); // det + cls shipped inside the RapidOcrNet package
var cases = JsonSerializer.Deserialize<Case[]>(File.ReadAllText(Path.Combine(phase0, "test-images", "spec.json")),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

// Model sets use paths relative to the cwd by default, so every path is made absolute here.
var cls = Path.Combine(bundled, "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx");
var v5Chinese = RapidOcrModelSet.PPOCRv5Latin with
{
    DetModelPath = Path.Combine(bundled, "ch_PP-OCRv5_mobile_det.onnx"), ClsModelPath = cls,
    RecModelPath = Path.Combine(models, "v5", "ch_PP-OCRv5_rec_mobile.onnx"), KeysPath = Path.Combine(models, "v5", "ppocrv5_dict.txt"),
};
var v5Latin = RapidOcrModelSet.PPOCRv5Latin with
{
    DetModelPath = Path.Combine(bundled, "ch_PP-OCRv5_mobile_det.onnx"), ClsModelPath = cls,
    RecModelPath = Path.Combine(bundled, "latin_PP-OCRv5_rec_mobile_infer.onnx"), KeysPath = Path.Combine(bundled, "ppocrv5_latin_dict.txt"),
};
var v6Small = RapidOcrModelSet.PPOCRv6Small with
{
    DetModelPath = Path.Combine(models, "v6", "PP-OCRv6_det_small.onnx"), ClsModelPath = cls,
    RecModelPath = Path.Combine(models, "v6", "PP-OCRv6_rec_small.onnx"), KeysPath = Path.Combine(models, "v6", "ppocrv6_dict.txt"),
};
Func<RapidOcr> Make(RapidOcrModelSet set, int threads) => () => { var o = new RapidOcr(); o.InitModels(set, threads); return o; };
var fast = RapidOcrOptions.Default with { RecMaxDegreeOfParallelism = 4 };
var engines = new (string Name, Func<RapidOcr> Create, RapidOcrOptions Options)[]
{
    ("v5 chinese, original", Make(v5Chinese, 0), RapidOcrOptions.Default),
    ("v5 chinese, 4 threads + parallel lines", Make(v5Chinese, 4), fast),
    ("v5 latin, 4 threads + parallel lines", Make(v5Latin, 4), fast),
    ("v6 small, upscale to 736 (original)", Make(v6Small, 4), RapidOcrOptions.PPOCRv6 with { RecMaxDegreeOfParallelism = 4 }),
    ("v6 small, upscale to 480", Make(v6Small, 4), RapidOcrOptions.PPOCRv6 with { LimitSideLen = 480, RecMaxDegreeOfParallelism = 4 }),
    ("v6 small, upscale to 320", Make(v6Small, 4), RapidOcrOptions.PPOCRv6 with { LimitSideLen = 320, RecMaxDegreeOfParallelism = 4 }),
};

var only = args.FirstOrDefault(a => a.StartsWith("--only="))?["--only=".Length..];
var ocrText = new Dictionary<string, string[]>(); // text of the first engine that runs; --translate sends it to Groq
foreach (var (name, create, options) in engines.Where(e => only is null || e.Name.StartsWith(only)))
{
    using var ocr = create();
    var outDir = Directory.CreateDirectory(Path.Combine(phase0, "results", string.Concat(name.Where(char.IsLetterOrDigit)))).FullName;
    ocr.Detect(Path.Combine(phase0, "test-images", cases[0].Id + ".png"), options); // warm-up: the first call pays model init
    Console.WriteLine($"\n===== {name} =====");
    Console.WriteLine($"{"image",-22} {"ms",5} {"chars",8} {"exact lines",15}");
    var mismatches = new List<string>();
    double totalMs = 0, totalF1 = 0;
    foreach (var c in cases)
    {
        var img = Path.Combine(phase0, "test-images", c.Id + ".png");
        OcrResult result = null!;
        var sw = Stopwatch.StartNew();
        for (var run = 0; run < 2; run++) result = ocr.Detect(img, options);
        var ms = sw.Elapsed.TotalMilliseconds / 2;
        var blocks = result.TextBlocks.Select(b => b.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
        string gt = Norm(string.Concat(c.Lines)), got = Norm(string.Concat(blocks));
        double recall = Share(gt, got), precision = Share(got, gt);
        var f1 = recall + precision == 0 ? 0 : 2 * recall * precision / (recall + precision);
        var exact = 0;
        foreach (var line in c.Lines)
        {
            var best = blocks.OrderBy(b => Lev(Norm(line), Norm(b))).FirstOrDefault() ?? "";
            if (Norm(best) == Norm(line)) exact++;
            else mismatches.Add($"  {c.Id}: «{line}» -> «{best}»");
        }
        Console.WriteLine($"{c.Id,-22} {ms,5:F0} {f1,8:P0} {exact,11}/{c.Lines.Length}");
        totalMs += ms; totalF1 += f1;
        ocrText.TryAdd(c.Id, blocks);
        DrawBoxes(img, result, Path.Combine(outDir, c.Id + ".png"));
    }
    Console.WriteLine($"{"AVERAGE",-22} {totalMs / cases.Length,5:F0} {totalF1 / cases.Length,8:P0}");
    Console.WriteLine("Lines that were not exact (expected -> read):");
    mismatches.ForEach(Console.WriteLine);
}

if (translate) await TranslateAll(phase0, cases, ocrText);

// NFKC folds full-width punctuation (？ -> ?) so the score only counts real reading errors.
static string Norm(string s) => new(s.Normalize(NormalizationForm.FormKC).Where(ch => !char.IsWhiteSpace(ch)).ToArray());

// Share of the characters of `a` that also appear in `b` (multiset), insensitive to line order and splits.
static double Share(string a, string b)
{
    var pool = b.GroupBy(ch => ch).ToDictionary(g => g.Key, g => g.Count());
    var hit = 0;
    foreach (var ch in a)
        if (pool.TryGetValue(ch, out var n) && n > 0) { pool[ch] = n - 1; hit++; }
    return a.Length == 0 ? 1 : (double)hit / a.Length;
}

static int Lev(string a, string b)
{
    var d = new int[b.Length + 1];
    for (var j = 0; j <= b.Length; j++) d[j] = j;
    for (var i = 1; i <= a.Length; i++)
    {
        var prev = d[0];
        d[0] = i;
        for (var j = 1; j <= b.Length; j++)
        {
            var tmp = d[j];
            d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1));
            prev = tmp;
        }
    }
    return d[b.Length];
}

static void SelfCheck()
{
    if (Lev("kitten", "sitting") != 3 || Lev("", "abc") != 3) throw new Exception("Lev is broken");
    if (Math.Abs(Share("aab", "ab") - 2.0 / 3) > 1e-9) throw new Exception("Share is broken");
    if (Norm("Hello ？ ") != "Hello?") throw new Exception("Norm is broken");
}

static void DrawBoxes(string imagePath, OcrResult result, string outPath)
{
    using var bmp = SKBitmap.Decode(imagePath);
    using var canvas = new SKCanvas(bmp);
    using var paint = new SKPaint { Color = SKColors.Red, Style = SKPaintStyle.Stroke, StrokeWidth = 2, IsAntialias = true };
    foreach (var block in result.TextBlocks)
    {
        using var path = new SKPath();
        path.AddPoly(block.BoxPoints.Select(p => new SKPoint(p.X, p.Y)).ToArray(), true);
        canvas.DrawPath(path, paint);
    }
    using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(outPath, data.ToArray());
}

static async Task TranslateAll(string phase0, Case[] cases, Dictionary<string, string[]> ocrText)
{
    const string SystemPrompt = """
        You are the translation engine of a screen translator. The user message gives a target language and numbered text blocks [n] that OCR read from one screenshot, in reading order. OCR may contain small mistakes.
        Reply with JSON only, in exactly this shape: {"source_language": "<main language of the blocks, in English, e.g. Chinese (Simplified), Chinese (Traditional), Cantonese, Japanese, English, Spanish>", "blocks": [{"id": <n>, "text": "<translation>"}]}
        Rules: translate every block into the target language the way a native speaker would say it, keeping the tone (slang, politeness), names, numbers and emojis. Use the context of all blocks and fix obvious OCR mistakes. If a block is already in the target language or has nothing to translate (numbers, times, usernames), return it unchanged. No explanations.
        """;
    var keyLine = new[] { ".env", ".env.txt" }.Select(f => Path.Combine(phase0, "..", f)).Where(File.Exists)
        .SelectMany(File.ReadAllLines).FirstOrDefault(l => l.TrimStart().StartsWith("GROQ_API_KEY"))
        ?? throw new InvalidOperationException("GROQ_API_KEY is missing from .env or .env.txt next to the phase0 folder");
    using var http = new HttpClient { BaseAddress = new Uri("https://api.groq.com/openai/v1/") };
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", keyLine.Split('=', 2)[1].Trim().Trim('"', '\''));
    Console.WriteLine("\n===== Groq translation (qwen/qwen3.8-27b) of the OCR text =====");
    foreach (var c in cases)
    {
        var target = c.Id.Contains("_es_") ? "English" : "Spanish";
        var user = $"Target language: {target}\n" + string.Concat(ocrText[c.Id].Select((b, i) => $"\n[{i + 1}] {b}"));
        var body = new
        {
            model = "qwen/qwen3.8-27b",
            temperature = 0.3,
            max_tokens = 1024,
            response_format = new { type = "json_object" },
            messages = new object[] { new { role = "system", content = SystemPrompt }, new { role = "user", content = user } },
        };
        var sw = Stopwatch.StartNew();
        using var resp = await http.PostAsJsonAsync("chat/completions", body);
        var json = await resp.Content.ReadAsStringAsync();
        sw.Stop();
        if (!resp.IsSuccessStatusCode) { Console.WriteLine($"[{c.Id}] HTTP {(int)resp.StatusCode}: {json}"); continue; }
        using var doc = JsonDocument.Parse(json);
        using var answer = JsonDocument.Parse(doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()!);
        Console.WriteLine($"\n[{c.Id}] {sw.ElapsedMilliseconds} ms | detected: {answer.RootElement.GetProperty("source_language").GetString()}");
        foreach (var b in answer.RootElement.GetProperty("blocks").EnumerateArray())
            Console.WriteLine($"  {b.GetProperty("text").GetString()}");
    }
}

record Case(string Id, string[] Lines);
