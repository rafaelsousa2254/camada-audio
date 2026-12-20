using CamadaAudio.Core;

namespace CamadaAudio.Tests;

public sealed class SoundLibraryServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "CamadaAudioTests", Guid.NewGuid().ToString("N"));
    private readonly string _sources = Path.Combine(Path.GetTempPath(), "CamadaAudioSources", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        TryDelete(_root);
        TryDelete(_sources);
    }

    private static void TryDelete(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private string CreateSourceFile(string fileName)
    {
        Directory.CreateDirectory(_sources);
        var path = Path.Combine(_sources, fileName);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }

    private void AssertNothingImported()
    {
        if (!Directory.Exists(_root)) return;
        var files = Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).Equals("library.json", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(files);
    }

    [Theory]
    [InlineData("..", "")]
    [InlineData("../x", "..x")]
    [InlineData("a/b", "ab")]
    [InlineData("", "")]
    [InlineData("a:b*c?d", "abcd")]
    [InlineData("  Geral  ", "Geral")]
    public void SanitizeCategoryRemovesUnsafeCharacters(string input, string expected)
    {
        Assert.Equal(expected, SoundLibraryService.SanitizeCategory(input));
    }

    [Fact]
    public void SanitizeCategoryTruncatesVeryLongNames()
    {
        var result = SoundLibraryService.SanitizeCategory(new string('a', 100));
        Assert.Equal(80, result.Length);
    }

    [Fact]
    public void ImportWithTraversalCategoryStaysInsideLibraryRoot()
    {
        var service = new SoundLibraryService(_root);
        var source = CreateSourceFile("ping.wav");

        var entry = Assert.Single(service.Import(new[] { source }, "../../fora"));

        var rootPrefix = Path.GetFullPath(_root) + Path.DirectorySeparatorChar;
        var storedPath = Path.GetFullPath(entry.FilePath);
        Assert.StartsWith(rootPrefix, storedPath, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(rootPrefix, Path.GetDirectoryName(storedPath) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal("....fora", entry.Category);
    }

    [Fact]
    public void ImportWithDotDotCategoryFallsBackToGeral()
    {
        var service = new SoundLibraryService(_root);
        var source = CreateSourceFile("ping.wav");

        var entry = Assert.Single(service.Import(new[] { source }, ".."));

        Assert.Equal("Geral", entry.Category);
        Assert.True(File.Exists(entry.FilePath));
    }

    [Fact]
    public void ImportBatchWithUnsupportedExtensionCopiesNoFile()
    {
        var service = new SoundLibraryService(_root);
        var valid = CreateSourceFile("valido.wav");
        var invalid = CreateSourceFile("notas.txt");

        Assert.Throws<NotSupportedException>(() => service.Import(new[] { valid, invalid }));

        Assert.Empty(service.Sounds);
        AssertNothingImported();
    }

    [Fact]
    public void ImportBatchWithMissingFileCopiesNoFile()
    {
        var service = new SoundLibraryService(_root);
        var valid = CreateSourceFile("valido.wav");
        var missing = Path.Combine(_sources, "nao-existe.mp3");

        Assert.Throws<FileNotFoundException>(() => service.Import(new[] { valid, missing }));

        Assert.Empty(service.Sounds);
        AssertNothingImported();
    }

    [Fact]
    public void ImportWithBlankCategoryUsesGeral()
    {
        var service = new SoundLibraryService(_root);
        var source = CreateSourceFile("em-branco.wav");

        var entry = Assert.Single(service.Import(new[] { source }, "   "));

        Assert.Equal("Geral", entry.Category);
        Assert.Contains("Geral", service.Categories);
    }

    [Fact]
    public void RenameMovesTheStoredFileAndKeepsTheEntry()
    {
        var service = new SoundLibraryService(_root);
        var source = CreateSourceFile("original.wav");
        var entry = Assert.Single(service.Import(new[] { source }));
        var previousPath = entry.FilePath;

        service.Rename(entry.Id, "Novo Nome");

        Assert.Equal("Novo Nome", entry.Name);
        Assert.False(File.Exists(previousPath));
        Assert.True(File.Exists(entry.FilePath));
        Assert.Equal("Novo Nome", Path.GetFileNameWithoutExtension(entry.FilePath));
        Assert.Single(service.Sounds);
    }

    [Fact]
    public void RemoveDeletesTheStoredFileAndTheEntry()
    {
        var service = new SoundLibraryService(_root);
        var source = CreateSourceFile("temporario.wav");
        var entry = Assert.Single(service.Import(new[] { source }));
        var storedPath = entry.FilePath;

        service.Remove(entry.Id);

        Assert.False(File.Exists(storedPath));
        Assert.Empty(service.Sounds);
    }

    [Fact]
    public void ImportedSoundsSurviveAReload()
    {
        var service = new SoundLibraryService(_root);
        var source = CreateSourceFile("persistente.wav");
        var entry = Assert.Single(service.Import(new[] { source }));

        var reloaded = new SoundLibraryService(_root);

        var loaded = Assert.Single(reloaded.Sounds);
        Assert.Equal(entry.Id, loaded.Id);
        Assert.Equal("Geral", loaded.Category);
        Assert.True(File.Exists(loaded.FilePath));
    }

    [Theory]
    [InlineData("{ isto não é json")]
    [InlineData("null")]
    [InlineData("{}")]
    public void InvalidManifestIsQuarantinedInsteadOfSilentlyReset(string content)
    {
        Directory.CreateDirectory(_root);
        var manifest = Path.Combine(_root, "library.json");
        File.WriteAllText(manifest, content);

        var service = new SoundLibraryService(_root);

        Assert.Empty(service.Sounds);
        Assert.Equal(new[] { "Geral" }, service.Categories);
        Assert.False(File.Exists(manifest));
        Assert.True(File.Exists(manifest + ".corrupt"));
    }

    [Fact]
    public void ManifestWithTraversalCategoryIsSanitizedOnLoad()
    {
        Directory.CreateDirectory(_root);
        var stored = Path.Combine(_root, "Geral", "arquivo.wav");
        Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
        File.WriteAllBytes(stored, [1, 2, 3]);
        var id = Guid.NewGuid();
        File.WriteAllText(Path.Combine(_root, "library.json"),
            $"{{\"Sounds\":[{{\"Id\":\"{id}\",\"Name\":\"x\",\"Category\":\"../../fora\",\"FilePath\":\"{stored.Replace("\\", "\\\\")}\",\"RouteMonitor\":true,\"RouteTransmission\":false,\"Loop\":false,\"Volume\":1}}],\"Categories\":[\"Geral\"]}}");

        var service = new SoundLibraryService(_root);

        var loaded = Assert.Single(service.Sounds);
        Assert.Equal("....fora", loaded.Category);
        Assert.Equal(id, loaded.Id);
    }
}
