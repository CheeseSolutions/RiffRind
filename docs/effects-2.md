# Effects, second round

Status: **on `effects-tone-match`, measured, not heard by ear** (2026-11-28). Asked for by the user: the pedals
mainstream rock and metal use that were missing, a Leslie above all. Continues [M4-effects.md](../work/milestones/M4-effects.md).

## How they were chosen

By what the song library asks for. The Rocksmith charts list their gear, so the 871 archives in
`~/Music/RiffRind/Songs` were tallied by gear piece (songs using it at least once):

| Gear in the charts | Songs | Was there? | Now |
|---|---|---|---|
| Amps and cabinets (every tone) | 871 | only with a NAM capture and an IR the user supplies | `ampsim`, `cabsim`: built in, no files |
| Studio EQ, 5- and 8-band graphic EQs | 843 / 420 / 125 | parametric `eq` | `graphiceq` (8 octave bands) |
| Spring reverb | 236 | plate-like `reverb` | `spring` |
| Acoustic emulator | 205 | no | `acoustic` |
| Lo-fi filter | 90 | no | `lofi` |
| Octave up, other pitch pedals | 85 | no | `pitch` (±24 semitones) |
| Tremolos | ~45 | no | `tremolo` |
| Tape, valve and "cosmic" echoes | ~40 | clean `delay` | `tape` |
| Rotary speaker | 20 | no | `rotary` |
| Treble/range boosters | 11 | no | `boost` |
| Uni-Vibe kinds | few | `phaser` | `vibe` |

Left for later: ring modulator, bit crusher, talk box/auto-wah (envelope filter), harmonizer in key, noise-shaped
octave fuzz. None is used by more than a handful of songs.

## The effects

All in `RiffRind.Dsp/Effects`, registered in `EffectCatalog`, no allocation or locking in `Process`, covered by the
catalog-wide tests (no allocation, finite, no click on a parameter jump, bypass). Numbers from
`tests/RiffRind.Dsp.Tests/NewEffectTests.cs`.

| Effect | What it models | Measured |
|---|---|---|
| `rotary` Rotary speaker | 800 Hz crossover; horn and drum as Doppler delay lines with amplitude and tone swing; two microphones (stereo); drum 0.86 × the horn's speed; inertia when the rate changes (horn 0.8 s, drum 3.2 s); drive | horn swing 13.5 dB at 6.15 Hz, Doppler sideband −3.6 dB; drum 5.2 dB at 5.38 Hz; 2 → 6 Hz spins up, doesn't jump |
| `tremolo` | amplitude LFO, sine to square | 6.0 dB swing at 6.3 Hz for 50 % |
| `vibe` | 4 staggered allpass stages, lamp lag; chorus or vibrato | notches sweep; vibrato mode has no dry |
| `tape` Tape echo | one head, time changes crossfade; wow 0.47 + 1.13 Hz, flutter 7.1 Hz; saturation and tone loss in the loop | each repeat −3.8 dB, its highs −13.1 dB; wobble beats 26 dB against a steady tone |
| `spring` Spring reverb | 3 springs, each 24 stretched allpasses in a feedback loop (the "drip") | RT60 1.30 s set to 1.5 s, 3.70 s set to 4 s; first echo at 600 Hz after 37.0 ms, at 4 kHz after 47.5 ms |
| `pitch` Pitch shifter | one moving read head, jumps of one matched period (correlation), 30 ms window | ±12 and +7 semitones at 0.0 dB, residue of the original −84 dB |
| `graphiceq` | 8 peaking bands, 50 Hz-6.4 kHz, ±15 dB | - |
| `lofi` | band-limited, driven: AM radio, telephone | - |
| `acoustic` | body resonance, top sparkle, scooped mids | - |
| `boost` | clean, treble or mid boost, 0-30 dB | - |
| `ampsim` Amp | 7 voices (Clean, Tweed, Chime, Crunch, Lead, High gain, Bass): 1-3 valve stages, 4× oversampled, tone stack per voice | THD at gain 2/5/9: Clean 0.2/1.3/16.1 %, High gain 14.5/37.7/54.7 %; aliasing ≤ −143 dB |
| `cabsim` Cabinet | 6 cabinets as filter sets (1x12 open to 8x10 bass), mic position, resonance | responses per cabinet in the test |

`ampsim` and `cabsim` are approximations for when there is no capture: a NAM model with an IR stays the better amp.
They exist so that a chart's tone can play out of the box (see [S7](spikes/S7-tone-matching.md)).

## To check by ear

1. Studio: add **Rotary speaker** after a clean amp. Rate 6 Hz: the fast Leslie; set it to 0.8 Hz and it slows down
   over seconds, not at once. Stereo should swirl.
2. **Tape echo** at 375 ms: repeats get darker; raise wobble and they warble.
3. **Spring reverb**, drip up: the "boing" on a muted pick attack.
4. **Pitch** at +12 with mix 50 %: an octave on top, chords stay recognisable; −12 for single notes.
5. **Amp** + **Cabinet** with no model loaded: each voice from clean to high gain, no fizz at the top.
6. The example chains under `~/Music/RiffRind/ToneMatch/examples` use all of the above.
