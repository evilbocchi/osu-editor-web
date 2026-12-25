using ManagedBass.Fx;

namespace ManagedBass.Engine;

/// <summary>Second order filter design, following the same cookbook formulae as BASS_FX (RBJ).</summary>
internal static class Biquad
{
    public static (double b0, double b1, double b2, double a1, double a2) Design(BQFParameters p, double sampleRate)
    {
        double omega = 2 * Math.PI * Math.Clamp(p.fCenter, 1, sampleRate / 2 - 1) / sampleRate;
        double sin = Math.Sin(omega), cos = Math.Cos(omega);
        double gain = Math.Pow(10, p.fGain / 40);

        double alpha = p.fQ > 0
            ? sin / (2 * p.fQ)
            : p.fBandwidth > 0
                ? sin * Math.Sinh(Math.Log(2) / 2 * p.fBandwidth * omega / sin)
                : sin / 2 * Math.Sqrt((gain + 1 / gain) * (1 / Math.Max(p.fS, 0.01) - 1) + 2);

        double shelf = 2 * Math.Sqrt(gain) * alpha;

        var (b0, b1, b2, a0, a1, a2) = p.lFilter switch
        {
            BQFType.LowPass => ((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha),
            BQFType.HighPass => ((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha),
            BQFType.BandPass => (alpha, 0, -alpha, 1 + alpha, -2 * cos, 1 - alpha),
            BQFType.BandPassQ => (sin / 2, 0, -sin / 2, 1 + alpha, -2 * cos, 1 - alpha),
            BQFType.Notch => (1, -2 * cos, 1, 1 + alpha, -2 * cos, 1 - alpha),
            BQFType.PeakingEQ => (1 + alpha * gain, -2 * cos, 1 - alpha * gain, 1 + alpha / gain, -2 * cos, 1 - alpha / gain),
            BQFType.LowShelf => (gain * (gain + 1 - (gain - 1) * cos + shelf), 2 * gain * (gain - 1 - (gain + 1) * cos), gain * (gain + 1 - (gain - 1) * cos - shelf),
                gain + 1 + (gain - 1) * cos + shelf, -2 * (gain - 1 + (gain + 1) * cos), gain + 1 + (gain - 1) * cos - shelf),
            BQFType.HighShelf => (gain * (gain + 1 + (gain - 1) * cos + shelf), -2 * gain * (gain - 1 + (gain + 1) * cos), gain * (gain + 1 + (gain - 1) * cos - shelf),
                gain + 1 - (gain - 1) * cos + shelf, 2 * (gain - 1 - (gain + 1) * cos), gain + 1 - (gain - 1) * cos - shelf),
            _ => (1 - alpha, -2 * cos, 1 + alpha, 1 + alpha, -2 * cos, 1 - alpha),
        };

        return (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
    }
}
