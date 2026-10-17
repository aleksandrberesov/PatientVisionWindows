using System.Globalization;
using System.Text;
using PatientVision.Core.Domain;
using PatientVision.Core.Waveforms;

namespace PatientVision.Core.Tests.Waveforms;

/// <summary>
/// Golden waveform statistics for cross-platform parity (Android prompt 02): the default concept state,
/// seed 20261016, 1800 frames of 1/60 s. Writes docs/spec/golden/waveform_stats.csv when
/// PV_GOLDEN_DIR is set; otherwise only checks that the statistics are finite.
/// </summary>
public sealed class WaveformGoldenTests
{
    [Fact]
    public void DefaultState_WaveformStatistics()
    {
        var engine = new WaveformEngine();
        var state = new MonitorState();
        const int frames = 1800;
        for (var i = 0; i < frames; i++) engine.Advance(1.0 / 60.0, state);

        var csv = new StringBuilder("channel,samples,mean,min,max,rms\n");
        foreach (var channel in Enum.GetValues<WaveChannel>())
        {
            var ring = engine.GetRing(channel);
            // The last 20 s: every channel is in steady state by then.
            var from = Math.Max(ring.Oldest, ring.Count - 20 * engine.SampleRate);
            double sum = 0, sumSq = 0, min = double.MaxValue, max = double.MinValue;
            long n = 0;
            for (var k = from; k < ring.Count; k++)
            {
                double v = ring[k];
                sum += v;
                sumSq += v * v;
                min = Math.Min(min, v);
                max = Math.Max(max, v);
                n++;
            }
            var mean = sum / n;
            var rms = Math.Sqrt(sumSq / n);
            Assert.True(double.IsFinite(mean) && double.IsFinite(rms), $"{channel} statistics are not finite");
            csv.Append(string.Create(CultureInfo.InvariantCulture, $"{channel},{n},{mean:F5},{min:F5},{max:F5},{rms:F5}\n"));
        }

        var dir = Environment.GetEnvironmentVariable("PV_GOLDEN_DIR");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "waveform_stats.csv"), csv.ToString());
        }
    }
}
