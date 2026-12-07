using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Imt.Core;

public sealed record Translation(string SourceLanguage, IReadOnlyList<TranslatedGroup> Groups);

/// One translated text block covering one or more OCR lines (1-based ids, in reading order).
public sealed record TranslatedGroup(int[] Ids, string Text);

/// Error whose message is ready to show to the user.
public sealed class TranslatorException(string message) : Exception(message);

/// Groq chat completions (OpenAI-compatible API).
public sealed class Translator(HttpClient http)
{
    public const string DefaultModel = "qwen/qwen3.8-27b"; // chosen in Fase 0 over gpt-oss-20b / gpt-oss-120b

    const string Endpoint = "https://api.groq.com/openai/v1/chat/completions";

    const string SystemPrompt = """
        You translate text that OCR read from a region of a desktop PC screen (apps, web pages, chats, PDFs, games, manga).
        The user message gives the target language, optionally the source language, and numbered lines [n] in reading order.
        OCR may contain small mistakes: fix obvious ones using context. Known OCR limits: the Chinese reader cannot output the Cantonese characters 哋 and 喺 (哋 often appears as 呲 or 地), and Spanish text may lose ¿ ¡ ñ or spaces.
        Group consecutive lines that belong to the same sentence or text block (a sentence wrapped over several lines, or the columns of one vertical speech bubble) and translate each group as a whole. Never merge lines from different chat messages, buttons, menu items or speech bubbles.
        Reply with JSON only, in exactly this shape: {"source_language": "<main language of the text, written in Spanish: Chino simplificado, Chino tradicional, Cantonés, Japonés, Coreano, Inglés, Español, or another language name in Spanish>", "groups": [{"ids": [<n>, ...], "text": "<translation>"}]}
        Every line id must appear in exactly one group, and groups follow reading order. Always write the translations in the target language, whatever the source language. Translate the way a native speaker would write it on a computer screen (say "click", not "tap"), keeping the tone (slang, politeness), names, numbers and emojis. If a line is already in the target language or has nothing to translate (numbers, times, usernames), return it unchanged. No explanations.
        """;

    /// `target` and `source` are the Spanish names the app shows (e.g. "Inglés"); the model gets them in English.
    public async Task<Translation> TranslateAsync(IReadOnlyList<string> lines, string target, string? source, string apiKey, string model, CancellationToken ct)
    {
        var user = new StringBuilder($"Target language: {Languages.ForModel(target)}\n");
        if (source is not null) user.Append($"Source language: {Languages.ForModel(source)}\n");
        for (var i = 0; i < lines.Count; i++) user.Append($"\n[{i + 1}] {lines[i]}");

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new
            {
                model,
                temperature = 0.3,
                max_tokens = 2048,
                response_format = new { type = "json_object" },
                messages = new object[] { new { role = "system", content = SystemPrompt }, new { role = "user", content = user.ToString() } },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        HttpResponseMessage response;
        try { response = await http.SendAsync(request, ct); }
        catch (HttpRequestException) { throw new TranslatorException("Sin conexión con Groq. Revisa tu internet."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new TranslatorException("Groq tardó demasiado en responder. Intenta de nuevo."); }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var code = (int)response.StatusCode;
            if (code is 401 or 403) throw new TranslatorException("Tu clave de Groq no es válida. Revísala en Ajustes.");
            if (code == 429) throw new TranslatorException($"Llegaste al límite gratuito de Groq. Intenta de nuevo {Wait(response)}.");
            if (code >= 500) throw new TranslatorException("Groq tiene problemas en este momento. Intenta de nuevo.");
            if (code >= 400) throw new TranslatorException($"Groq rechazó la solicitud ({code}). Si cambiaste el modelo en Ajustes, revisa su nombre.");
            return Parse(body, lines.Count);
        }
    }

    static string Wait(HttpResponseMessage r) =>
        r.Headers.RetryAfter?.Delta is { } d ? $"en {Math.Ceiling(d.TotalSeconds)} s" : "en un momento";

    /// Trust boundary: the model's JSON is validated. Unknown or repeated line ids are dropped; uncovered lines stay untranslated.
    public static Translation Parse(string body, int lineCount)
    {
        try
        {
            using var envelope = JsonDocument.Parse(body);
            var content = envelope.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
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
            return groups.Count > 0 ? new Translation(source, groups) : throw new TranslatorException("La traducción llegó vacía. Intenta de nuevo.");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new TranslatorException("La traducción llegó con un formato inesperado. Intenta de nuevo.");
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
