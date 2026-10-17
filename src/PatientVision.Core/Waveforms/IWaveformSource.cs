namespace PatientVision.Core.Waveforms;

/// <summary>What the renderer needs from the waveform engine: one ring per channel at a common
/// sample rate. The engine advances in simulation time; the renderer only reads.</summary>
public interface IWaveformSource
{
    /// <summary>Samples per second for every channel.</summary>
    int SampleRate { get; }

    SampleRing GetRing(WaveChannel channel);
}

/// <summary>Kind of a detected heart beat, for the QRS tone and the beat marker.</summary>
public enum BeatKind { Normal, Ventricular, Paced }

/// <summary>Raised by the engine at each R peak (simulation time in seconds).</summary>
public readonly record struct BeatEvent(double Time, BeatKind Kind);
