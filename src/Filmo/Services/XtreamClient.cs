using System.Net.Http;
using System.Text.Json;

namespace Filmo;

/// <summary>API "player_api.php" usada pela maioria dos provedores IPTV.</summary>
public class XtreamClient
{
    private readonly HttpClient _http;
    private readonly string _server, _user, _pass;

    public XtreamClient(HttpClient http, string server, string user, string pass)
    {
        _server = server.Trim().TrimEnd('/');
        if (!_server.Contains("://")) _server = "http://" + _server;
        (_http, _user, _pass) = (http, user, pass);
    }

    private async Task<JsonElement> Get(string action)
    {
        var url = $"{_server}/player_api.php?username={Uri.EscapeDataString(_user)}&password={Uri.EscapeDataString(_pass)}";
        if (action.Length > 0) url += "&action=" + action;
        using var stream = await _http.GetStreamAsync(url);
        using var doc = await JsonDocument.ParseAsync(stream);
        return doc.RootElement.Clone();
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? v.ToString() : "";

    private static IEnumerable<JsonElement> Array(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : Enumerable.Empty<JsonElement>();

    private string StreamUrl(string kind, string id, string ext) =>
        $"{_server}/{kind}/{Uri.EscapeDataString(_user)}/{Uri.EscapeDataString(_pass)}/{id}.{ext}";

    public async Task<List<MediaItem>> LoadAsync()
    {
        var auth = await Get("");
        if (!auth.TryGetProperty("user_info", out var info) || Str(info, "auth") == "0")
            throw new InvalidOperationException("Usuário ou senha recusados pelo servidor.");

        var items = new List<MediaItem>();
        await LoadKind(items, MediaKind.Live, "get_live_categories", "get_live_streams");
        await LoadKind(items, MediaKind.Movie, "get_vod_categories", "get_vod_streams");
        await LoadKind(items, MediaKind.Series, "get_series_categories", "get_series");
        return items;
    }

    private async Task LoadKind(List<MediaItem> items, MediaKind kind, string catAction, string listAction)
    {
        var categories = Array(await Get(catAction))
            .GroupBy(c => Str(c, "category_id"))
            .ToDictionary(g => g.Key, g => Str(g.First(), "category_name"));

        foreach (var e in Array(await Get(listAction)))
        {
            var item = new MediaItem
            {
                Kind = kind,
                Name = Str(e, "name"),
                Category = categories.GetValueOrDefault(Str(e, "category_id")) is { Length: > 0 } c ? c : "Sem categoria",
                Logo = Str(e, kind == MediaKind.Series ? "cover" : "stream_icon"),
            };
            var id = Str(e, kind == MediaKind.Series ? "series_id" : "stream_id");
            if (id.Length == 0) continue;
            if (kind == MediaKind.Live) item.Url = StreamUrl("live", id, "ts");
            else if (kind == MediaKind.Movie)
                item.Url = StreamUrl("movie", id, Str(e, "container_extension") is { Length: > 0 } x ? x : "mp4");
            else
            {
                item.SeriesId = id;
                item.Plot = Str(e, "plot");
                if (DateTime.TryParse(Str(e, "releaseDate"), out var d)) item.Year = d.Year;
            }
            Classifier.Apply(item, Str(e, "is_adult") == "1");
            items.Add(item);
        }
    }

    public async Task<List<MediaItem>> EpisodesAsync(MediaItem show)
    {
        var root = await Get("get_series_info&series_id=" + Uri.EscapeDataString(show.SeriesId!));
        var list = new List<MediaItem>();
        if (!root.TryGetProperty("episodes", out var seasons)) return list;
        var groups = seasons.ValueKind == JsonValueKind.Object ? seasons.EnumerateObject().Select(p => p.Value) : Array(seasons);
        foreach (var season in groups)
            foreach (var e in Array(season))
            {
                var id = Str(e, "id");
                if (id.Length == 0) continue;
                int.TryParse(Str(e, "season"), out var s);
                int.TryParse(Str(e, "episode_num"), out var n);
                list.Add(new MediaItem
                {
                    Kind = MediaKind.Series, Name = Str(e, "title"), Category = show.Category, Logo = show.Logo,
                    Season = s, Number = n, Rating = show.Rating, IsKids = show.IsKids,
                    Url = StreamUrl("series", id, Str(e, "container_extension") is { Length: > 0 } x ? x : "mp4"),
                });
            }
        return list;
    }
}
