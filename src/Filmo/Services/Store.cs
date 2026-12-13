using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Filmo;

public class Settings
{
    public List<Profile> Profiles { get; set; } = new();
    public List<Playlist> Playlists { get; set; } = new();
    public int Volume { get; set; } = 80;
    public int BufferMs { get; set; } = 1500;
    public bool HardwareDecoding { get; set; } = true;
}

/// <summary>Grava tudo em %APPDATA%\Filmo (ou em FILMO_DATA, usado nos testes).</summary>
public class Store
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public string Folder { get; }
    public Settings Settings { get; private set; } = new();
    private string SettingsPath => Path.Combine(Folder, "settings.json");
    private string CachePath(Playlist p) => Path.Combine(Folder, "cache", p.Id + ".bin");

    public Store(string? folder = null)
    {
        Folder = folder ?? Environment.GetEnvironmentVariable("FILMO_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Filmo");
        Directory.CreateDirectory(Path.Combine(Folder, "cache"));
        if (File.Exists(SettingsPath))
        {
            try { Settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new(); }
            catch (JsonException) { File.Copy(SettingsPath, SettingsPath + ".corrompido", true); }
        }
        foreach (var p in Settings.Profiles) WatchHistory.Migrate(p);
        if (Settings.Profiles.Count == 0)
        {
            Settings.Profiles.Add(new Profile { Name = "Adulto", Color = "#E50914", MaxRating = 18 });
            Settings.Profiles.Add(new Profile { Name = "Infantil", Color = "#2E9BD6", MaxRating = 0 });
            Save();
        }
    }

    public void Save()
    {
        var tmp = SettingsPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Settings, Json));
        File.Move(tmp, SettingsPath, true);
    }

    // O cache contém URLs com credenciais, então é compactado e criptografado.
    public void SaveCache(Playlist p, List<MediaItem> items)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Fastest, true)) JsonSerializer.Serialize(gz, items);
        File.WriteAllBytes(CachePath(p), ProtectedData.Protect(ms.ToArray(), null, DataProtectionScope.CurrentUser));
    }

    public List<MediaItem>? LoadCache(Playlist p)
    {
        if (!File.Exists(CachePath(p))) return null;
        try
        {
            var raw = ProtectedData.Unprotect(File.ReadAllBytes(CachePath(p)), null, DataProtectionScope.CurrentUser);
            using var gz = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress);
            return JsonSerializer.Deserialize<List<MediaItem>>(gz);
        }
        catch (Exception e) when (e is CryptographicException or JsonException or InvalidDataException) { return null; }
    }

    public void DeleteCache(Playlist p) => File.Delete(CachePath(p));
}
