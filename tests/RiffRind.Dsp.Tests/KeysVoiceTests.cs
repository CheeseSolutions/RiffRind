using RiffRind.Dsp.Instruments;

namespace RiffRind.Dsp.Tests;

/// <summary>The built-in keys (ADR 0023): notes start, ring, are damped and make room, and nothing allocates.</summary>
public class KeysVoiceTests
{
    private const int Rate = 48000, Block = 64;

    private static float[] Render(KeysVoice voice, double seconds)
    {
        var all = new float[(int)(seconds * Rate) / Block * Block];
        for (var at = 0; at < all.Length; at += Block) voice.Render(all.AsSpan(at, Block), Rate);
        return all;
    }

    private static float Peak(ReadOnlySpan<float> x)
    {
        var peak = 0f;
        foreach (var v in x) peak = MathF.Max(peak, MathF.Abs(v));
        return peak;
    }

    /// <summary>The strongest frequency of <paramref name="x"/> between 20 Hz and 2 kHz (a plain search: no FFT needed here).</summary>
    private static double Loudest(ReadOnlySpan<float> x)
    {
        var (best, at) = (0.0, 0.0);
        for (var f = 20.0; f < 2000; f *= Math.Pow(2, 1 / 48.0))
        {
            double re = 0, im = 0;
            for (var i = 0; i < x.Length; i++) { re += x[i] * Math.Cos(2 * Math.PI * f * i / Rate); im += x[i] * Math.Sin(2 * Math.PI * f * i / Rate); }
            if (re * re + im * im > best) (best, at) = (re * re + im * im, f);
        }
        return at;
    }

    [Fact]
    public void Nothing_sounds_until_a_key_goes_down()
    {
        var voice = new KeysVoice();
        Assert.False(voice.Active);
        Assert.All(Render(voice, 0.1), v => Assert.Equal(0f, v));
    }

    [Theory]
    [InlineData(45, 110.0)]
    [InlineData(60, 261.63)]
    [InlineData(76, 659.26)]
    public void A_note_sounds_at_its_pitch(int pitch, double hz)
    {
        var voice = new KeysVoice();
        voice.NoteOn(pitch, 90);
        var sound = Render(voice, 0.5);
        Assert.InRange(Loudest(sound.AsSpan(Rate / 10)), hz * 0.985, hz * 1.015);
    }

    [Fact]
    public void A_harder_stroke_is_louder_and_brighter()
    {
        float[] Play(int velocity)
        {
            var voice = new KeysVoice();
            voice.NoteOn(57, velocity);
            return Render(voice, 0.2);
        }
        static float Roughness(float[] x)
        {
            // How much the wave moves per sample against how large it is: more overtones, more movement.
            float moved = 0, size = 0;
            for (var i = 1; i < x.Length; i++) { moved += MathF.Abs(x[i] - x[i - 1]); size += MathF.Abs(x[i]); }
            return moved / size;
        }
        var (soft, hard) = (Play(30), Play(120));
        Assert.True(Peak(hard) > 4 * Peak(soft), $"{Peak(hard)} vs {Peak(soft)}");
        Assert.True(Roughness(hard) > 1.3f * Roughness(soft), $"{Roughness(hard)} vs {Roughness(soft)}");
        Assert.InRange(Peak(hard), 0.1f, 0.3f);
    }

    [Fact]
    public void A_held_note_rings_on_and_a_let_go_note_is_damped()
    {
        var held = new KeysVoice();
        held.NoteOn(60, 100);
        var ringing = Render(held, 1.0);
        Assert.True(Peak(ringing.AsSpan(Rate * 9 / 10)) > 0.3f * Peak(ringing), "a held note still rings after a second");
        Assert.True(Peak(ringing.AsSpan(Rate * 9 / 10)) < 0.95f * Peak(ringing), "and has decayed");

        var let = new KeysVoice();
        let.NoteOn(60, 100);
        Render(let, 0.2);
        let.NoteOff(60);
        var after = Render(let, 1.0);
        Assert.True(Peak(after.AsSpan(Rate / 2)) < 0.001f, "a let-go note is gone within half a second");
        Assert.False(let.Active);
    }

    [Fact]
    public void It_starts_without_a_click_and_stays_inside_full_scale_with_ten_keys_down()
    {
        var voice = new KeysVoice();
        voice.NoteOn(60, 127);
        var start = new float[Block];
        voice.Render(start, Rate);
        Assert.True(MathF.Abs(start[0]) < 0.01f, $"first sample {start[0]}");
        foreach (var pitch in new[] { 36, 43, 48, 52, 55, 64, 67, 72, 76 }) voice.NoteOn(pitch, 127);
        var peak = Peak(Render(voice, 1.0));
        Assert.True(peak < 1f, $"ten keys at full force peak at {peak}");
    }

    [Fact]
    public void More_keys_than_voices_push_out_the_oldest_and_a_key_struck_again_takes_one_voice()
    {
        var voice = new KeysVoice();
        for (var k = 0; k < KeysVoice.Polyphony + 8; k++) voice.NoteOn(30 + k, 80);
        Assert.Equal(KeysVoice.Polyphony, voice.Sounding);
        voice.Reset();
        Assert.False(voice.Active);
        for (var k = 0; k < 6; k++)
        {
            voice.NoteOn(60, 80);
            Render(voice, 0.1); // the stroke before has made room by now
        }
        Assert.Equal(1, voice.Sounding);
        voice.AllOff();
        Render(voice, 1.0);
        Assert.False(voice.Active);
    }

    [Fact]
    public void The_same_events_give_the_same_samples()
    {
        float[] Play()
        {
            var voice = new KeysVoice();
            voice.NoteOn(48, 70);
            var a = Render(voice, 0.1);
            voice.NoteOn(64, 110);
            voice.NoteOff(48);
            return [.. a, .. Render(voice, 0.3)];
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void Playing_does_not_allocate()
    {
        var voice = new KeysVoice();
        var block = new float[Block];
        voice.NoteOn(60, 90);
        voice.Render(block, Rate);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 2000; i++)
        {
            if (i % 7 == 0) voice.NoteOn(36 + i % 60, 1 + i % 127);
            if (i % 11 == 0) voice.NoteOff(36 + i % 60);
            voice.Render(block, Rate);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
