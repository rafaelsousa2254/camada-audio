using CamadaAudio.Core;
using Xunit;

namespace CamadaAudio.Tests;

public class ProfileStoreTests : IDisposable
{
    private readonly string _directory;
    private readonly string _databasePath;
    private readonly ProfileStore _store;

    public ProfileStoreTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), $"camada-perfis-{Guid.NewGuid():N}");
        _databasePath = Path.Combine(_directory, "perfil.db");
        _store = new ProfileStore(_databasePath);
    }

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_directory, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void SaveThenLoadRoundTripsAllFields()
    {
        var settings = new ProfileSettings
        {
            InputDeviceId = "mic-1",
            MonitorOutputId = "out-a",
            TransmissionOutputId = "out-b",
            SystemOutputId = "out-c",
            SystemCaptureEnabled = true,
            SystemVolume = 0.55f,
            InputGainDb = -3.5f,
            MonitorVolume = 0.8f,
            TransmissionVolume = 0.9f,
            MonitorRouted = true,
            TransmissionRouted = false,
            MonitorMuted = false,
            TransmissionMuted = true,
            GateEnabled = true,
            GateThresholdDb = -52f,
            CompressorEnabled = true,
            CompressorThresholdDb = -22f,
            CompressorRatio = 6f,
            EqEnabled = true,
            EqLowGainDb = 4f,
            EqMidGainDb = -2f,
            EqHighGainDb = 3f,
            PanEnabled = true,
            Pan = -0.4f,
        };

        _store.Save("streaming", settings);
        var loaded = _store.Load("streaming");

        Assert.NotNull(loaded);
        Assert.Equal("mic-1", loaded!.InputDeviceId);
        Assert.Equal("out-c", loaded.SystemOutputId);
        Assert.True(loaded.SystemCaptureEnabled);
        Assert.Equal(0.55f, loaded.SystemVolume);
        Assert.Equal(-3.5f, loaded.InputGainDb);
        Assert.False(loaded.TransmissionRouted);
        Assert.True(loaded.TransmissionMuted);
        Assert.True(loaded.GateEnabled);
        Assert.Equal(-52f, loaded.GateThresholdDb);
        Assert.Equal(6f, loaded.CompressorRatio);
        Assert.Equal(4f, loaded.EqLowGainDb);
        Assert.Equal(-2f, loaded.EqMidGainDb);
        Assert.Equal(3f, loaded.EqHighGainDb);
        Assert.Equal(-0.4f, loaded.Pan);
    }

    [Fact]
    public void ListReturnsNamesSorted()
    {
        _store.Save("zeta", new ProfileSettings());
        _store.Save("alfa", new ProfileSettings());
        _store.Save("mid", new ProfileSettings());

        var names = _store.List();

        Assert.Equal(new[] { "alfa", "mid", "zeta" }, names);
    }

    [Fact]
    public void SaveSameNameOverwritesExisting()
    {
        _store.Save("p", new ProfileSettings { InputGainDb = -6f });
        _store.Save("p", new ProfileSettings { InputGainDb = 2f });

        var loaded = _store.Load("p");

        Assert.NotNull(loaded);
        Assert.Equal(2f, loaded!.InputGainDb);
        Assert.Single(_store.List());
    }

    [Fact]
    public void DeleteRemovesProfile()
    {
        _store.Save("temp", new ProfileSettings());
        Assert.True(_store.Delete("temp"));
        Assert.Null(_store.Load("temp"));
        Assert.Empty(_store.List());
        Assert.False(_store.Delete("temp"));
    }

    [Fact]
    public void LoadMissingOrBlankReturnsNull()
    {
        Assert.Null(_store.Load("nao-existe"));
        Assert.Null(_store.Load(" "));
        Assert.Null(_store.Load(null));
    }

    [Fact]
    public void NameLookupIsCaseInsensitive()
    {
        _store.Save("Streaming", new ProfileSettings { InputGainDb = 1f });
        Assert.NotNull(_store.Load("streaming"));
        Assert.True(_store.Delete("STREAMING"));
    }

    [Fact]
    public void NormalizeNameTrimsAndLimits()
    {
        Assert.Null(ProfileStore.NormalizeName(null));
        Assert.Null(ProfileStore.NormalizeName("   "));
        Assert.Equal("mesa", ProfileStore.NormalizeName("  mesa  "));
        Assert.Equal(64, ProfileStore.NormalizeName(new string('x', 100))!.Length);
    }
}
