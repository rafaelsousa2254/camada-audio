using CamadaAudio.Core;

namespace CamadaAudio.Tests;

public sealed class BusMixControlTests
{
    [Fact]
    public void UnroutedBusProducesNoOutput()
    {
        var bus = new BusMixControl { Volume = 0.8f };
        Assert.Equal(0f, bus.MeasureOutputLevel(0.75f));
    }

    [Fact]
    public void RoutedBusAppliesItsOwnMasterVolume()
    {
        var bus = new BusMixControl { Routed = true, Volume = 0.4f };
        Assert.Equal(0.3f, bus.MeasureOutputLevel(0.75f), 5);
    }

    [Fact]
    public void MuteAffectsOnlyTheSelectedBusAndUnmuteRestoresVolume()
    {
        var monitor = new BusMixControl { Routed = true, Volume = 0.6f };
        var transmission = new BusMixControl { Routed = true, Volume = 0.25f, Muted = true };

        Assert.Equal(0.6f, monitor.MeasureOutputLevel(1f), 5);
        Assert.Equal(0f, transmission.MeasureOutputLevel(1f));

        transmission.Muted = false;
        Assert.Equal(0.25f, transmission.MeasureOutputLevel(1f), 5);
        Assert.Equal(0.6f, monitor.MeasureOutputLevel(1f), 5);
    }

    [Theory]
    [InlineData(-1f, 0f)]
    [InlineData(0.5f, 0.5f)]
    [InlineData(2f, 1f)]
    public void MeasuredPeakIsClamped(float input, float expected)
    {
        var bus = new BusMixControl { Routed = true, Volume = 1f };
        Assert.Equal(expected, bus.MeasureOutputLevel(input), 5);
    }
}
