using System.IO;
using System.Text.RegularExpressions;

namespace Filmo;

public static partial class M3uParser
{
    [GeneratedRegex("([A-Za-z0-9_-]+)=\"([^\"]*)\"")]
    private static partial Regex Attr();
    [GeneratedRegex(@"^(?<title>.*?)[\s._\-|]*(?:\b[Ss](?<s>\d{1,2})\s*[\._\-]?\s*[Ee](?<e>\d{1,4})\b|\b(?<s>\d{1,2})x(?<e>\d{2,3})\b)")]
    private static partial Regex EpisodeRx();

    public static List<MediaItem> Parse(TextReader reader)
    {
        var items = new List<MediaItem>();
        var series = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
        string? info = null, group = null;
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase)) { info = line; continue; }
            if (line.StartsWith("#EXTGRP:", StringComparison.OrdinalIgnoreCase)) { group = line[8..].Trim(); continue; }
            if (line[0] == '#') continue;
            if (info != null) Add(items, series, info, group, line);
            info = group = null;
        }
        return items;
    }

    private static void Add(List<MediaItem> items, Dictionary<string, MediaItem> series, string info, string? extGroup, string url)
    {
        var attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Attr().Matches(info)) attrs[m.Groups[1].Value] = m.Groups[2].Value.Trim();

        // O título vem depois da primeira vírgula fora de aspas.
        var name = "";
        var quoted = false;
        for (var i = 0; i < info.Length; i++)
        {
            if (info[i] == '"') quoted = !quoted;
            else if (info[i] == ',' && !quoted) { name = info[(i + 1)..].Trim(); break; }
        }
        if (name.Length == 0) name = attrs.GetValueOrDefault("tvg-name", url);

        var category = attrs.GetValueOrDefault("group-title") is { Length: > 0 } g ? g
            : extGroup is { Length: > 0 } ? extGroup : "Sem categoria";

        var item = new MediaItem { Name = name, Url = url, Category = category, Logo = attrs.GetValueOrDefault("tvg-logo", "") };
        item.Kind = DetectKind(url, category, name);
        Classifier.Apply(item);

        if (item.Kind != MediaKind.Series) { items.Add(item); return; }

        var ep = ParseEpisode(name);
        item.Season = ep?.Season ?? 1;
        item.Number = ep?.Number ?? 0;
        AddEpisode(items, series, item, ep is { Title.Length: > 0 } e ? e.Title : name, category);
    }

    /// <summary>"Série S01E02" ou "Série 1x02".</summary>
    public static (string Title, int Season, int Number)? ParseEpisode(string name)
    {
        var m = EpisodeRx().Match(name);
        return m.Success ? (m.Groups["title"].Value.Trim(), int.Parse(m.Groups["s"].Value), int.Parse(m.Groups["e"].Value)) : null;
    }

    /// <summary>Junta o episódio à série de mesmo nome e categoria, criando-a se preciso.</summary>
    public static void AddEpisode(List<MediaItem> items, Dictionary<string, MediaItem> series, MediaItem item, string title, string category)
    {
        var key = category + "\n" + title;
        if (!series.TryGetValue(key, out var show))
        {
            show = new MediaItem { Name = title, Category = category, Logo = item.Logo, Kind = MediaKind.Series, Episodes = new() };
            show.SeriesId = key;
            Classifier.Apply(show);
            series[key] = show;
            items.Add(show);
        }
        if (item.Number == 0) item.Number = show.Episodes!.Count + 1;
        show.Rating = Math.Max(show.Rating, item.Rating);
        show.IsKids &= show.Rating == 0;
        show.Episodes!.Add(item);
    }

    public static MediaKind DetectKind(string url, string category, string name)
    {
        var u = url.ToLowerInvariant();
        var path = u.Split('?')[0];
        if (u.Contains("/series/")) return MediaKind.Series;
        if (u.Contains("/movie/")) return MediaKind.Movie;
        var isFile = path.EndsWith(".mp4") || path.EndsWith(".mkv") || path.EndsWith(".avi") || path.EndsWith(".mov");
        var cat = Classifier.Fold(category);
        // Arquivo ou categoria de VOD; um canal ao vivo chamado "Filmes" continua sendo canal.
        var isLiveStream = path.EndsWith(".ts") || cat.StartsWith("canais") || cat.StartsWith("tv ");
        if (isLiveStream && !isFile) return MediaKind.Live;
        if (EpisodeRx().IsMatch(name)) return MediaKind.Series;
        if (cat.StartsWith("series") || cat.StartsWith("serie |")) return MediaKind.Series;
        if (isFile || cat.StartsWith("filmes") || cat.StartsWith("movies") || cat.StartsWith("vod")) return MediaKind.Movie;
        return MediaKind.Live;
    }
}
