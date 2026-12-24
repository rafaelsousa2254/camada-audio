using CamadaAudio.Core;

namespace CamadaAudio.Tests;

public sealed class BusRoutingTests
{
    // ==================== SourceRoute ====================

    [Fact]
    public void SourceRouteDefaultsToA1AndB1()
    {
        var route = new SourceRoute();
        var snapshot = route.Snapshot();
        Assert.Contains(AudioBusId.A1, snapshot);
        Assert.Contains(AudioBusId.B1, snapshot);
        Assert.Equal(2, snapshot.Count);
    }

    [Fact]
    public void SourceRouteSetAddsAndRemoves()
    {
        var route = new SourceRoute([AudioBusId.A1]);
        var raised = 0;
        route.Changed += (_, _) => raised++;

        route.Set(AudioBusId.A2, true);
        Assert.True(route.Has(AudioBusId.A2));
        Assert.Equal(1, raised);

        route.Set(AudioBusId.A2, false);
        Assert.False(route.Has(AudioBusId.A2));
        Assert.Equal(2, raised);

        route.Set(AudioBusId.A2, false);
        Assert.Equal(2, raised);
    }

    [Fact]
    public void SourceRouteSnapshotIsACopy()
    {
        var route = new SourceRoute([AudioBusId.A1]);
        var first = route.Snapshot();
        route.Set(AudioBusId.A3, true);
        Assert.DoesNotContain(AudioBusId.A3, first);
        Assert.Contains(AudioBusId.A3, route.Snapshot());
    }

    [Fact]
    public void SourceRouteIsCaseSafeOnRepeatedSet()
    {
        var route = new SourceRoute([]);
        route.Set(AudioBusId.B1, true);
        route.Set(AudioBusId.B1, true);
        Assert.Single(route.Snapshot());
    }

    // ==================== BusMixer ====================

    [Fact]
    public void BusMixerExposesFiveIndependentBuses()
    {
        var mixer = new BusMixer();
        Assert.Same(mixer.A1, mixer.Get(AudioBusId.A1));
        Assert.Same(mixer.A2, mixer.Get(AudioBusId.A2));
        Assert.Same(mixer.A3, mixer.Get(AudioBusId.A3));
        Assert.Same(mixer.B1, mixer.Get(AudioBusId.B1));
        Assert.Same(mixer.B2, mixer.Get(AudioBusId.B2));
        Assert.NotSame(mixer.A1, mixer.A2);
        Assert.NotSame(mixer.B1, mixer.B2);
    }

    [Fact]
    public void BusMixerAllContainsEveryBusExactlyOnce()
    {
        Assert.Equal(5, AudioBusIdExtensions.All.Count);
        Assert.Equal(5, AudioBusIdExtensions.All.Distinct().Count());
    }

    [Fact]
    public void BusClassificationPhysicalAndVirtual()
    {
        Assert.True(AudioBusId.A1.IsPhysical());
        Assert.True(AudioBusId.A3.IsPhysical());
        Assert.True(AudioBusId.B1.IsVirtual());
        Assert.True(AudioBusId.B2.IsVirtual());
        Assert.False(AudioBusId.A2.IsVirtual());
        Assert.False(AudioBusId.B1.IsPhysical());
    }

    [Fact]
    public void ChangingOneBusDoesNotNotifyTheOthers()
    {
        var mixer = new BusMixer();
        var a1Notifications = 0;
        var a2Notifications = 0;
        var b2Notifications = 0;
        mixer.A1.Changed += (_, _) => a1Notifications++;
        mixer.A2.Changed += (_, _) => a2Notifications++;
        mixer.B2.Changed += (_, _) => b2Notifications++;

        mixer.A1.Volume = 0.3f;
        mixer.A1.Muted = true;

        Assert.Equal(2, a1Notifications);
        Assert.Equal(0, a2Notifications);
        Assert.Equal(0, b2Notifications);
    }

    // ==================== SoundEntry.GetRoutes ====================

    [Fact]
    public void NewSoundRoutesToA1ByDefault()
    {
        var sound = new SoundEntry();
        var routes = sound.GetRoutes();
        Assert.Contains(AudioBusId.A1, routes);
        Assert.DoesNotContain(AudioBusId.B1, routes);
        Assert.Single(routes);
    }

    [Fact]
    public void GetRoutesReturnsEveryEnabledBus()
    {
        var sound = new SoundEntry
        {
            RouteMonitor = false,
            RouteTransmission = true,
            RouteA2 = true,
            RouteA3 = true,
            RouteB2 = true
        };
        var routes = sound.GetRoutes();
        Assert.Equal(new[] { AudioBusId.A2, AudioBusId.A3, AudioBusId.B1, AudioBusId.B2 }, routes);
    }

    [Fact]
    public void GetRoutesWithNothingEnabledIsEmpty()
    {
        var sound = new SoundEntry { RouteMonitor = false };
        Assert.Empty(sound.GetRoutes());
    }

    [Fact]
    public void NewBusFlagsDefaultToFalse_SoLegacyJsonStaysCompatible()
    {
        var sound = new SoundEntry();
        Assert.False(sound.RouteA2);
        Assert.False(sound.RouteA3);
        Assert.False(sound.RouteB2);
    }
}
