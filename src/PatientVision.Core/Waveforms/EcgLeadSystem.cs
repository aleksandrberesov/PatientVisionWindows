namespace PatientVision.Core.Waveforms;

/// <summary>Heart (dipole) vector in mV. X = patient's left, Y = inferior (towards the feet),
/// Z = anterior.</summary>
internal struct Vec3
{
    public double X;
    public double Y;
    public double Z;

    public Vec3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    /// <summary>Vector from a frontal-plane angle (degrees, 0 = lead I, +90 = aVF), its frontal
    /// magnitude and an anterior (+) / posterior (-) component.</summary>
    public static Vec3 Frontal(double angleDeg, double magnitude, double z)
    {
        var a = angleDeg * Math.PI / 180.0;
        return new Vec3(magnitude * Math.Cos(a), magnitude * Math.Sin(a), z);
    }

    public void Add(in Vec3 v, double k)
    {
        X += v.X * k;
        Y += v.Y * k;
        Z += v.Z * k;
    }
}

/// <summary>
/// Projects the heart vector onto the 12 standard leads. Limb leads come from I and II with the
/// exact Einthoven / Goldberger identities (III = II - I, aVR = -(I+II)/2, aVL = I - II/2,
/// aVF = II - I/2), so they are mutually consistent sample by sample. Precordial lead vectors use the
/// transverse-plane angles of CardioSimulator's DerivedLeads (V1 115°, V2 94°, V3 70°, V4 45°,
/// V5 23°, V6 0°, measured from the patient's left towards anterior) with per-lead gains.
/// </summary>
internal static class EcgLeadSystem
{
    private const double Sin60 = 0.86602540378443865;

    private static readonly Vec3[] Precordial = Build();

    /// <summary>Write the 12 leads in <see cref="WaveChannels.EcgLeads"/> order.</summary>
    public static void Project(in Vec3 h, Span<float> leads)
    {
        var i = (float)h.X;
        var ii = (float)(0.5 * h.X + Sin60 * h.Y);
        Limb(i, ii, leads);
        for (var k = 0; k < 6; k++)
        {
            var v = Precordial[k];
            leads[6 + k] = (float)(v.X * h.X + v.Y * h.Y + v.Z * h.Z);
        }
    }

    private static void Limb(float i, float ii, Span<float> leads)
    {
        leads[0] = i;
        leads[1] = ii;
        leads[2] = ii - i;
        leads[3] = -(i + ii) / 2f;
        leads[4] = i - ii / 2f;
        leads[5] = ii - i / 2f;
    }

    private static Vec3[] Build()
    {
        double[] angles = { 115, 94, 70, 45, 23, 0 };
        double[] gains = { 1.0, 1.6, 1.7, 1.6, 1.35, 1.15 };
        var result = new Vec3[6];
        for (var k = 0; k < 6; k++)
        {
            var a = angles[k] * Math.PI / 180.0;
            result[k] = new Vec3(gains[k] * Math.Cos(a), gains[k] * 0.12, gains[k] * Math.Sin(a));
        }
        return result;
    }
}
