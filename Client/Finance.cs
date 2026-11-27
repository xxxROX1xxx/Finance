using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Finance;

public sealed class Row : Dictionary<string, object?>
{
    public Row() : base(StringComparer.OrdinalIgnoreCase) { }
    public string S(string key) => TryGetValue(key, out var v) ? v?.ToString() ?? "" : "";
    public decimal Money(string key) => TryGetValue(key, out var v) && v != null ? Convert.ToDecimal(v) : 0;
    public bool Flag(string key) => TryGetValue(key, out var v) && Convert.ToBoolean(v);
    public string Id => S("id");
    public override string ToString() => S("name");
    public static Row Of(params (string key, object? value)[] pairs)
    {
        var row = new Row();
        foreach (var (key, value) in pairs) row[key] = value;
        return row;
    }
}

interface IFinanceApi : IDisposable
{
    Task<Row> Login(string username, string password);
    Task<List<Row>> Get(string path);
    Task Save(string method, string path, Row? body = null);
}

sealed class RealApi(string address) : IFinanceApi
{
    readonly HttpClient client = new() { BaseAddress = new Uri(address.TrimEnd('/') + "/api/"), Timeout = TimeSpan.FromSeconds(15) };
    async Task<JsonNode?> Send(string method, string path, Row? body = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            string? message = null;
            try { message = JsonNode.Parse(text)?["error"]?.ToString(); } catch (System.Text.Json.JsonException) { }
            throw new InvalidOperationException(message ?? $"Ошибка сервера ({(int)response.StatusCode})");
        }
        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }
    static Row Parse(JsonObject obj)
    {
        var row = new Row();
        foreach (var (key, node) in obj)
            row[key] = node is JsonValue value && value.TryGetValue<decimal>(out var n) ? n : node?.ToString();
        return row;
    }
    public async Task<Row> Login(string username, string password)
    {
        var data = Parse((await Send("POST", "auth/login", Row.Of(("username", username), ("password", password))))!.AsObject());
        if (data.S("token") == "") throw new InvalidOperationException("Сервер не вернул токен.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data.S("token"));
        return data;
    }
    public async Task<List<Row>> Get(string path)
    {
        var result = new List<Row>();
        void Add(JsonArray items, int depth)
        {
            foreach (var item in items.OfType<JsonObject>())
            {
                var row = Parse(item);
                if (depth > 0) row["name"] = new string(' ', depth * 3) + row.S("name");
                result.Add(row);
                if (item["children"] is JsonArray children) Add(children, depth + 1);
            }
        }
        Add((await Send("GET", path))!.AsArray(), 0);
        return result;
    }
    public async Task Save(string method, string path, Row? body = null) => _ = await Send(method, path, body);
    public void Dispose() => client.Dispose();
}
