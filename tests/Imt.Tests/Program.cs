using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Text.Json;
using Imt.Core;

// Usage: Imt.Tests [fase0 folder] [--groq]   (--groq makes one real call; needs GROQ_API_KEY)
Console.OutputEncoding = Encoding.UTF8;
var failures = 0;
void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "OK   " : "FALLA")} {what}");
    if (!ok) failures++;
}
static bool ThrowsTranslatorError(Action action)
{
    try { action(); return false; }
    catch (TranslatorException) { return true; }
}

// Shortcut parsing
Check(Hotkeys.Parse("Win+Shift+Q") == (Hotkeys.Win | Hotkeys.Shift, 'Q'), "atajo Win+Shift+Q");
Check(Hotkeys.Parse("ctrl + alt + f5") == (Hotkeys.Ctrl | Hotkeys.Alt, 0x74u), "atajo con F5, minúsculas y espacios");
Check(Hotkeys.Parse("Q") is null && Hotkeys.Parse("Win+Shift") is null && Hotkeys.Parse("Win+Q+W") is null && Hotkeys.Parse("Win+F99") is null, "atajos inválidos se rechazan");

// Reading order
OcrLine[] manga = [new("早く逃げろ!", new RectangleF(60, 40, 30, 200)), new("やばいもう時間がない!", new RectangleF(110, 40, 30, 300))];
var bubble = ReadingOrder.Sort(manga);
Check(bubble.Count == 1 && bubble[0].Text == "やばいもう時間がない!早く逃げろ!", "manga vertical: columnas del mismo globo unidas, de derecha a izquierda");
OcrLine[] twoBubbles = [new("早く逃げろ!", new RectangleF(10, 40, 30, 200)), new("やばいもう時間がない!", new RectangleF(300, 40, 30, 300))];
Check(ReadingOrder.Sort(twoBubbles).Count == 2, "manga vertical: globos separados no se unen");
OcrLine[] rows = [new("B", new RectangleF(200, 10, 50, 20)), new("C", new RectangleF(10, 50, 50, 20)), new("A", new RectangleF(10, 12, 50, 20))];
Check(string.Concat(ReadingOrder.Sort(rows).Select(l => l.Text)) == "ABC", "texto horizontal: por filas y de izquierda a derecha");

// Fitting the translation into the original box (fake measurer: 30 chars in a 100 px wide, 40 px tall box)
static double FakeHeight(int chars, double size) => size * 1.2 * Math.Ceiling(chars * size * 0.5 / 100);
var fit = Layout.FitFont(s => FakeHeight(30, s), 40, 10, 30);
Check(fit.Size > 10 && fit.Height <= 40, $"la letra se ajusta para caber en la caja (tamaño {fit.Size:F1})");
var tooLong = Layout.FitFont(s => FakeHeight(500, s), 40, 10, 30);
Check(tooLong.Size == 10 && tooLong.Height > 40, "si no cabe ni con la letra mínima, el bloque crece");
Check(Layout.Median([(250, 250, 250), (0, 0, 0), (252, 252, 252)]) == (250, 250, 250), "color de fondo = mediana (ignora los pixeles del texto)");
Check(Layout.IsDark((32, 44, 51)) && !Layout.IsDark((239, 231, 222)), "fondo oscuro -> letra blanca; fondo claro -> letra negra");

// Groq response validation (trust boundary)
static string Envelope(string content) => JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
var good = Translator.Parse(Envelope("""{"source_language":"Japonés","groups":[{"ids":[1,2],"text":"¡Ya no hay tiempo!"},{"ids":[3],"text":"Cancelar"}]}"""), 3);
Check(good.SourceLanguage == "Japonés" && good.Groups.Count == 2 && good.Groups[0].Ids.SequenceEqual([1, 2]), "respuesta válida de Groq");
var messy = Translator.Parse(Envelope("""{"source_language":"Inglés","groups":[{"ids":[1,99],"text":"a"},{"ids":[1],"text":"repetido"},{"ids":["2"],"text":"b"},{"text":"sin ids"}]}"""), 2);
Check(messy.Groups.Count == 2 && messy.Groups[0].Ids.SequenceEqual([1]) && messy.Groups[1].Ids.SequenceEqual([2]), "ids inexistentes o repetidos se descartan");
Check(ThrowsTranslatorError(() => Translator.Parse(Envelope("esto no es JSON"), 2))
      && ThrowsTranslatorError(() => Translator.Parse("{}", 2))
      && ThrowsTranslatorError(() => Translator.Parse(Envelope("""{"groups":[]}"""), 2)), "respuesta rota -> mensaje claro para el usuario");

// Language list
Check(Languages.Matches("Japonés", "japo") && Languages.Matches("Chino tradicional", "TRADICIONAL") && !Languages.Matches("Inglés", "chino"), "búsqueda de idiomas sin acentos ni mayúsculas");
Check(Languages.All.Contains("Español") && Languages.All.Contains("Cantonés") && Languages.All.Length == Languages.All.Distinct().Count(), "lista de idiomas sin repetidos");
Check(Languages.ForModel("Inglés") == "English" && Languages.ForModel("Chino tradicional") == "Traditional Chinese" && Languages.ForModel("Klingon") == "Klingon", "al modelo le llegan los idiomas en inglés");

// OCR on the Fase 0 reference images
var fase0 = args.FirstOrDefault(a => !a.StartsWith("--")) ?? @"D:\Projects\IMT\fase0";
using var ocr = new OcrEngine(Path.Combine(AppContext.BaseDirectory, "models"));
List<OcrLine> Read(string id) => ocr.Read(File.ReadAllBytes(Path.Combine(fase0, "test-images", id + ".png")));
string Text(string id) => string.Concat(Read(id).Select(l => l.Text));
Read("01_zh_hans_web"); // warm-up
var images = Directory.GetFiles(Path.Combine(fase0, "test-images"), "*.png").Select(f => Path.GetFileNameWithoutExtension(f)!).ToArray();
var clock = Stopwatch.StartNew();
foreach (var id in images) Read(id);
Console.WriteLine($"      (lectura promedio: {clock.ElapsedMilliseconds / images.Length} ms por recorte, {images.Length} imágenes)");
Check(Text("01_zh_hans_web").Contains("请重新启动应用程序"), "OCR chino simplificado");
Check(Text("03_zh_hant_game").Contains("獲得經驗值"), "OCR chino tradicional sin mezclar simplificado");
Check(Text("05_ja_ui").Contains("パスワードを確認"), "OCR japonés");
var vertical = Read("06_ja_vertical_manga");
Check(vertical.Count == 1 && vertical[0].Text.StartsWith("やばい") && vertical[0].Text.Contains("逃げろ"), "OCR manga vertical: un solo globo, de derecha a izquierda");
var spanish = Text("08_es_chat");
Check(spanish.Contains("niño") && spanish.Contains("¿te parece"), "OCR español con ñ y ¿ (relee con el modelo latino)");
Check(Text("07_en_game").Contains("lowkey insane"), "OCR inglés");

// One real translation, only when asked (uses 1 of the 1,000 free daily requests)
if (args.Contains("--groq"))
{
    var key = Environment.GetEnvironmentVariable("GROQ_API_KEY");
    if (key is null) Check(false, "falta GROQ_API_KEY para la prueba con Groq");
    else
    {
        var lines = Read("05_ja_ui").Select(l => l.Text).ToList();
        clock.Restart();
        var t = await new Translator(new HttpClient()).TranslateAsync(lines, "Español", null, key, Translator.DefaultModel, CancellationToken.None);
        Console.WriteLine($"      Groq: {clock.ElapsedMilliseconds} ms | {t.SourceLanguage} | {string.Join(" / ", t.Groups.Select(g => g.Text))}");
        Check(t.SourceLanguage.Contains("Japon") && t.Groups.SelectMany(g => g.Ids).Order().SequenceEqual(Enumerable.Range(1, lines.Count)), "traducción real con Groq cubre todas las líneas");
        // Regression: Chinese -> "Inglés" used to come back in Spanish.
        var game = Read("03_zh_hant_game").Select(l => l.Text).ToList();
        var english = string.Join(" ", (await new Translator(new HttpClient()).TranslateAsync(game, "Inglés", null, key, Translator.DefaultModel, CancellationToken.None)).Groups.Select(g => g.Text));
        Console.WriteLine($"      Groq (chino tradicional -> inglés): {english}");
        Check(System.Text.RegularExpressions.Regex.IsMatch(english, @"\b(the|you|this|game|story)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
              && !System.Text.RegularExpressions.Regex.IsMatch(english, "[¿¡ñáéíóú]"), "destino Inglés desde chino sale en inglés (no en español)");
    }
}

Console.WriteLine(failures == 0 ? "\nTodas las pruebas pasaron." : $"\n{failures} prueba(s) fallaron.");
return failures == 0 ? 0 : 1;
