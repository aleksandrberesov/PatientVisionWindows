using System.Runtime.InteropServices;

namespace PatientVision.App.Audio;

/// <summary>
/// Writes rendered mono samples into a WASAPI buffer in the endpoint's shared-mode mix format
/// (IEEE float32, PCM16 or PCM32; any channel count, the same signal on every channel).
/// Scratch arrays are sized once for the stream; <see cref="Write"/> never allocates.
/// </summary>
internal sealed class DeviceSampleWriter
{
    private readonly float[]? _f32;
    private readonly short[]? _s16;
    private readonly int[]? _s32;

    private DeviceSampleWriter(int channels, int sampleRate, int bits, bool isFloat, int maxFrames)
    {
        Channels = channels;
        SampleRate = sampleRate;
        var size = maxFrames * channels;
        if (isFloat) _f32 = new float[size];
        else if (bits == 16) _s16 = new short[size];
        else _s32 = new int[size];
    }

    public int Channels { get; }

    public int SampleRate { get; }

    /// <summary>Reads a WAVEFORMATEX(TENSIBLE); null when the format is not one we can write.</summary>
    public static DeviceSampleWriter? Create(IntPtr waveFormat, int maxFrames)
    {
        var tag = (ushort)Marshal.ReadInt16(waveFormat, 0);
        int channels = Marshal.ReadInt16(waveFormat, 2);
        var sampleRate = Marshal.ReadInt32(waveFormat, 4);
        int bits = Marshal.ReadInt16(waveFormat, 14);
        if (tag == Wasapi.WaveFormatExtensible && Marshal.ReadInt16(waveFormat, 16) >= 22)
            tag = (ushort)Marshal.ReadInt32(waveFormat, 24); // first field of the SubFormat GUID

        var isFloat = tag == Wasapi.WaveFormatIeeeFloat && bits == 32;
        var isPcm = tag == Wasapi.WaveFormatPcm && (bits == 16 || bits == 32);
        if (channels <= 0 || sampleRate <= 0 || !(isFloat || isPcm)) return null;
        return new DeviceSampleWriter(channels, sampleRate, bits, isFloat, maxFrames);
    }

    public void Write(ReadOnlySpan<float> mono, IntPtr destination)
    {
        var channels = Channels;
        var count = mono.Length * channels;
        if (_f32 is { } f32)
        {
            for (var f = 0; f < mono.Length; f++)
                for (var c = 0; c < channels; c++) f32[f * channels + c] = mono[f];
            Marshal.Copy(f32, 0, destination, count);
        }
        else if (_s16 is { } s16)
        {
            for (var f = 0; f < mono.Length; f++)
            {
                var v = (short)Math.Round(mono[f] * short.MaxValue);
                for (var c = 0; c < channels; c++) s16[f * channels + c] = v;
            }
            Marshal.Copy(s16, 0, destination, count);
        }
        else
        {
            var s32 = _s32!;
            for (var f = 0; f < mono.Length; f++)
            {
                var v = (int)Math.Round(mono[f] * (double)int.MaxValue);
                for (var c = 0; c < channels; c++) s32[f * channels + c] = v;
            }
            Marshal.Copy(s32, 0, destination, count);
        }
    }
}
