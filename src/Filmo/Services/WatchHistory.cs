namespace Filmo;

/// <summary>Um item assistido por um perfil. Guarda só chaves (hash), nunca endereços.</summary>
public class HistoryEntry
{
    public string Key { get; set; } = "";
    public string? ShowKey { get; set; }
    public MediaKind Kind { get; set; }
    public int Season { get; set; }
    public int Number { get; set; }
    public long Position { get; set; }
    public long Duration { get; set; }
    public bool Done { get; set; }
    public string? NextKey { get; set; }
    public int NextSeason { get; set; }
    public int NextNumber { get; set; }

    /// <summary>Filme/canal: a própria chave. Episódio: a da série.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string TitleKey => ShowKey ?? Key;
}

/// <summary>Regras de "Continuar assistindo" e "Próximos a assistir", separadas por perfil.</summary>
public static class WatchHistory
{
    private const double DoneAt = 0.95;
    private const long MinPosition = 10_000;

    public static HistoryEntry? Find(Profile p, string key) => p.History.FirstOrDefault(h => h.Key == key);

    /// <summary>O registro mais recente de um filme, série ou canal.</summary>
    public static HistoryEntry? Latest(Profile p, string titleKey) => p.History.FirstOrDefault(h => h.TitleKey == titleKey);

    private static IEnumerable<HistoryEntry> Titles(Profile p) => p.History.DistinctBy(h => h.TitleKey);

    public static List<HistoryEntry> Continue(Profile p) => Titles(p)
        .Where(h => h.Kind != MediaKind.Live && !h.Done && (h.Position > 0 || h.ShowKey != null)).ToList();

    public static List<string> Channels(Profile p) => Titles(p).Where(h => h.Kind == MediaKind.Live).Select(h => h.Key).ToList();

    public static List<string> Watched(Profile p) => Titles(p)
        .Where(h => h.Kind == MediaKind.Movie && h.Done).Select(h => h.TitleKey).ToList();

    /// <summary>Séries com próximo episódio liberado, depois o que o usuário marcou.</summary>
    public static List<string> UpNext(Profile p) => Titles(p)
        .Where(h => h.Done && h.NextKey != null).Select(h => h.TitleKey)
        .Concat(p.Queue).Distinct().ToList();

    public static bool InQueue(Profile p, string key) => p.Queue.Contains(key);

    public static void ToggleQueue(Profile p, string key)
    {
        if (!p.Queue.Remove(key)) p.Queue.Add(key);
    }

    public static void Forget(Profile p, string titleKey) => p.History.RemoveAll(h => h.TitleKey == titleKey);

    /// <summary>Chamado ao começar a tocar; devolve de onde retomar.</summary>
    public static long Start(Profile p, MediaItem item, MediaItem? next)
    {
        var entry = Find(p, item.Key) ?? new HistoryEntry { Key = item.Key };
        p.History.Remove(entry);
        p.History.Insert(0, entry);
        if (p.History.Count > 300) p.History.RemoveRange(300, p.History.Count - 300);
        (entry.ShowKey, entry.Kind, entry.Season, entry.Number) = (item.ShowKey, item.Kind, item.Season, item.Number);
        (entry.NextKey, entry.NextSeason, entry.NextNumber) = (next?.Key, next?.Season ?? 0, next?.Number ?? 0);
        return entry.Done || item.Kind == MediaKind.Live ? 0 : entry.Position;
    }

    public static void Record(Profile p, MediaItem item, long position, long duration)
    {
        if (item.Kind == MediaKind.Live || duration <= 0 || Find(p, item.Key) is not { } entry) return;
        if (position >= duration * DoneAt) { Finish(p, item); return; }
        if (position < MinPosition) return;
        (entry.Position, entry.Duration, entry.Done) = (position, duration, false);
    }

    public static void Finish(Profile p, MediaItem item)
    {
        if (Find(p, item.Key) is not { } entry) return;
        (entry.Done, entry.Position) = (true, 0);
        // Sai de "Próximos" quando o filme, ou o último episódio, termina.
        if (entry.NextKey == null) p.Queue.Remove(entry.TitleKey);
    }

    public static double Fraction(HistoryEntry? h) =>
        h is { Done: false, Duration: > 0 } ? Math.Clamp((double)h.Position / h.Duration, 0, 1) : 0;

    public static void Migrate(Profile p)
    {
        if (p.History.Count == 0)
            foreach (var key in p.Recent)
                if (p.Progress.TryGetValue(key, out var position))
                    p.History.Add(new HistoryEntry { Key = key, Kind = MediaKind.Movie, Position = position });
        p.Recent.Clear();
        p.Progress.Clear();
    }
}
