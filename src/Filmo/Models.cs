using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Filmo;

public enum MediaKind { Live, Movie, Series }

// Gravado como número: novos tipos entram sempre no final.
public enum PlaylistType { M3uUrl, M3uFile, Xtream, Folder, Files }

public class Playlist
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public PlaylistType Type { get; set; }
    /// <summary>URL da lista, caminho do arquivo ou servidor Xtream (protegido com DPAPI).</summary>
    public string SourceProtected { get; set; } = "";
    public string User { get; set; } = "";
    public string PasswordProtected { get; set; } = "";
    public bool Enabled { get; set; } = true;
    /// <summary>-1 = automática; senão a classificação aplicada a todo o conteúdo da lista.</summary>
    public int Rating { get; set; } = -1;
    public DateTime? UpdatedAt { get; set; }

    [JsonIgnore] public string Source { get => Secret.Reveal(SourceProtected); set => SourceProtected = Secret.Hide(value); }
    [JsonIgnore] public string Password { get => Secret.Reveal(PasswordProtected); set => PasswordProtected = Secret.Hide(value); }
}

public class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#E50914";
    /// <summary>0 = infantil (somente conteúdo infantil), 10, 12, 14, 16 ou 18.</summary>
    public int MaxRating { get; set; } = 18;
    public string? PinHash { get; set; }
    public HashSet<string> Favorites { get; set; } = new();
    /// <summary>O que este perfil assistiu, mais recente primeiro.</summary>
    public List<HistoryEntry> History { get; set; } = new();
    /// <summary>"Próximos a assistir": chaves de filmes e séries, na ordem escolhida.</summary>
    public List<string> Queue { get; set; } = new();
    /// <summary>Formato da versão 1.0 (migrado para History).</summary>
    public Dictionary<string, long> Progress { get; set; } = new();
    /// <summary>Mais recente primeiro.</summary>
    public List<string> Recent { get; set; } = new();
}

public class MediaItem
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
    public string Logo { get; set; } = "";
    public string Category { get; set; } = "Sem categoria";
    public MediaKind Kind { get; set; }
    public int Rating { get; set; }
    public bool IsKids { get; set; }
    public int? Year { get; set; }
    public string? Plot { get; set; }
    /// <summary>Séries Xtream: episódios são carregados sob demanda.</summary>
    public string? SeriesId { get; set; }
    public string? PlaylistId { get; set; }
    public int Season { get; set; }
    public int Number { get; set; }
    public List<MediaItem>? Episodes { get; set; }
    /// <summary>Chave da série à qual o episódio pertence.</summary>
    [JsonIgnore] public string? ShowKey { get; set; }

    private string? _key;
    /// <summary>Hash, para que favoritos não gravem URLs com usuário e senha.</summary>
    [JsonIgnore]
    public string Key => _key ??= Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(
        $"{Kind}|{(Url.Length > 0 ? Url : PlaylistId + "/" + (SeriesId ?? Name))}")));
}
