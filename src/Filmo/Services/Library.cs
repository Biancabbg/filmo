using System.IO;
using System.Net.Http;

namespace Filmo;

/// <summary>Conteúdo de todas as listas ativas.</summary>
public class Library
{
    private static readonly HttpClient Http = CreateHttp();
    private readonly Store _store;
    public List<MediaItem> Items { get; private set; } = new();
    public List<string> Errors { get; } = new();

    public Library(Store store) => _store = store;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        // Vários provedores recusam clientes sem User-Agent.
        http.DefaultRequestHeaders.UserAgent.ParseAdd("VLC/3.0 LibVLC/3.0");
        return http;
    }

    public async Task LoadAsync(bool refresh)
    {
        var all = new List<MediaItem>();
        Errors.Clear();
        foreach (var p in _store.Settings.Playlists.Where(p => p.Enabled).ToList())
        {
            // Pastas e arquivos locais são relidos sempre: são rápidos e mudam com frequência.
            var local = p.Type is PlaylistType.Folder or PlaylistType.Files;
            var items = refresh || local ? null : await Task.Run(() => _store.LoadCache(p));
            if (items == null)
            {
                try
                {
                    items = await Task.Run(() => DownloadAsync(p));
                    if (!local) _store.SaveCache(p, items);
                    p.UpdatedAt = DateTime.Now;
                    _store.Save();
                }
                catch (Exception e)
                {
                    // Sem a URL na mensagem: ela pode conter a senha.
                    Errors.Add($"{p.Name}: {(e is HttpRequestException h ? "falha de conexão " + h.StatusCode : e.Message)}");
                    items = local ? new() : await Task.Run(() => _store.LoadCache(p)) ?? new();
                }
            }
            foreach (var i in items)
            {
                i.PlaylistId = p.Id;
                ForceRating(p, i);
                foreach (var episode in i.Episodes ?? new()) ForceRating(p, episode);
            }
            all.AddRange(items);
        }
        Items = all;
    }

    private static async Task<List<MediaItem>> DownloadAsync(Playlist p)
    {
        List<MediaItem> items;
        if (p.Type is PlaylistType.Folder or PlaylistType.Files)
            items = LocalScanner.Scan(p.Source.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                p.Type == PlaylistType.Folder);
        else if (p.Type == PlaylistType.Xtream)
            items = await new XtreamClient(Http, p.Source, p.User, p.Password).LoadAsync();
        else if (p.Type == PlaylistType.M3uFile)
        {
            using var reader = new StreamReader(p.Source);
            items = M3uParser.Parse(reader);
        }
        else
        {
            using var stream = await Http.GetStreamAsync(p.Source);
            using var reader = new StreamReader(stream);
            items = M3uParser.Parse(reader);
        }
        if (items.Count == 0) throw new InvalidOperationException(p.Type is PlaylistType.Folder or PlaylistType.Files
            ? "Nenhum vídeo encontrado. Confira se a unidade está conectada." : "Nenhum item encontrado. Confira se é uma lista M3U.");
        return items;
    }

    // Conteúdo adulto continua adulto, mesmo que a lista seja marcada com outra classificação.
    private static void ForceRating(Playlist p, MediaItem item)
    {
        if (p.Rating < 0 || item.Rating >= 18) return;
        item.Rating = p.Rating;
        item.IsKids = p.Rating == 0;
    }

    /// <summary>Episódios em ordem, já ligados à série.</summary>
    public async Task<List<MediaItem>> EpisodesAsync(MediaItem show)
    {
        if (show.Episodes is not { Count: > 0 })
        {
            var p = _store.Settings.Playlists.FirstOrDefault(x => x.Id == show.PlaylistId);
            if (p?.Type != PlaylistType.Xtream || show.SeriesId == null) return new();
            show.Episodes = await new XtreamClient(Http, p.Source, p.User, p.Password).EpisodesAsync(show);
        }
        foreach (var episode in show.Episodes)
        {
            episode.ShowKey = show.Key;
            episode.PlaylistId = show.PlaylistId;
        }
        return show.Episodes.OrderBy(e => e.Season).ThenBy(e => e.Number).ToList();
    }
}
