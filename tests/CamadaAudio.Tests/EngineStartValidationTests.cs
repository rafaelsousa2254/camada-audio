using CamadaAudio.AudioEngine;
using CamadaAudio.Core;

namespace CamadaAudio.Tests;

public sealed class EngineStartValidationTests
{
    private const string A1Out = "monitor-out";
    private const string B1Out = "transmission-out";
    private const string LoopbackDevice = "loopback-device";

    private static Dictionary<AudioBusId, string> Outputs(params (AudioBusId Bus, string Id)[] pairs)
        => pairs.ToDictionary(p => p.Bus, p => p.Id);

    private static BusMixer Mixer(bool a1, bool b1, bool a2 = false, bool a3 = false, bool b2 = false)
    {
        var mixer = new BusMixer();
        mixer.A1.Routed = a1;
        mixer.B1.Routed = b1;
        mixer.A2.Routed = a2;
        mixer.A3.Routed = a3;
        mixer.B2.Routed = b2;
        return mixer;
    }

    private static void Validate(BusMixer mixer, IReadOnlyDictionary<AudioBusId, string> outputs,
        string? systemCapture = null)
        => MicrophoneAudioEngine.ValidateStart(mixer, outputs, systemCapture);

    [Fact]
    public void NoOutputSelected_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: true, b1: false), Outputs()));
        Assert.Contains("pelo menos uma saída", ex.Message);
    }

    [Fact]
    public void RoutedA1WithoutOutput_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: true, b1: true), Outputs((AudioBusId.B1, B1Out))));
        Assert.Contains("A1", ex.Message);
    }

    [Fact]
    public void RoutedB1WithoutOutput_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: true, b1: true), Outputs((AudioBusId.A1, A1Out))));
        Assert.Contains("B1", ex.Message);
    }

    [Fact]
    public void RoutedA2WithoutOutput_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: true, b1: false, a2: true), Outputs((AudioBusId.A1, A1Out))));
        Assert.Contains("A2", ex.Message);
    }

    [Fact]
    public void RoutedVirtualBusWithoutOutput_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: false, b1: false, b2: true), Outputs((AudioBusId.A2, "a2-out"))));
        Assert.Contains("B2", ex.Message);
    }

    [Fact]
    public void NothingRouted_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: false, b1: false), Outputs((AudioBusId.A1, A1Out), (AudioBusId.B1, B1Out))));
        Assert.Contains("Roteie o microfone", ex.Message);
    }

    [Fact]
    public void LoopbackOnA1Output_ThrowsFeedbackError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: true, b1: false), Outputs((AudioBusId.A1, A1Out)), systemCapture: A1Out));
        Assert.Contains("feedback", ex.Message);
        Assert.Contains("A1", ex.Message);
    }

    [Fact]
    public void LoopbackOnB1Output_ThrowsFeedbackError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: false, b1: true), Outputs((AudioBusId.B1, B1Out)), systemCapture: B1Out));
        Assert.Contains("feedback", ex.Message);
    }

    [Fact]
    public void LoopbackOnSameDeviceIgnoringCase_IsStillRejected()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Validate(Mixer(a1: true, b1: false), Outputs((AudioBusId.A1, "USB-AUDIO")), systemCapture: "usb-audio"));
    }

    [Fact]
    public void LoopbackOnDifferentDevice_IsAccepted()
    {
        Validate(Mixer(a1: true, b1: true),
            Outputs((AudioBusId.A1, A1Out), (AudioBusId.B1, B1Out)), systemCapture: LoopbackDevice);
    }

    [Fact]
    public void ValidConfigWithoutLoopback_IsAccepted()
    {
        Validate(Mixer(a1: true, b1: false), Outputs((AudioBusId.A1, A1Out)));
    }

    [Fact]
    public void OnlyB1Routed_IsAccepted()
    {
        Validate(Mixer(a1: false, b1: true), Outputs((AudioBusId.B1, B1Out)));
    }

    [Fact]
    public void AllFiveBusesRouted_IsAccepted()
    {
        Validate(Mixer(a1: true, b1: true, a2: true, a3: true, b2: true),
            Outputs((AudioBusId.A1, A1Out), (AudioBusId.A2, "a2-out"), (AudioBusId.A3, "a3-out"),
                (AudioBusId.B1, B1Out), (AudioBusId.B2, "b2-out")));
    }

    [Fact]
    public void DeviceChangeMatchesAnyUsedEndpoint_IgnoringCase()
    {
        var args = new MicrophoneAudioEngine.StartArgs("mic-id",
            Outputs((AudioBusId.A1, A1Out)), LoopbackDevice);
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "mic-id"));
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "MONITOR-OUT"));
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "loopback-device"));
        Assert.False(MicrophoneAudioEngine.IsRelevant(args, "another-device"));
        Assert.False(MicrophoneAudioEngine.IsRelevant(args, ""));
    }

    [Fact]
    public void DeviceChangeOnUnusedEndpoint_IsNotRelevant()
    {
        var args = new MicrophoneAudioEngine.StartArgs("mic-id",
            Outputs((AudioBusId.A1, A1Out), (AudioBusId.B1, B1Out)), null);
        Assert.False(MicrophoneAudioEngine.IsRelevant(args, "hdmi-output"));
    }

    [Fact]
    public void DeviceChangeOnAnyBusEndpoint_IsRelevant()
    {
        var args = new MicrophoneAudioEngine.StartArgs("mic-id",
            Outputs((AudioBusId.A1, A1Out), (AudioBusId.B2, "b2-out")), null);
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "b2-out"));
    }
}
