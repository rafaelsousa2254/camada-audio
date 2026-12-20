using System.Text.Json;

namespace CamadaAudio.Core;

public sealed class SoundEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Geral";
    public string FilePath { get; set; } = string.Empty;
    public bool RouteMonitor { get; set; } = true;
    public bool RouteTransmission { get; set; }
    public bool Loop { get; set; }
    public float Volume { get; set; } = 1f;
    public string? Hotkey { get; set; }
}

/// <summary>Copies imported clips into a managed library folder and persists metadata as JSON.</summary>
public sealed class SoundLibraryService
{
    private readonly string _root;
    private readonly string _manifest;
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };
    public List<SoundEntry> Sounds { get; private set; } = [];
    public List<string> Categories { get; private set; } = ["Geral"];

    public SoundLibraryService(string root)
    {
        _root = Path.GetFullPath(root);
        _manifest = Path.Combine(_root, "library.json");
        Directory.CreateDirectory(_root);
        Load();
    }

    public void CreateCategory(string name)
    {
        var safe = SafeName(name);
        if (safe.Length == 0) throw new ArgumentException("Informe um nome de categoria.", nameof(name));
        if (!Categories.Contains(safe, StringComparer.OrdinalIgnoreCase)) Categories.Add(safe);
        Directory.CreateDirectory(Path.Combine(_root, safe));
        Save();
    }

    public IReadOnlyList<SoundEntry> Import(IEnumerable<string> files, string category = "Geral")
    {
        CreateCategory(category);
        var imported = new List<SoundEntry>();
        foreach (var source in files)
        {
            var extension = Path.GetExtension(source).ToLowerInvariant();
            if (extension is not (".wav" or ".mp3" or ".ogg" or ".flac"))
                throw new NotSupportedException($"Formato não suportado: {extension}");
            if (!File.Exists(source)) throw new FileNotFoundException("Arquivo de áudio não encontrado.", source);
            var name = Path.GetFileNameWithoutExtension(source);
            var storedPath = Path.Combine(_root, category, $"{Guid.NewGuid():N}{extension}");
            File.Copy(source, storedPath);
            var entry = new SoundEntry { Name = name, Category = category, FilePath = storedPath };
            Sounds.Add(entry);
            imported.Add(entry);
        }
        Save();
        return imported;
    }

    public void Rename(Guid id, string name)
    {
        var entry = Find(id);
        var safe = SafeName(name);
        if (safe.Length == 0) throw new ArgumentException("Informe um nome para o áudio.", nameof(name));
        var extension = Path.GetExtension(entry.FilePath);
        var newPath = Path.Combine(_root, entry.Category, $"{safe}{extension}");
        if (!string.Equals(Path.GetFullPath(newPath), Path.GetFullPath(entry.FilePath), StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(newPath)) newPath = Path.Combine(_root, entry.Category, $"{safe}-{entry.Id.ToString("N")[..8]}{extension}");
            File.Move(entry.FilePath, newPath);
            entry.FilePath = newPath;
        }
        entry.Name = safe;
        Save();
    }

    public void MoveToCategory(Guid id, string category)
    {
        var entry = Find(id);
        CreateCategory(category);
        var safeCategory = SafeName(category);
        if (string.Equals(entry.Category, safeCategory, StringComparison.OrdinalIgnoreCase)) return;
        var newPath = Path.Combine(_root, safeCategory, Path.GetFileName(entry.FilePath));
        if (File.Exists(newPath)) newPath = Path.Combine(_root, safeCategory, $"{entry.Id:N}{Path.GetExtension(entry.FilePath)}");
        File.Move(entry.FilePath, newPath);
        entry.FilePath = newPath;
        entry.Category = safeCategory;
        Save();
    }

    public void Remove(Guid id)
    {
        var entry = Find(id);
        Sounds.Remove(entry);
        if (File.Exists(entry.FilePath)) File.Delete(entry.FilePath);
        Save();
    }

    public void Save()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(_manifest, JsonSerializer.Serialize(new LibraryData(Sounds, Categories), _jsonOptions));
    }

    private void Load()
    {
        if (!File.Exists(_manifest)) { CreateCategory("Geral"); return; }
        try
        {
            var data = JsonSerializer.Deserialize<LibraryData>(File.ReadAllText(_manifest));
            if (data is null) return;
            Sounds = data.Sounds.Where(x => File.Exists(x.FilePath)).ToList();
            Categories = data.Categories.Count == 0 ? ["Geral"] : data.Categories;
        }
        catch (JsonException) { Sounds = []; Categories = ["Geral"]; }
    }

    private SoundEntry Find(Guid id) => Sounds.FirstOrDefault(x => x.Id == id)
        ?? throw new KeyNotFoundException("Áudio não encontrado na biblioteca.");

    public static string SanitizeCategory(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Trim().Where(c => !invalid.Contains(c)).ToArray()).Trim().TrimEnd('.');
        return safe.Length > 80 ? safe[..80] : safe;
    }

    private static string SafeName(string value) => SanitizeCategory(value);

    private sealed record LibraryData(List<SoundEntry> Sounds, List<string> Categories);
}
