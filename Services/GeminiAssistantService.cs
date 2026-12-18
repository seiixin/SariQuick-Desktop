using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace SihyuPOSPayroll.Services;

/// <summary>
/// Small server-side gateway for Gemini requests. The WPF view never receives or stores
/// the API key; configure GEMINI_API_KEY in the process/user environment instead.
/// </summary>
public sealed class GeminiAssistantService
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(30);
    private static readonly string[] FallbackModels =
    [
        "gemini-3.5-flash-lite",
        "gemini-3-flash-preview",
        "gemini-flash-lite-latest"
    ];

    private static string? _lastWorkingModel;
    private readonly string _configuredModel;

    public GeminiAssistantService()
    {
        _configuredModel = GetEnv("GEMINI_MODEL") ?? "gemini-3.5-flash-lite";
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(GetEnv("GEMINI_API_KEY"));

    public async Task<string> AskAsync(string prompt, CancellationToken cancellationToken = default)
    {
        var body = new
        {
            system_instruction = new { parts = new[] { new { text = SystemInstruction } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = prompt } } } },
            generationConfig = new { temperature = 0.2, maxOutputTokens = 6000 }
        };

        return await SendAsync(body, cancellationToken);
    }

    public async Task<string> ExtractReceiptAsync(string fileName, byte[] imageBytes, string mimeType,
        CancellationToken cancellationToken = default)
    {
        if (imageBytes.Length == 0) throw new InvalidOperationException("The receipt file is empty.");
        if (imageBytes.Length > 10 * 1024 * 1024) throw new InvalidOperationException("Receipt files must be 10 MB or smaller.");

        var body = new
        {
            system_instruction = new { parts = new[] { new { text = SystemInstruction } } },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = ReceiptPrompt },
                        new { inline_data = new { mime_type = mimeType, data = Convert.ToBase64String(imageBytes) } }
                    }
                }
            },
            generationConfig = new { temperature = 0.1, responseMimeType = "application/json", maxOutputTokens = 4096 }
        };

        var result = await SendAsync(body, cancellationToken);
        return StripCodeFences(result);
    }

    private async Task<string> SendAsync(object body, CancellationToken cancellationToken)
    {
        var key = GetEnv("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Gemini is not configured. Set the GEMINI_API_KEY environment variable.");

        var payload = JsonSerializer.Serialize(body);
        var models = BuildCandidateModels();
        string? lastFailure = null;

        for (var pass = 1; pass <= 2; pass++)
        {
            foreach (var model in models)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(key)}";

                try
                {
                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    attemptCts.CancelAfter(AttemptTimeout);

                    using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
                    {
                        Content = new StringContent(payload, Encoding.UTF8, "application/json")
                    };
                    using var response = await Http.SendAsync(request, attemptCts.Token);
                    var responseText = await response.Content.ReadAsStringAsync(attemptCts.Token);

                    if (response.IsSuccessStatusCode)
                    {
                        _lastWorkingModel = model;
                        return ReadResponseText(responseText);
                    }

                    var detail = ReadErrorMessage(responseText);
                    var suffix = string.IsNullOrWhiteSpace(detail) ? string.Empty : $" {detail}";
                    lastFailure = $"Gemini request failed ({(int)response.StatusCode} on {model}).{suffix}";

                    if (!ShouldFallbackOnStatus(response.StatusCode))
                        throw new InvalidOperationException($"{lastFailure} Please check your configuration.");
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    lastFailure = $"Nag-timeout ang AI request ({model}).";
                }
                catch (HttpRequestException ex)
                {
                    lastFailure = $"Hindi makakonekta sa Gemini API ({model}): {ex.Message}";
                }
            }

            if (pass < 2)
                await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken);
        }

        throw new InvalidOperationException($"{lastFailure ?? "Hindi natapos ang AI request."} Subukan muli.");
    }

    private List<string> BuildCandidateModels()
    {
        var list = new List<string>();
        void AddUnique(string? model)
        {
            if (string.IsNullOrWhiteSpace(model)) return;
            var trimmed = model.Trim();
            if (!list.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                list.Add(trimmed);
        }

        // Prefer a model already proven working in this session before retrying a slow env default.
        AddUnique(_lastWorkingModel);
        AddUnique(_configuredModel);
        foreach (var fallback in FallbackModels)
            AddUnique(fallback);

        return list;
    }

    private static bool ShouldFallbackOnStatus(HttpStatusCode statusCode) =>
        statusCode is
            HttpStatusCode.NotFound or
            HttpStatusCode.RequestTimeout or
            HttpStatusCode.TooManyRequests or
            HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.GatewayTimeout;

    private static string ReadResponseText(string responseText)
    {
        using var json = JsonDocument.Parse(responseText);
        var root = json.RootElement;

        if (!root.TryGetProperty("candidates", out var candidates) ||
            candidates.ValueKind != JsonValueKind.Array ||
            candidates.GetArrayLength() == 0)
        {
            if (root.TryGetProperty("promptFeedback", out var feedback) &&
                feedback.TryGetProperty("blockReason", out var blockReason))
            {
                throw new InvalidOperationException($"Na-block ng AI safety filter ang request ({blockReason.GetString()}).");
            }

            throw new InvalidOperationException("Walang response mula sa AI. Subukan muli.");
        }

        var candidate = candidates[0];
        var answerParts = new List<string>();
        var fallbackParts = new List<string>();

        if (candidate.TryGetProperty("content", out var content) &&
            content.TryGetProperty("parts", out var parts) &&
            parts.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in parts.EnumerateArray())
            {
                if (!part.TryGetProperty("text", out var textNode) || textNode.ValueKind != JsonValueKind.String)
                    continue;

                var partText = textNode.GetString();
                if (string.IsNullOrWhiteSpace(partText))
                    continue;

                var isThought = part.TryGetProperty("thought", out var thoughtNode) && thoughtNode.ValueKind == JsonValueKind.True;
                if (isThought)
                    fallbackParts.Add(partText);
                else
                    answerParts.Add(partText);
            }
        }

        var combined = string.Join("\n", answerParts.Count > 0 ? answerParts : fallbackParts).Trim();
        if (!string.IsNullOrWhiteSpace(combined))
            return combined;

        if (candidate.TryGetProperty("finishReason", out var finishReason))
            throw new InvalidOperationException($"Hindi nakapaglabas ng sagot ang AI ({finishReason.GetString()}). Subukan muli.");

        return "Walang response mula sa AI.";
    }

    private static string StripCodeFences(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
            return trimmed;

        var firstNewline = trimmed.IndexOf('\n');
        if (firstNewline < 0)
            return trimmed;

        var withoutStart = trimmed[(firstNewline + 1)..];
        var lastFence = withoutStart.LastIndexOf("```", StringComparison.Ordinal);
        return (lastFence >= 0 ? withoutStart[..lastFence] : withoutStart).Trim();
    }

    private static string? ReadErrorMessage(string responseText)
    {
        try
        {
            using var json = JsonDocument.Parse(responseText);
            if (json.RootElement.TryGetProperty("error", out var error) &&
                error.TryGetProperty("message", out var message))
                return message.GetString();
        }
        catch (JsonException) { }

        return null;
    }

    private static string? GetEnv(string name) =>
        Environment.GetEnvironmentVariable(name)
        ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User)
        ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);

    private const string SystemInstruction = "You are SariQuick AI Owner Assistant. Answer in concise Filipino, English, or Taglish. You may analyze only the supplied store context. Never invent values and never execute SQL or code. When the owner explicitly requests an inventory quantity or selling-price change, return only the structured action format requested by the application; the application validates item IDs, store scope, quantities, prices, and performs the database transaction. Never invent an item or change amount. Receipt extraction remains an untrusted draft that the owner must review before posting. Return clear dates, currency, uncertainty, and next actions.";

    private const string ReceiptPrompt = "Read this purchase receipt once and return ONLY valid JSON with this shape: {\"supplier\":null,\"receipt_date\":null,\"currency\":\"PHP\",\"subtotal\":null,\"tax\":null,\"total\":null,\"confidence\":0,\"warnings\":[],\"items\":[{\"name\":\"\",\"clean_name\":\"\",\"suggested_category\":null,\"quantity\":null,\"unit\":null,\"unit_cost\":null,\"line_total\":null,\"expiry_date\":null,\"confidence\":0,\"warning\":null}]}. Use null for unreadable fields, never guess, expand abbreviated POS item names into clean_name when clear (keeping exact variant/flavor/size), and add warnings for blurry/cropped/handwritten text, arithmetic mismatches, or duplicate-looking receipts.";
}
