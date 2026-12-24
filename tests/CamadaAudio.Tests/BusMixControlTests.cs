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

    [Fact]
    public void ChangedFiresOnlyWhenStateActuallyChanges()
    {
        var bus = new BusMixControl();
        var raised = 0;
        bus.Changed += (_, _) => raised++;

        bus.Volume = 1f;
        bus.Routed = false;
        bus.Muted = false;
        Assert.Equal(0, raised);

        bus.Volume = 0.5f;
        bus.Routed = true;
        bus.Muted = true;
        Assert.Equal(3, raised);
    }

    [Fact]
    public void SharedMixerExposesTheSameInstanceToAllConsumers()
    {
        var mixer = new BusMixer();
        Assert.Same(mixer.Monitor, mixer.Get(AudioBusId.Monitor));
        Assert.Same(mixer.Transmission, mixer.Get(AudioBusId.Transmission));
        Assert.NotSame(mixer.Monitor, mixer.Transmission);
    }

    [Fact]
    public void MuteAndVolumeOnOneBusDoNotNotifyTheOther()
    {
        var mixer = new BusMixer();
        var monitorNotifications = 0;
        var transmissionNotifications = 0;
        mixer.Monitor.Changed += (_, _) => monitorNotifications++;
        mixer.Transmission.Changed += (_, _) => transmissionNotifications++;

        mixer.Monitor.Volume = 0.3f;
        mixer.Monitor.Muted = true;

        Assert.Equal(2, monitorNotifications);
        Assert.Equal(0, transmissionNotifications);
    }
}
