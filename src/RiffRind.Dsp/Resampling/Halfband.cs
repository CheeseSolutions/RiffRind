using System.Runtime.CompilerServices;

namespace RiffRind.Dsp.Resampling;

/// <summary>2× up/down sampler state for one channel: two allpass chains with alternating coefficients.</summary>
internal sealed class Halfband
{
    private readonly float[] _coefs;
    private readonly float[] _upX, _upY, _downX, _downY;

    public Halfband(float[] coefs)
    {
        _coefs = coefs;
        _upX = new float[coefs.Length];
        _upY = new float[coefs.Length];
        _downX = new float[coefs.Length];
        _downY = new float[coefs.Length];
    }

    public void Reset()
    {
        Array.Clear(_upX); Array.Clear(_upY); Array.Clear(_downX); Array.Clear(_downY);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Stages(ref float s0, ref float s1, float[] x, float[] y)
    {
        var c = _coefs;
        var n = c.Length;
        var i = 0;
        for (; i + 1 < n; i += 2)
        {
            var t0 = (s0 - y[i]) * c[i] + x[i];
            var t1 = (s1 - y[i + 1]) * c[i + 1] + x[i + 1];
            x[i] = s0; x[i + 1] = s1;
            y[i] = t0; y[i + 1] = t1;
            s0 = t0; s1 = t1;
        }
        if (i < n)
        {
            var t0 = (s0 - y[i]) * c[i] + x[i];
            x[i] = s0;
            y[i] = t0;
            s0 = t0;
        }
    }

    /// <summary>One input sample → two output samples at twice the rate.</summary>
    public void Up(float input, out float out0, out float out1)
    {
        float even = input, odd = input;
        Stages(ref even, ref odd, _upX, _upY);
        out0 = even;
        out1 = odd;
    }

    /// <summary>Two input samples → one output sample at half the rate.</summary>
    public float Down(float in0, float in1)
    {
        float s0 = in1, s1 = in0;
        Stages(ref s0, ref s1, _downX, _downY);
        return 0.5f * (s0 + s1);
    }
}
