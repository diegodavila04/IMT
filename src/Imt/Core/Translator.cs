using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Imt.Core;

public sealed record Translation(string SourceLanguage, IReadOnlyList<TranslatedGroup> Groups);

/// One translated text block covering one or more OCR lines (1-based ids, in reading order).
public sealed record TranslatedGroup(int[] Ids, string Text);

/// Error whose message is ready to show to the user.
public sealed class TranslatorException(string message) : Exception(message);

/// Groq chat completions (OpenAI-compatible API).
public sealed class Translator(HttpClient http)
{
    public const string DefaultModel = "qwen/qwen3.8-27b"; // chosen in phase 0 over gpt-oss-20b / gpt-oss-120b

    const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";

    const string SystemPrompt = """
        You translate text that OCR read from a region of a desktop PC screen (apps, web pages, chats, PDFs, games, manga).
        The user message gives the target language, optionally the source language, and numbered lines [n] in reading order.
        OCR may contain small mistakes: fix obvious ones using context. Known OCR limits: the Chinese reader cannot output the Cantonese characters 哋 and 喺 (哋 often appears as 呲 or 地), and Spanish text may lose ¿ ¡ ñ or spaces.
        Group consecutive lines that belong to the same sentence or text block (a sentence wrapped over several lines, or the columns of one vertical speech bubble) and translate each group as a whole. Never merge lines from different chat messages, buttons, menu items or speech bubbles.
        Reply with JSON only, in exactly this shape: {"source_language": "<main language of the text, in English; when it applies use one of these names: Chinese (Simplified), Chinese (Traditional), Cantonese, Japanese, Korean, English, Spanish>", "groups": [{"ids": [<n>, ...], "text": "<translation>"}]}
        Every line id must appear in exactly one group, and groups follow reading order. Always write the translations in the target language, whatever the source language. Translate the way a native speaker would write it on a computer screen (say "click", not "tap"), keeping the tone (slang, politeness), names, numbers and emojis. If a line is already in the target language or has nothing to translate (numbers, times, usernames), return it unchanged. No explanations.
        """;

    const string TooMuchText = "Too much text for one translation. Select a smaller area.";
    const string BadFormat = "The translation came back in an unexpected format. Try again.";
    static readonly TimeSpan MaxAutoWait = TimeSpan.FromSeconds(10);

    /// `target` and `source` are the language names the app shows (see Languages).
    /// `onWait` hears about an automatic retry, so the user knows why it takes longer.
    public async Task<Translation> TranslateAsync(IReadOnlyList<string> lines, string target, string? source, string apiKey, string model,
        CancellationToken ct, Action<string>? onWait = null)
    {
        var user = new StringBuilder($"Target language: {Languages.ForModel(target)}\n");
        if (source is not null) user.Append($"Source language: {Languages.ForModel(source)}\n");
        for (var i = 0; i < lines.Count; i++) user.Append($"\n[{i + 1}] {lines[i]}");

        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = JsonContent.Create(new
                {
                    model,
                    temperature = 0.3,
                    max_tokens = 4096, // room for big snips; Groq's limits count the tokens used, not this cap
                    response_format = new { type = "json_object" },
                    messages = new object[] { new { role = "system", content = SystemPrompt }, new { role = "user", content = user.ToString() } },
                }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            HttpResponseMessage response;
            try { response = await http.SendAsync(request, ct); }
            catch (HttpRequestException) { throw new TranslatorException("No connection to Groq. Check your internet."); }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new TranslatorException("Groq took too long to answer. Try again."); }

            using (response)
            {
                var body = await response.Content.ReadAsStringAsync(ct);
                var code = (int)response.StatusCode;
                var firstTry = attempt == 1;
                if (code is 401 or 403) throw new TranslatorException("Your Groq key is not valid. Check it in the panel.");
                if (code == 429)
                {
                    var wait = RetryWait(response.Headers);
                    if (firstTry && wait is { } w && w <= MaxAutoWait) // the per-minute limit frees up in seconds: wait once instead of failing
                    {
                        onWait?.Invoke($"Groq's per-minute limit was reached. Retrying {In(w)}…");
                        await Task.Delay(w + TimeSpan.FromMilliseconds(250), ct);
                        continue;
                    }
                    throw new TranslatorException($"You reached Groq's free limit. Try again {In(wait)}.");
                }
                if (code == 413) throw new TranslatorException(TooMuchText);
                if (code == 400 && body.Contains("json_validate_failed")) // JSON mode rejected the model's reply; a second try usually works
                {
                    if (firstTry) continue;
                    throw new TranslatorException(BadFormat);
                }
                if (code >= 500) throw new TranslatorException("Groq is having problems right now. Try again.");
                if (code >= 400) throw new TranslatorException($"Groq rejected the request ({code}). If you changed the model in the panel, check its name.");
                return Parse(body, lines.Count);
            }
        }
    }

    /// How long Groq asks to wait after a 429: retry-after, else the reset time of the limit that ran out.
    public static TimeSpan? RetryWait(HttpResponseHeaders headers)
    {
        string? Header(string name) => headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;
        if (double.TryParse(Header("retry-after"), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)) return TimeSpan.FromSeconds(seconds);
        TimeSpan? Reset(string limit) => Header($"x-ratelimit-remaining-{limit}") == "0" ? Duration(Header($"x-ratelimit-reset-{limit}")) : null;
        return new[] { Reset("tokens"), Reset("requests") }.Max();
    }

    /// Go-style durations used by Groq's rate-limit headers: "7.66s", "2m59.56s", "1h0m0s", "134ms".
    public static TimeSpan? Duration(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var m = Regex.Match(text, @"^(?:(?<h>\d+)h)?(?:(?<m>\d+)m)?(?:(?<s>\d+(?:\.\d+)?)s)?$|^(?<ms>\d+(?:\.\d+)?)ms$");
        if (!m.Success) return null;
        double Part(string name) => m.Groups[name].Success ? double.Parse(m.Groups[name].Value, CultureInfo.InvariantCulture) : 0;
        return TimeSpan.FromSeconds(Part("h") * 3600 + Part("m") * 60 + Part("s") + Part("ms") / 1000);
    }

    static string In(TimeSpan? wait) => wait switch
    {
        null => "in a moment",
        { TotalSeconds: < 60 } w => $"in {Math.Max(1, Math.Ceiling(w.TotalSeconds))} s",
        { TotalMinutes: < 60 } w => $"in {Math.Ceiling(w.TotalMinutes)} min",
        { } w => $"in {Math.Ceiling(w.TotalHours)} h",
    };

    /// Trust boundary: the model's JSON is validated. Unknown or repeated line ids are dropped; uncovered lines stay untranslated.
    public static Translation Parse(string body, int lineCount)
    {
        try
        {
            using var envelope = JsonDocument.Parse(body);
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.ValueKind == JsonValueKind.String && finish.GetString() == "length")
                throw new TranslatorException(TooMuchText); // cut off at max_tokens: the JSON is incomplete
            var content = choice.GetProperty("message").GetProperty("content").GetString() ?? "";
            using var answer = JsonDocument.Parse(content);
            var root = answer.RootElement;
            var source = root.TryGetProperty("source_language", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()!.Trim() : "";
            var used = new HashSet<int>();
            var groups = new List<TranslatedGroup>();
            if (root.TryGetProperty("groups", out var list) && list.ValueKind == JsonValueKind.Array)
                foreach (var g in list.EnumerateArray())
                {
                    if (g.ValueKind != JsonValueKind.Object
                        || !g.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String
                        || !g.TryGetProperty("ids", out var ids) || ids.ValueKind != JsonValueKind.Array) continue;
                    var valid = ids.EnumerateArray().Select(Id).Where(id => id >= 1 && id <= lineCount && used.Add(id)).ToArray();
                    if (valid.Length > 0) groups.Add(new TranslatedGroup(valid, text.GetString()!));
                }
            return groups.Count > 0 ? new Translation(source, groups) : throw new TranslatorException("The translation came back empty. Try again.");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new TranslatorException(BadFormat);
        }
    }

    // Models sometimes write ids as strings ("2"); anything else becomes 0 and is dropped.
    static int Id(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number when e.TryGetInt32(out var n) => n,
        JsonValueKind.String when int.TryParse(e.GetString(), out var n) => n,
        _ => 0,
    };
}
