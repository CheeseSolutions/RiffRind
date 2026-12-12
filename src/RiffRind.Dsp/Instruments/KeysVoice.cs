namespace RiffRind.Dsp.Instruments;

/// <summary>
/// The built-in keys: an electric piano made of two sine operators per note (the second modulates the first, hard
/// at the attack and less as the note rings, harder the harder the key was struck) and a short high "tine" at the
/// attack. Notes decay like a struck bar, low ones longer; letting a key go damps its note. It is deterministic
/// (no noise), so the same events give the same samples: the live engine and the part synth share it.
/// <see cref="NoteOn"/>, <see cref="NoteOff"/> and <see cref="Render"/> are for one thread (the audio thread, or an
/// offline render) and never allocate.
/// </summary>
public sealed class KeysVoice
{
    /// <summary>Notes that can sound at once; one more takes the place of the oldest.</summary>
    public const int Polyphony = 32;
    /// <summary>One full-force note's peak, about: ten keys struck at once with full force stay just under full scale (measured, 0.95).</summary>
    public const float NoteLevel = 0.15f;
    /// <summary>Seconds the attack takes, a let-go note takes to fade (to 1/e), and a note pushed out by a new one.</summary>
    private const float Attack = 0.003f, Release = 0.07f, Choke = 0.004f;
    /// <summary>Seconds a held note rings (to 1/e) at the lowest and the highest pitch of <see cref="LowPitch"/>..<see cref="HighPitch"/>.</summary>
    private const float LowDecay = 5.0f, HighDecay = 0.9f;
    private const int LowPitch = 28, HighPitch = 96;
    /// <summary>The modulation: its depth at the softest and the hardest stroke, what is left of it once the attack is
    /// over, and how long the attack's part takes to go (to 1/e).</summary>
    private const float SoftIndex = 0.35f, HardIndex = 2.6f, SustainIndex = 0.3f, IndexDecay = 0.28f;
    /// <summary>The tine: its pitch as a multiple of the note's, its level against the note's, how long it rings.</summary>
    private const float TineRatio = 13f, TineLevel = 0.22f, TineDecay = 0.045f;
    /// <summary>Below this a note is over.</summary>
    private const float Silence = 1e-4f;

    private struct Note
    {
        public bool Active, Held;
        public int Pitch;
        public long Started;
        /// <summary>Cycles per second, and the phases of the carrier, the modulator and the tine (cycles).</summary>
        public float Frequency, Phase, ModPhase, TinePhase;
        /// <summary>The note's peak, how far the attack has come (0–1), and the envelopes of the note, the modulation
        /// and the tine (1 at the attack).</summary>
        public float Level, Rise, Ring, Bright, Tine;
        public float Index, Decay;
        /// <summary>Fading out fast: a new note took its key or its place.</summary>
        public bool Choked;
    }

    private readonly Note[] _notes = new Note[Polyphony];
    private long _counter;
    private int _active;

    /// <summary>Whether anything sounds (a render would add something).</summary>
    public bool Active => _active > 0;
    /// <summary>How many notes sound.</summary>
    public int Sounding => _active;

    /// <summary>A key goes down: <paramref name="pitch"/> (MIDI), <paramref name="velocity"/> 1–127.</summary>
    public void NoteOn(int pitch, int velocity)
    {
        if (pitch is < 0 or > 127 || velocity <= 0) return;
        var free = -1;
        var oldest = 0;
        for (var i = 0; i < _notes.Length; i++)
        {
            ref var n = ref _notes[i];
            if (!n.Active) { if (free < 0) free = i; continue; }
            // The key's own note makes room for the new stroke.
            if (n.Pitch == pitch && !n.Choked) n.Choked = true;
            if (n.Started < _notes[oldest].Started || !_notes[oldest].Active) oldest = i;
        }
        var at = free >= 0 ? free : oldest;
        if (free >= 0) _active++;
        var force = Math.Clamp(velocity / 127f, 0f, 1f);
        var height = Math.Clamp((pitch - LowPitch) / (float)(HighPitch - LowPitch), 0f, 1f);
        _notes[at] = new Note
        {
            Active = true,
            Held = true,
            Pitch = pitch,
            Started = ++_counter,
            Frequency = 440f * MathF.Pow(2f, (pitch - 69) / 12f),
            // Loudness follows the force a little less than squarely, as struck instruments do.
            Level = NoteLevel * MathF.Pow(force, 1.6f),
            Rise = 0,
            Ring = 1,
            Bright = 1,
            Tine = 1,
            // High notes are purer: less modulation up there keeps them from turning harsh.
            Index = (SoftIndex + (HardIndex - SoftIndex) * force * force) * (1 - 0.6f * height),
            Decay = LowDecay * MathF.Pow(HighDecay / LowDecay, height),
        };
    }

    /// <summary>A key is let go: its note is damped.</summary>
    public void NoteOff(int pitch)
    {
        for (var i = 0; i < _notes.Length; i++)
            if (_notes[i].Active && _notes[i].Pitch == pitch) _notes[i].Held = false;
    }

    /// <summary>Every key is let go.</summary>
    public void AllOff()
    {
        for (var i = 0; i < _notes.Length; i++) _notes[i].Held = false;
    }

    /// <summary>Stops everything at once (a new render from silence).</summary>
    public void Reset()
    {
        Array.Clear(_notes);
        _active = 0;
    }

    /// <summary>Adds the sounding notes' next samples to <paramref name="output"/> (mono, at <paramref name="sampleRate"/>).</summary>
    public void Render(Span<float> output, int sampleRate)
    {
        if (_active == 0 || sampleRate <= 0) return;
        var dt = 1f / sampleRate;
        var rise = dt / Attack;
        var bright = MathF.Exp(-dt / IndexDecay);
        var tine = MathF.Exp(-dt / TineDecay);
        var release = MathF.Exp(-dt / Release);
        var choke = MathF.Exp(-dt / Choke);
        for (var v = 0; v < _notes.Length; v++)
        {
            ref var n = ref _notes[v];
            if (!n.Active) continue;
            var ring = MathF.Exp(-dt / n.Decay) * (n.Choked ? choke : n.Held ? 1f : release);
            var step = n.Frequency * dt;
            // The tine only where it is a pitch the rate can carry.
            var tineStep = step * TineRatio;
            var tineLevel = tineStep < 0.45f ? TineLevel : 0f;
            float phase = n.Phase, modPhase = n.ModPhase, tinePhase = n.TinePhase;
            float up = n.Rise, env = n.Ring, index = n.Bright, ting = n.Tine;
            for (var i = 0; i < output.Length; i++)
            {
                var depth = n.Index * (SustainIndex + (1 - SustainIndex) * index);
                var sample = MathF.Sin(MathF.Tau * phase + depth * MathF.Sin(MathF.Tau * modPhase));
                if (tineLevel > 0) sample += tineLevel * ting * MathF.Sin(MathF.Tau * tinePhase);
                output[i] += sample * n.Level * up * env;
                phase += step; if (phase >= 1f) phase -= 1f;
                modPhase += step; if (modPhase >= 1f) modPhase -= 1f;
                tinePhase += tineStep; if (tinePhase >= 1f) tinePhase -= 1f;
                if (up < 1f) up = MathF.Min(1f, up + rise);
                env *= ring;
                index *= bright;
                ting *= tine;
            }
            (n.Phase, n.ModPhase, n.TinePhase) = (phase, modPhase, tinePhase);
            (n.Rise, n.Ring, n.Bright, n.Tine) = (up, env, index, ting);
            if (env < Silence)
            {
                n.Active = false;
                _active--;
            }
        }
    }
}
