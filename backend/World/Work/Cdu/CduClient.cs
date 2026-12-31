using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PartyTown.Configuration;

namespace PartyTown.World.Work.Cdu;

public sealed record CduEngineer(string Id, string Name);

public sealed record CduTicket(int Number, string Title, int? Issue, string? Branch, int? Pr);

public sealed record CduOrder(
    string Id, string World, string Kind, CduEngineer Engineer, string Identity, CduTicket? Ticket, string Brief,
    IReadOnlyList<string> Colleagues, int Minutes, double Usd);

public sealed record CduCommit(string Sha, string Subject);

public sealed record CduStat(int Files, int Insertions, int Deletions);

public sealed record CduStint(
    string Id, string World, string Kind, CduEngineer Engineer, int? Ticket, string? Branch, int? Pr, long StartedAt, long? EndedAt,
    string? Outcome, double Usd, List<CduCommit>? Commits, CduStat? Stat, string? Said, string? Error);

public sealed record CduPr(int Number, string Url, string Title, string State, bool Draft, string Checks, bool Conflicts);

public sealed record CduAllowance(double Usd, double CapUsd);

public sealed record CduTrouble(int? Status, string Text, long Since);

public sealed record CduBench(string Id, string Name, string World, CduStint? Stint);

public sealed record CduStatus(string Model, List<CduBench> Benches, CduAllowance? Allowance, CduTrouble? Trouble)
{
    public bool Spent => Allowance is { } a && a.Usd >= a.CapUsd;
}

public sealed record CduEntry(long N, long At, string Kind, string Text, string? World, JsonElement? Data)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private JsonElement? Field(string name) => Data is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    public string? Str(string name) => Field(name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    public int? Int(string name) => Field(name) is { ValueKind: JsonValueKind.Number } v ? v.GetInt32() : null;

    public long? Long(string name) => Field(name) is { ValueKind: JsonValueKind.Number } v ? v.GetInt64() : null;

    public T? Read<T>(string name) where T : class => Field(name) is { ValueKind: JsonValueKind.Object } v ? v.Deserialize<T>(Web) : null;
}

public sealed record CduCursor(long News, long Lines);

public sealed record CduFeed(List<CduEntry> News, List<CduEntry> Lines, CduCursor Last);

public sealed class CduException(string message, int? status = null, string? code = null, bool unreached = false) : Exception(message)
{
    public int? Status => status;
    public string? Code => code;
    public bool Refused => unreached || status is >= 400 and < 500;
}

public interface ICdu
{
    bool Enabled { get; }
    Task<CduStatus> StatusAsync(CancellationToken ct);
    Task<CduFeed> FeedAsync(Guid world, long news, long lines, TimeSpan wait, string? running, CancellationToken ct);
    Task<CduStint> SitAsync(CduOrder order, CancellationToken ct);
    Task SayAsync(Guid stint, string from, string text, CancellationToken ct);
    Task StopAsync(Guid stint, CancellationToken ct);
    Task<List<CduEntry>> LinesAsync(Guid stint, long after, CancellationToken ct);
    Task AnswerAsync(string call, string text, bool refused, CancellationToken ct);
}

public sealed class HttpCdu(IConfiguration config, Tailnets tailnets) : ICdu
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan CallBudget = TimeSpan.FromSeconds(20);
    private static readonly HttpClient Direct = new() { Timeout = Timeout.InfiniteTimeSpan };

    private readonly string? _url = config["Cdu:Url"]?.TrimEnd('/');
    private readonly string? _token = config["Cdu:Token"];
    private readonly string? _tailnet = config["Cdu:Tailnet"];

    private sealed record Refusal(string? Error, string? Code);

    public bool Enabled => !string.IsNullOrWhiteSpace(_url);

    public Task<CduStatus> StatusAsync(CancellationToken ct) => ReadAsync<CduStatus>(HttpMethod.Get, "/status", null, CallBudget, ct);

    public Task<CduFeed> FeedAsync(Guid world, long news, long lines, TimeSpan wait, string? running, CancellationToken ct)
    {
        var at = string.IsNullOrWhiteSpace(running) ? string.Empty : $"&running={Uri.EscapeDataString(running)}";
        return ReadAsync<CduFeed>(HttpMethod.Get, $"/feed?world={world}&news={news}&lines={lines}&wait={(int)wait.TotalSeconds}{at}", null, wait + CallBudget, ct);
    }

    public Task<CduStint> SitAsync(CduOrder order, CancellationToken ct) => ReadAsync<CduStint>(HttpMethod.Post, "/stints", order, CallBudget, ct);

    public Task SayAsync(Guid stint, string from, string text, CancellationToken ct) => SendAsync(HttpMethod.Post, $"/stints/{stint}/say", new { from, text }, ct);

    public Task StopAsync(Guid stint, CancellationToken ct) => SendAsync(HttpMethod.Post, $"/stints/{stint}/stop", new { }, ct);

    public Task<List<CduEntry>> LinesAsync(Guid stint, long after, CancellationToken ct)
        => ReadAsync<List<CduEntry>>(HttpMethod.Get, $"/stints/{stint}/lines?after={after}", null, CallBudget, ct);

    public Task AnswerAsync(string call, string text, bool refused, CancellationToken ct)
        => SendAsync(HttpMethod.Post, $"/calls/{Uri.EscapeDataString(call)}", new { text, refused }, ct);

    private Task<T> ReadAsync<T>(HttpMethod method, string path, object? body, TimeSpan budget, CancellationToken ct)
        => ExchangeAsync(method, path, body, budget, async (content, stop) =>
            await content.ReadFromJsonAsync<T>(Web, stop) ?? throw new CduException("The CDU sent nothing."), ct);

    private Task SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
        => ExchangeAsync(method, path, body, CallBudget, (_, _) => Task.FromResult(true), ct);

    private async Task<T> ExchangeAsync<T>(HttpMethod method, string path, object? body, TimeSpan allowed, Func<HttpContent, CancellationToken, Task<T>> read, CancellationToken ct)
    {
        if (!Enabled) throw new CduException("No CDU is configured.");
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(allowed);
        using var request = new HttpRequestMessage(method, _url + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body is not null) request.Content = JsonContent.Create(body, options: Web);
        try
        {
            using var response = await (tailnets.ClientFor(_tailnet) ?? Direct).SendAsync(request, budget.Token);
            if (!response.IsSuccessStatusCode) throw Refused((int)response.StatusCode, await response.Content.ReadAsStringAsync(budget.Token));
            return await read(response.Content, budget.Token);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
        {
            throw new CduException(ex.Message, unreached: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            throw new CduException(ex.Message);
        }
    }

    private static CduException Refused(int status, string raw)
    {
        try
        {
            if (JsonSerializer.Deserialize<Refusal>(raw, Web) is { Error: { Length: > 0 } error } refusal) return new CduException(error, status, refusal.Code);
        }
        catch (JsonException) { return new CduException(WorldStream.Clip(raw, 300), status); }
        return new CduException($"The CDU answered {status}.", status);
    }
}
