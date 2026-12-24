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
    public bool RouteA2 { get; set; }
    public bool RouteA3 { get; set; }
    public bool RouteB2 { get; set; }
    public bool Loop { get; set; }
    public float Volume { get; set; } = 1f;
    public string? Hotkey { get; set; }

    /// <summary>Barramentos nos quais este áudio é reproduzido (A1 = Monitor, B1 = Transmissão).</summary>
    public IReadOnlyList<AudioBusId> GetRoutes()
    {
        var routes = new List<AudioBusId>();
        if (RouteMonitor) routes.Add(AudioBusId.A1);
        if (RouteA2) routes.Add(AudioBusId.A2);
        if (RouteA3) routes.Add(AudioBusId.A3);
        if (RouteTransmission) routes.Add(AudioBusId.B1);
        if (RouteB2) routes.Add(AudioBusId.B2);
        return routes;
    }
}

/// <summary>Copies imported clips into a managed library folder and persists metadata as JSON.</summary>
public sealed class SoundLibraryService
{
    private readonly string _root;
    private readonly string _manifest;
    private readonly object _sync = new();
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
        var safe = SanitizeCategory(name);
        if (safe.Length == 0) throw new ArgumentException("Informe um nome de categoria.", nameof(name));
        lock (_sync)
        {
            if (!Categories.Contains(safe, StringComparer.OrdinalIgnoreCase)) Categories.Add(safe);
            Directory.CreateDirectory(Path.Combine(_root, safe));
            Save();
        }
    }

    /// <summary>Copy of the entries, safe to iterate while another thread mutates the library.</summary>
    public IReadOnlyList<SoundEntry> Snapshot()
    {
        lock (_sync) return Sounds.ToList();
    }

    /// <summary>Copy of the categories, safe to iterate while another thread mutates the library.</summary>
    public IReadOnlyList<string> CategorySnapshot()
    {
        lock (_sync) return Categories.ToList();
    }

    public IReadOnlyList<SoundEntry> Import(IEnumerable<string> files, string category = "Geral")
    {
        category = SanitizeCategory(category);
        if (category.Length == 0) category = "Geral";
        var validated = new List<(string Source, string Extension, string Name)>();
        foreach (var source in files)
        {
            var extension = Path.GetExtension(source).ToLowerInvariant();
            if (extension is not (".wav" or ".mp3" or ".ogg" or ".flac"))
                throw new NotSupportedException($"Formato não suportado: {extension}");
            if (!File.Exists(source)) throw new FileNotFoundException("Arquivo de áudio não encontrado.", source);
            validated.Add((source, extension, Path.GetFileNameWithoutExtension(source)));
        }
        CreateCategory(category);
        var copied = new List<(string Path, string Extension, string Name)>(validated.Count);
        foreach (var (source, extension, name) in validated)
        {
            var storedPath = Path.Combine(_root, category, $"{Guid.NewGuid():N}{extension}");
            File.Copy(source, storedPath);
            copied.Add((storedPath, extension, name));
        }
        var imported = new List<SoundEntry>(copied.Count);
        lock (_sync)
        {
            foreach (var (storedPath, extension, name) in copied)
            {
                var entry = new SoundEntry { Name = name, Category = category, FilePath = storedPath };
                Sounds.Add(entry);
                imported.Add(entry);
            }
            Save();
        }
        return imported;
    }

    public void Rename(Guid id, string name)
    {
        lock (_sync)
        {
            var entry = Find(id);
            var safe = SanitizeCategory(name);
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
    }

    public void MoveToCategory(Guid id, string category)
    {
        lock (_sync)
        {
            var entry = Find(id);
            CreateCategory(category);
            var safeCategory = SanitizeCategory(category);
            if (string.Equals(entry.Category, safeCategory, StringComparison.OrdinalIgnoreCase)) return;
            var newPath = Path.Combine(_root, safeCategory, Path.GetFileName(entry.FilePath));
            if (File.Exists(newPath)) newPath = Path.Combine(_root, safeCategory, $"{entry.Id:N}{Path.GetExtension(entry.FilePath)}");
            File.Move(entry.FilePath, newPath);
            entry.FilePath = newPath;
            entry.Category = safeCategory;
            Save();
        }
    }

    public void Remove(Guid id)
    {
        SoundEntry entry;
        lock (_sync)
        {
            entry = Find(id);
            Sounds.Remove(entry);
            Save();
        }
        if (File.Exists(entry.FilePath)) File.Delete(entry.FilePath);
    }

    public void Save()
    {
        lock (_sync)
        {
            Directory.CreateDirectory(_root);
            var json = JsonSerializer.Serialize(new LibraryData(Sounds, Categories), _jsonOptions);
            File.WriteAllText(_manifest, json);
        }
    }

    private void Load()
    {
        lock (_sync)
        {
            if (!File.Exists(_manifest)) { CreateCategory("Geral"); return; }
            try
            {
                var data = JsonSerializer.Deserialize<LibraryData>(File.ReadAllText(_manifest));
                if (data is null || data.Sounds is null || data.Categories is null) { QuarantineCorrupt(); return; }
                Sounds = [];
                foreach (var entry in data.Sounds)
                {
                    if (entry is null || string.IsNullOrEmpty(entry.FilePath) || !File.Exists(entry.FilePath)) continue;
                    var safe = string.IsNullOrWhiteSpace(entry.Category) ? string.Empty : SanitizeCategory(entry.Category);
                    entry.Category = safe.Length == 0 ? "Geral" : safe;
                    Sounds.Add(entry);
                }
                Categories = LoadCategories(data.Categories);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                QuarantineCorrupt();
            }
        }
    }

    private List<string> LoadCategories(List<string> categories)
    {
        var loaded = new List<string>();
        foreach (var category in categories)
        {
            var safe = string.IsNullOrWhiteSpace(category) ? string.Empty : SanitizeCategory(category);
            if (safe.Length > 0 && !loaded.Contains(safe, StringComparer.OrdinalIgnoreCase)) loaded.Add(safe);
        }
        return loaded.Count == 0 ? ["Geral"] : loaded;
    }

    private void QuarantineCorrupt()
    {
        Sounds = [];
        Categories = ["Geral"];
        if (!File.Exists(_manifest)) return;
        try { File.Move(_manifest, $"{_manifest}.corrupt", true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private SoundEntry Find(Guid id) => Sounds.FirstOrDefault(x => x.Id == id)
        ?? throw new KeyNotFoundException("Áudio não encontrado na biblioteca.");

    public static string SanitizeCategory(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Trim().Where(c => !invalid.Contains(c)).ToArray()).Trim().TrimEnd('.');
        return safe.Length > 80 ? safe[..80] : safe;
    }

    private sealed record LibraryData(List<SoundEntry> Sounds, List<string> Categories);
}
