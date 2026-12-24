using CamadaAudio.AudioEngine;

namespace CamadaAudio.Tests;

public sealed class EngineStartValidationTests
{
    private const string MonitorOut = "monitor-out";
    private const string TransmissionOut = "transmission-out";
    private const string LoopbackDevice = "loopback-device";

    private static void Validate(bool monitorRouted, bool transmissionRouted,
        string? monitorOut, string? transmissionOut, string? systemCapture = null)
        => MicrophoneAudioEngine.ValidateStart(monitorRouted, transmissionRouted,
            monitorOut, transmissionOut, systemCapture);

    [Fact]
    public void NoOutputSelected_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: true, transmissionRouted: false, monitorOut: null, transmissionOut: null));
        Assert.Contains("pelo menos uma saída", ex.Message);
    }

    [Fact]
    public void RoutedMonitorWithoutOutput_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: true, transmissionRouted: true, monitorOut: null, transmissionOut: TransmissionOut));
        Assert.Contains("Monitor", ex.Message);
    }

    [Fact]
    public void RoutedTransmissionWithoutOutput_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: true, transmissionRouted: true, monitorOut: MonitorOut, transmissionOut: null));
        Assert.Contains("Transmissão", ex.Message);
    }

    [Fact]
    public void NothingRouted_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: false, transmissionRouted: false, monitorOut: MonitorOut, transmissionOut: TransmissionOut));
        Assert.Contains("Roteie o microfone", ex.Message);
    }

    [Fact]
    public void LoopbackOnMonitorOutput_ThrowsFeedbackError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: true, transmissionRouted: false,
                monitorOut: MonitorOut, transmissionOut: null, systemCapture: MonitorOut));
        Assert.Contains("feedback", ex.Message);
    }

    [Fact]
    public void LoopbackOnTransmissionOutput_ThrowsFeedbackError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: false, transmissionRouted: true,
                monitorOut: null, transmissionOut: TransmissionOut, systemCapture: TransmissionOut));
        Assert.Contains("feedback", ex.Message);
    }

    [Fact]
    public void LoopbackOnSameDeviceIgnoringCase_IsStillRejected()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Validate(monitorRouted: true, transmissionRouted: false,
                monitorOut: "USB-AUDIO", transmissionOut: null, systemCapture: "usb-audio"));
    }

    [Fact]
    public void LoopbackOnDifferentDevice_IsAccepted()
    {
        Validate(monitorRouted: true, transmissionRouted: true,
            monitorOut: MonitorOut, transmissionOut: TransmissionOut, systemCapture: LoopbackDevice);
    }

    [Fact]
    public void ValidConfigWithoutLoopback_IsAccepted()
    {
        Validate(monitorRouted: true, transmissionRouted: false,
            monitorOut: MonitorOut, transmissionOut: null);
    }

    [Fact]
    public void OnlyTransmissionRouted_IsAccepted()
    {
        Validate(monitorRouted: false, transmissionRouted: true,
            monitorOut: null, transmissionOut: TransmissionOut);
    }

    [Fact]
    public void DeviceChangeMatchesAnyUsedEndpoint_IgnoringCase()
    {
        var args = new MicrophoneAudioEngine.StartArgs("mic-id", MonitorOut, null, LoopbackDevice);
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "mic-id"));
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "MONITOR-OUT"));
        Assert.True(MicrophoneAudioEngine.IsRelevant(args, "loopback-device"));
        Assert.False(MicrophoneAudioEngine.IsRelevant(args, "another-device"));
        Assert.False(MicrophoneAudioEngine.IsRelevant(args, ""));
    }

    [Fact]
    public void DeviceChangeOnUnusedEndpoint_IsNotRelevant()
    {
        var args = new MicrophoneAudioEngine.StartArgs("mic-id", MonitorOut, TransmissionOut, null);
        Assert.False(MicrophoneAudioEngine.IsRelevant(args, "hdmi-output"));
    }
}
