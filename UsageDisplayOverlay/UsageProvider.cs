using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace UsageDisplayOverlay;

internal sealed class UsageProvider
{
    private static readonly TimeSpan RpcRefreshInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RpcTimeout = TimeSpan.FromSeconds(8);
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    private readonly string _usagePath;
    private readonly string _debugPath;
    private readonly string _authPath;
    private UsageSnapshot _last = UsageSnapshot.Unavailable;
    private DateTimeOffset _lastRpcAttempt = DateTimeOffset.MinValue;

    public UsageProvider(string appDirectory)
    {
        _usagePath = Path.Combine(appDirectory, "usage.json");
        _debugPath = Path.Combine(appDirectory, "rpc-debug.log");
        _authPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "auth.json");
        EnsureUsageFile();
    }

    public UsageSnapshot Read()
    {
        if (DateTimeOffset.Now - _lastRpcAttempt > RpcRefreshInterval)
        {
            _lastRpcAttempt = DateTimeOffset.Now;
            var oauthSnapshot = TryReadFromOAuthApi();
            if (oauthSnapshot is not null)
            {
                _last = oauthSnapshot;
                return _last;
            }

            var rpcSnapshot = TryReadFromCodexRpc();
            if (rpcSnapshot is not null)
            {
                _last = rpcSnapshot;
                return _last;
            }
        }

        if (_last.IsReal)
        {
            return _last with { UpdatedAt = DateTimeOffset.Now };
        }

        try
        {
            if (!File.Exists(_usagePath))
            {
                return UsageSnapshot.Unavailable with { UpdatedAt = DateTimeOffset.Now };
            }

            using var stream = File.OpenRead(_usagePath);
            var payload = JsonSerializer.Deserialize<UsagePayload>(stream, JsonOptions);
            if (payload is null) return _last;

            _last = new UsageSnapshot(
                payload.FiveHourRemaining,
                payload.FiveHourTotal,
                payload.SevenDayRemaining,
                payload.SevenDayTotal,
                DateTimeOffset.Now,
                payload.Source == "real",
                payload.Source);
        }
        catch
        {
            _last = UsageSnapshot.Unavailable with { UpdatedAt = DateTimeOffset.Now };
        }

        return _last;
    }

    private UsageSnapshot? TryReadFromOAuthApi()
    {
        try
        {
            if (!File.Exists(_authPath)) return null;

            using var authDoc = JsonDocument.Parse(File.ReadAllText(_authPath));
            if (!authDoc.RootElement.TryGetProperty("tokens", out var tokens)
                || !tokens.TryGetProperty("access_token", out var accessTokenElement))
            {
                return null;
            }

            var accessToken = accessTokenElement.GetString();
            if (string.IsNullOrWhiteSpace(accessToken)) return null;

            using var request = new HttpRequestMessage(HttpMethod.Get, "https://chatgpt.com/backend-api/wham/usage");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = Http.Send(request);
            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
            {
                WriteDebug($"OAuth usage API returned {(int)response.StatusCode} {response.ReasonPhrase}.", body, "");
                return null;
            }

            using var usageDoc = JsonDocument.Parse(body);
            if (!usageDoc.RootElement.TryGetProperty("rate_limit", out var rateLimit)) return null;
            if (!rateLimit.TryGetProperty("primary_window", out var primary)) return null;
            if (!rateLimit.TryGetProperty("secondary_window", out var secondary)) return null;
            if (!TryGetDouble(primary, "used_percent", out var primaryUsed)) return null;
            if (!TryGetDouble(secondary, "used_percent", out var secondaryUsed)) return null;

            WriteDebug("OAuth usage API snapshot parsed.", RedactUsageBody(body), "");
            return new UsageSnapshot(
                FiveHourRemaining: Math.Clamp(100.0 - primaryUsed, 0.0, 100.0),
                FiveHourTotal: 100,
                SevenDayRemaining: Math.Clamp(100.0 - secondaryUsed, 0.0, 100.0),
                SevenDayTotal: 100,
                UpdatedAt: DateTimeOffset.Now,
                IsReal: true,
                Source: "oauth-api");
        }
        catch (Exception ex)
        {
            WriteDebug("OAuth usage API failed: " + ex, "", "");
            return null;
        }
    }

    private UsageSnapshot? TryReadFromCodexRpc()
    {
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = "codex",
                Arguments = "-s read-only -a untrusted app-server",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            var output = new StringBuilder();
            var error = new StringBuilder();
            var responses = new List<JsonElement>();

            process.OutputDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                output.AppendLine(e.Data);
                if (TryParseJson(e.Data, out var doc))
                {
                    responses.Add(doc.RootElement.Clone());
                    doc.Dispose();
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) error.AppendLine(e.Data);
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            Send(process, 1, "initialize", new { clientInfo = new { name = "usage-display-overlay", version = "0.1.0" } });
            Send(process, 2, "account/rateLimits/read", new { });

            var deadline = DateTimeOffset.Now + RpcTimeout;
            while (DateTimeOffset.Now < deadline)
            {
                var snapshot = TryParseSnapshot(responses);
                if (snapshot is not null)
                {
                    TryStop(process);
                    WriteDebug("RPC snapshot parsed.", output.ToString(), error.ToString());
                    return snapshot;
                }

                Thread.Sleep(80);
            }

            TryStop(process);
            WriteDebug("RPC timed out or response was unparseable.", output.ToString(), error.ToString());
        }
        catch (Exception ex)
        {
            WriteDebug("RPC failed: " + ex, "", "");
        }

        return null;
    }

    private static void Send(Process process, int id, string method, object parameters)
    {
        var payload = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            method,
            @params = parameters
        });
        process.StandardInput.WriteLine(payload);
        process.StandardInput.Flush();
    }

    private UsageSnapshot? TryParseSnapshot(List<JsonElement> responses)
    {
        foreach (var response in responses.ToArray())
        {
            if (!response.TryGetProperty("id", out var id) || id.GetInt32() != 2) continue;
            if (!response.TryGetProperty("result", out var result)) continue;

            var root = result;
            if (result.TryGetProperty("rate_limit", out var snake)) root = snake;
            if (result.TryGetProperty("rateLimit", out var camel)) root = camel;
            if (result.TryGetProperty("rate_limits", out var snakePlural)) root = snakePlural;
            if (result.TryGetProperty("rateLimits", out var camelPlural)) root = camelPlural;

            var primary = FindObject(root, "primary_window", "primaryWindow", "primary", "session", "five_hour", "fiveHour");
            var secondary = FindObject(root, "secondary_window", "secondaryWindow", "secondary", "weekly", "week", "seven_day", "sevenDay");

            if (primary is null || secondary is null) continue;

            var five = ExtractPercent(primary.Value);
            var seven = ExtractPercent(secondary.Value);
            if (five is null || seven is null) continue;

            return new UsageSnapshot(
                FiveHourRemaining: five.Value,
                FiveHourTotal: 100,
                SevenDayRemaining: seven.Value,
                SevenDayTotal: 100,
                UpdatedAt: DateTimeOffset.Now,
                IsReal: true,
                Source: "codex-rpc");
        }

        return null;
    }

    private static JsonElement? FindObject(JsonElement root, params string[] names)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;

        foreach (var property in root.EnumerateObject())
        {
            if (names.Any(name => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                && property.Value.ValueKind == JsonValueKind.Object)
            {
                return property.Value;
            }
        }

        foreach (var property in root.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                var nested = FindObject(property.Value, names);
                if (nested is not null) return nested;
            }
        }

        return null;
    }

    private static double? ExtractPercent(JsonElement window)
    {
        foreach (var name in new[]
        {
            "remaining_percent", "remainingPercent", "percent_remaining", "percentRemaining",
            "remaining_percentage", "remainingPercentage"
        })
        {
            if (TryGetDouble(window, name, out var value)) return NormalizePercent(value);
        }

        if (TryGetDouble(window, "percent", out var percent)) return NormalizePercent(percent);

        var remaining = TryFindNumber(window, "remaining");
        var total = TryFindNumber(window, "total") ?? TryFindNumber(window, "limit") ?? TryFindNumber(window, "maximum");
        if (remaining is not null && total is > 0)
        {
            return Math.Clamp(remaining.Value / total.Value * 100.0, 0.0, 100.0);
        }

        var used = TryFindNumber(window, "used");
        if (used is not null && total is > 0)
        {
            return Math.Clamp((1.0 - used.Value / total.Value) * 100.0, 0.0, 100.0);
        }

        return null;
    }

    private static double NormalizePercent(double value)
    {
        return Math.Clamp(value <= 1.0 ? value * 100.0 : value, 0.0, 100.0);
    }

    private static bool TryGetDouble(JsonElement element, string name, out double value)
    {
        value = 0;
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var property)) return false;
        if (property.ValueKind != JsonValueKind.Number) return false;
        return property.TryGetDouble(out value);
    }

    private static double? TryFindNumber(JsonElement element, string namePart)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Contains(namePart, StringComparison.OrdinalIgnoreCase)
                && property.Value.ValueKind == JsonValueKind.Number
                && property.Value.TryGetDouble(out var value))
            {
                return value;
            }
        }

        return null;
    }

    private static bool TryParseJson(string text, out JsonDocument document)
    {
        try
        {
            document = JsonDocument.Parse(text);
            return true;
        }
        catch
        {
            document = null!;
            return false;
        }
    }

    private static string RedactUsageBody(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("rate_limit", out var rateLimit))
            {
                return "rate_limit missing";
            }

            return JsonSerializer.Serialize(rateLimit, JsonOptions);
        }
        catch
        {
            return "usage body unavailable";
        }
    }

    private static void TryStop(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
        }
    }

    private void WriteDebug(string message, string output, string error)
    {
        try
        {
            File.WriteAllText(_debugPath, $"{DateTimeOffset.Now:u}\n{message}\n\nSTDOUT:\n{output}\nSTDERR:\n{error}");
        }
        catch
        {
        }
    }

    private void EnsureUsageFile()
    {
        if (File.Exists(_usagePath)) return;

        var payload = new UsagePayload
        {
            Source = "unavailable",
            FiveHourRemaining = 0,
            FiveHourTotal = 0,
            SevenDayRemaining = 0,
            SevenDayTotal = 0
        };

        File.WriteAllText(_usagePath, JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private sealed class UsagePayload
    {
        public string Source { get; set; } = "unavailable";
        public double FiveHourRemaining { get; set; }
        public double FiveHourTotal { get; set; }
        public double SevenDayRemaining { get; set; }
        public double SevenDayTotal { get; set; }
    }
}
