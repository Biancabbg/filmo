using System.IO;
using System.Text.RegularExpressions;

namespace Filmo;

/// <summary>Monta o catálogo a partir de vídeos no computador (HD, pendrive, pasta do OneDrive ou do Google Drive).</summary>
public static partial class LocalScanner
{
    public static readonly string[] Extensions =
        { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".m4v", ".ts", ".m2ts", ".mpg", ".mpeg", ".webm", ".flv", ".3gp" };

    [GeneratedRegex(@"^(temporada|season|temp|t)[\s._-]*(\d{1,2})$")]
    private static partial Regex SeasonFolder();
    [GeneratedRegex(@"^(?:ep|episodio)?[\s._-]*(\d{1,3})\b")]
    private static partial Regex LeadingNumber();

    public static List<MediaItem> Scan(IEnumerable<string> paths, bool folders)
    {
        var items = new List<MediaItem>();
        var series = new Dictionary<string, MediaItem>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };

        foreach (var path in paths)
        {
            if (!folders)
            {
                if (File.Exists(path)) Add(items, series, path, new[] { FolderName(Path.GetDirectoryName(path)!) });
                continue;
            }
            if (!Directory.Exists(path)) continue;
            var root = FolderName(path);
            foreach (var file in Directory.EnumerateFiles(path, "*", options).Order(StringComparer.CurrentCultureIgnoreCase))
            {
                var relative = Path.GetRelativePath(path, Path.GetDirectoryName(file)!);
                var parts = relative == "." ? new[] { root }
                    : relative.Split(Path.DirectorySeparatorChar).Prepend(root).ToArray();
                Add(items, series, file, parts);
            }
        }
        return items;
    }

    // Uma unidade inteira (D:\) não tem nome de pasta.
    private static string FolderName(string path) =>
        Path.GetFileName(path.TrimEnd('\\', '/')) is { Length: > 0 } name ? name : path.TrimEnd('\\', '/');

    private static void Add(List<MediaItem> items, Dictionary<string, MediaItem> series, string file, string[] folders)
    {
        if (!Extensions.Contains(Path.GetExtension(file).ToLowerInvariant())) return;
        var name = Path.GetFileNameWithoutExtension(file);
        var season = SeasonFolder().Match(Classifier.Fold(folders[^1]));
        var parents = season.Success && folders.Length > 1 ? folders[..^1] : folders;
        var episode = M3uParser.ParseEpisode(name);
        var numbered = season.Success ? LeadingNumber().Match(Classifier.Fold(name)) : Match.Empty;

        var item = new MediaItem { Name = name, Url = file, Logo = Cover(file), Category = string.Join(" / ", folders) };
        item.Kind = episode != null || season.Success ? MediaKind.Series : MediaKind.Movie;
        // A classificação vem do caminho todo: pastas "Infantil", "Desenhos" ou "Adultos" contam.
        Classifier.Apply(item);

        if (item.Kind == MediaKind.Movie) { items.Add(item); return; }

        item.Season = episode?.Season ?? (season.Success ? int.Parse(season.Groups[2].Value) : 1);
        item.Number = episode?.Number ?? (numbered.Success ? int.Parse(numbered.Groups[1].Value) : 0);
        var title = episode is { Title.Length: > 0 } e ? e.Title.Replace('.', ' ').Replace('_', ' ').Trim() : parents[^1];
        // A pasta com o nome da própria série não precisa virar categoria.
        if (parents.Length > 1 && string.Equals(parents[^1], title, StringComparison.CurrentCultureIgnoreCase))
            parents = parents[..^1];
        M3uParser.AddEpisode(items, series, item, title, string.Join(" / ", parents));
    }

    private static string Cover(string file)
    {
        var folder = Path.GetDirectoryName(file)!;
        var stem = Path.GetFileNameWithoutExtension(file);
        foreach (var candidate in new[] { stem, "poster", "folder", "cover" })
            foreach (var extension in new[] { ".jpg", ".png" })
                if (File.Exists(Path.Combine(folder, candidate + extension))) return Path.Combine(folder, candidate + extension);
        return "";
    }
}
