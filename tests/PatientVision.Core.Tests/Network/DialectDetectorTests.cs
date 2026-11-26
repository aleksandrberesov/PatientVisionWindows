using PatientVision.Core.Network;

namespace PatientVision.Core.Tests.Network;

public class DialectDetectorTests
{
    [Theory]
    [InlineData("{\"type\":\"time\",\"datetime\":\"x\"}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"query\",\"pathology\":\"p\"}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"rhythm\",\"pathology\":\"p\",\"leads\":{}}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"upload\",\"filename\":\"manifest.txt\",\"size\":1}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"points\",\"values\":[]}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"start\",\"sampleRate\":500}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"start\",\"params\":{\"pathology\":\"ecg1\"}}", TcpDialect.Ecg)]
    [InlineData("{\"type\":\"start\",\"intervalMs\":1000}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"start\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"vitals\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"clinical_state\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"monitor_config\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"cpr\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"event\",\"category\":\"c\",\"message\":\"m\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"battery_request\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"sensors_request\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"labor_state\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"actions_request\"}", TcpDialect.Patient)]
    [InlineData("{\"type\":\"hello\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"ping\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"parameters\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"patient_info\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"alarm_limits\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"alarm\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"nibp\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"monitor_settings\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"monitor_status_request\"}", TcpDialect.PatientVision)]
    [InlineData("{\"type\":\"stop\"}", TcpDialect.Unknown)]
    [InlineData("{\"type\":\"ack\"}", TcpDialect.Unknown)]
    public void Classify(string json, TcpDialect expected) =>
        Assert.Equal(expected, DialectDetector.Classify(TcpProtocol.Decode(json)));

    [Fact]
    public void FirstDecisiveFrameLocksTheDialect()
    {
        var d = TcpDialect.Unknown;
        d = DialectDetector.Update(d, new TcpMessage.StopCommand());
        Assert.Equal(TcpDialect.Unknown, d);
        d = DialectDetector.Update(d, new TcpMessage.TimeMessage { Datetime = "x" });
        Assert.Equal(TcpDialect.Ecg, d);
        d = DialectDetector.Update(d, new TcpMessage.VitalsMessage());
        Assert.Equal(TcpDialect.Ecg, d);
        Assert.Equal(TcpDialect.Patient, DialectDetector.Update(TcpDialect.Patient, new TcpMessage.HelloMessage()));
    }
}
