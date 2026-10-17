using System.Globalization;
using System.Text;
using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;

namespace PatientVision.Core.Tests.Waveforms;

/// <summary>Runs only when PV_DUMP_WAVES names a directory (visual verification aid).</summary>
public sealed class DumpFactAttribute : FactAttribute
{
    public DumpFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PV_DUMP_WAVES")))
            Skip = "Set PV_DUMP_WAVES=<dir> to dump waveform CSVs for tools/plot_waves.py";
    }
}

/// <summary>
/// Dumps waveform CSVs for tools/plot_waves.py: <c>concept.csv</c> (concept-default state, last 30 s of
/// every channel) and one CSV per rhythm / capnogram scenario for the gallery.
/// </summary>
public sealed class WaveformDumpTests
{
    private static readonly WaveChannel[] GalleryChannels =
    {
        WaveChannel.EcgI, WaveChannel.EcgII, WaveChannel.EcgV1, WaveChannel.EcgV5,
        WaveChannel.Pleth, WaveChannel.Abp, WaveChannel.Cvp,
    };

    private static readonly WaveChannel[] RespChannels =
    {
        WaveChannel.Paw, WaveChannel.Flow, WaveChannel.Co2, WaveChannel.Resp,
    };

    [DumpFact]
    public void DumpWaves()
    {
        var dir = Environment.GetEnvironmentVariable("PV_DUMP_WAVES")!;
        Directory.CreateDirectory(dir);

        var concept = new WaveformEngine();
        var state = new MonitorState();
        WaveTestKit.Run(concept, state, 50);
        Write(Path.Combine(dir, "concept.csv"), concept, Enum.GetValues<WaveChannel>(), 30);

        Scenario(dir, "sinus_120", s => s.Ecg.HeartRate = 120);
        Scenario(dir, "sinus_40", s => s.Ecg.HeartRate = 40);
        Scenario(dir, "pvc_12", s => { s.Ecg.HeartRate = 70; s.Ecg.PvcPerMin = 12; });
        Scenario(dir, "af_110", s => { s.Ecg.Rhythm = EcgRhythm.AtrialFibrillation; s.Ecg.HeartRate = 110; });
        Scenario(dir, "flutter_150", s => { s.Ecg.Rhythm = EcgRhythm.AtrialFlutter; s.Ecg.HeartRate = 150; });
        Scenario(dir, "flutter_75", s => { s.Ecg.Rhythm = EcgRhythm.AtrialFlutter; s.Ecg.HeartRate = 75; });
        Scenario(dir, "svt_180", s => { s.Ecg.Rhythm = EcgRhythm.Svt; s.Ecg.HeartRate = 180; });
        Scenario(dir, "vt_170", s => { s.Ecg.Rhythm = EcgRhythm.VentricularTachycardia; s.Ecg.HeartRate = 170; });
        Scenario(dir, "vf", s => s.Ecg.Rhythm = EcgRhythm.VentricularFibrillation);
        Scenario(dir, "torsades", s => s.Ecg.Rhythm = EcgRhythm.Torsades);
        Scenario(dir, "asystole", s => s.Ecg.Rhythm = EcgRhythm.Asystole);
        Scenario(dir, "chb_38", s => { s.Ecg.Rhythm = EcgRhythm.CompleteAvBlock; s.Ecg.HeartRate = 38; });
        Scenario(dir, "paced_70", s => { s.Ecg.Rhythm = EcgRhythm.Paced; s.Ecg.HeartRate = 70; });
        Scenario(dir, "vf_cpr", s => { s.Ecg.Rhythm = EcgRhythm.VentricularFibrillation; s.Ecg.CprActive = true; });
        Scenario(dir, "recorded_75", s =>
        {
            s.Ecg.Rhythm = EcgRhythm.Recorded;
            s.Ecg.RecordedPathology = "test75";
        }, e => e.LoadRecordedRhythm("test75", 250, SyntheticRecording.Leads(250, 75, 8.0, withLeadII: false)));

        RespScenario(dir, "capno_sharkfin", s => s.Co2.Shape = CapnoShape.SharkFin);
        RespScenario(dir, "capno_irregular", s => s.Co2.Shape = CapnoShape.Irregular);
        RespScenario(dir, "resp_peep5_pip25_rr12", s =>
        {
            s.Ventilation.Pip = 25;
            s.Ventilation.Peep = 5;
            s.Ventilation.RespRate = 12;
        });
    }

    private static void Scenario(string dir, string name, Action<MonitorState> setup, Action<WaveformEngine>? prepare = null)
    {
        var engine = new WaveformEngine();
        prepare?.Invoke(engine);
        var state = new MonitorState();
        setup(state);
        WaveTestKit.Run(engine, state, 20);
        Write(Path.Combine(dir, $"rhythm_{name}.csv"), engine, GalleryChannels, 10);
    }

    private static void RespScenario(string dir, string name, Action<MonitorState> setup)
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        setup(state);
        WaveTestKit.Run(engine, state, 40);
        Write(Path.Combine(dir, $"resp_{name}.csv"), engine, RespChannels, 24);
    }

    private static void Write(string path, WaveformEngine engine, IReadOnlyList<WaveChannel> channels, double seconds)
    {
        var columns = channels.Select(c => WaveTestKit.Tail(engine, c, seconds)).ToArray();
        var n = columns.Min(c => c.Length);
        var sb = new StringBuilder();
        sb.Append('t');
        foreach (var c in channels) sb.Append(',').Append(c);
        sb.Append('\n');
        for (var i = 0; i < n; i++)
        {
            sb.Append((i / (double)engine.SampleRate).ToString("F4", CultureInfo.InvariantCulture));
            foreach (var col in columns) sb.Append(',').Append(col[col.Length - n + i].ToString("G6", CultureInfo.InvariantCulture));
            sb.Append('\n');
        }
        File.WriteAllText(path, sb.ToString());
    }
}
