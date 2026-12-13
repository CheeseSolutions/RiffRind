# S7: assembling a tone by ear

Status: **spike done, not heard by the user** (2026-11-28). Code: `tools/spikes/S7.ToneMatch`. Asked for by the user:
can an effect chain that sounds like the song's guitar be built by analysis, kept sane by what is known about
pedalboards?

## Verdict

| Source of the tone | Works? | Use |
|---|---|---|
| The chart's own description (Rocksmith manifests list every pedal, amp, cabinet and rack unit with its knobs) | Yes: 871 of 871 archives, 5154 tones, every one of the 22 684 translated blocks builds | **The default route**, and what a song plays when nothing else was chosen. `RocksmithTones` (in `RiffRind.Formats.Rocksmith`), `Track.ToneDefinitions` |
| By ear from an **isolated guitar** (a stem, a DI through an unknown rig, a solo intro) | Mostly: gain class, amp family, EQ, compressor, one modulation with its rate, delay time; reverb about half the time | Feasible as a tool: 6-16 s per tone, 60-150 chains tried |
| By ear from the **full mix** | No. The spectrum can be matched, a wobble is heard but put down to the wrong effect, delays and reverbs are guesses | Only for trimming a known chain's EQ, and even that is doubtful |

So: a song's tone should come from its chart where there is one, and the by-ear assembler is worth building into the
application only for isolated guitar. Charts without a description (Guitar Pro, MusicXML) and with only a full mix
keep needing a hand-picked tone.

## Method

Everything is score-informed: the chart says which note sounds when, so the recording is measured only at the
harmonics of the notes being played.

1. **A dry guitar to try chains on.** `PartSynth` plays the chart's passage (14 s, picked for many held and stopped
   notes in one tone) as a DI.
2. **Features** of the target and of every candidate chain's output (`Features.cs`):
   - envelope: harmonic power per third octave (22 bands), relative;
   - dynamics: how a note fades and dulls, how hard its attack is (compression and gain);
   - modulation: AM and FM spectra of held notes' harmonics at 20 rates, 0.5-14 Hz. Per stereo side, then averaged:
     a rotary's two microphones move against each other and cancel in the sum;
   - tail: what is left at a note's pitch after the next note on its string stopped it (a dry string is silent there),
     through a filter narrow enough to tell a semitone apart;
   - onsets: spectral rise per 5 ms. `EchoCorrelation` asks how much of what the target's onsets have over the
     chain's is the chain's own onsets again, later. The song's rhythm is in both and cancels; a delay is a peak.
3. **Stages**, each with few candidates and a margin to clear, in pedalboard order (`Matcher.cs`):
   amp voice × gain with a cabinet → overdrive or compressor in front, if the dynamics ask → graphic EQ, **solved**
   from the envelope difference rather than searched → at most one modulation, at the rate the held notes wobble →
   at most one delay, at the time the onsets return → at most one reverb.
   The slots are the heuristic: compressor and drive before the amp, modulation after the cabinet, delay before
   reverb, one of a kind. A chain has at most 8 blocks, and a block is added only when the feature it is for
   improves by a margin, so bogus chains don't grow.
4. `Refine` starts from a given chain (the chart's translation) and only trims EQ, modulation rate, delay and reverb.

## Measured: known answers

A hidden chain is played by the synthesized part (another seed and a brighter pickup than the matcher's guitar),
the matcher sees only the audio. "In a mix": another song's recording under it at the guitar's level.

| Example | Gain (THD) | Modulation | Delay | Reverb | Spectrum off | Blocks |
|---|---|---|---|---|---|---|
| 1 clean amp, spring reverb | 1 → 1 % | - | - | found | 1.4 dB | 3 → 3 |
| 2 crunch amp (with reverb) | 29 → 21 % | - | - | missed | 0.5 dB | 3 → 3 |
| 3 tremolo | 5 → 4 % | 5.2 → 5.3 Hz | - | missed | 0.7 dB | 4 → 3 |
| 4 chorus, delay, reverb | 1 → 0 % | chorus, rate off: 0.9 → 1.3 Hz | 450 → 454 ms | missed | 0.8 dB | 6 → 6 |
| 5 high gain, scooped | 48 → 46 % | - | - | - | 0.5 dB | 3 → 3 |
| 6 lead: overdrive, amp, delay, reverb | 13 → 41 % | - | missed | found | 1.6 dB | 5 → 4 |
| 7 **compressor, clean amp, rotary, tape echo** (the user's description of Black Hole Sun's intro) | 1 → 0 % | rotary 6.2 → 6.35 Hz | 430 → 433 ms | - | 0.6 dB | 5 → 6 |
| 8 the same in a mix | 1 → 4 % | phaser instead of rotary, rate right | wrong: 660 ms | - | 1.8 dB | 5 → 6 |
| 9 the lead in a mix | 13 → 41 % | a chorus that isn't there | missed | missed | 2.9 dB | 5 → 3 |

Reading it:
- Example 7 is recovered whole from isolated audio: compressor, clean amp, the same cabinet, a rotary at the right
  speed, an echo at the right time (as a plain delay; tape or digital isn't told apart).
- Gain: clean / crunch / high gain is right every time alone; an overdrive into a crunch amp comes back as one
  high-gain amp (6), which sounds alike but isn't the same chain.
- Delay time is exact when found (2 of 3 alone). It is lost under high gain, where the repeats are compressed into
  the sustain.
- Reverb is the weak stage: 2 of 5. It needs notes stopped by the next on their string, and passages have few.
- In a mix every stage after the EQ fails.

## Measured: real recordings (full mix)

`song <file> [track] [--tone name]` writes the recording, the dry guitar and three renderings to compare. The
"distance" is the feature loss; lower is closer. Not listened to.

| Song, tone | Chart's tone as translated | By ear | Chart's tone refined |
|---|---|---|---|
| Black Hole Sun, lead, `SoundBlack_rotomod` (36-50 s) | 30.5 | 23.0: chime amp, overdrive, compressor, **chorus at 2.8 Hz** (the rotary is heard as a 6.9 Hz wobble, then not confirmed) | 26.1 |
| Creep, lead, `Creep_clean` | 32.3 | 15.8 | 27.8 |
| Where the Streets Have No Name, lead, `u2wher_cleandelay` | 14.8 | 9.4; onsets return at 560 ms (correlation 0.32-0.53) but no delay removes it: it is the song's own rhythm | 11.3 |

The lower by-ear distances are mostly the EQ fitting the whole band's spectrum at the guitar's harmonics: not
evidence of a better tone. The chart for Black Hole Sun describes its rotary tone as CA85 amp, 5-band EQ, rotary
(rate 100, depth 62, mix 48), 4x12, studio EQ, plate reverb: no tape echo, no compressor. The user's description has
both; example 7 is that chain.

## Library coverage of the chart route

`gear` over `~/Music/RiffRind/Songs`: 871 songs, 5154 distinct tones, 22 684 blocks, none invalid. Median 4 blocks
per tone, 90 % up to 6, most 7. By effect: graphic EQ 6590, amp 4767, cabinet 4735, compressor 1919, reverb 710,
chorus 698, spring 692, EQ 387, acoustic 381, overdrive 371, pitch 212, fuzz 201, wah 183, delay 152, lo-fi 151,
tape 139, distortion 91, tremolo 66, flanger 63, phaser 57, gate 37, vibe 33, rotary 27, boost 22.
Not translated: ring modulator, bit crusher, bass filter delay (no effect of that kind yet).

The translation is by description (amp family → voice, knob → parameter by rule of thumb), so it is in the right
family, not a match. Amp gain: `10·(knob/100)^0.6`.

## What to listen to

`~/Music/RiffRind/ToneMatch/examples/<n ...>/`: `target.wav` (the hidden chain), `matched.wav` (the found chain on
the matcher's guitar), `matched, on the target's guitar.wav` (the fairest comparison), `dry guitar.wav`,
`matched.json`, `report.txt`; `summary.txt` in the folder above. Real songs:
`~/Music/RiffRind/ToneMatch/<song - part - tone>/` with `0 recording.wav` to `4 chart tone refined.wav`.
A `.json` copied into `~/.local/share/CheeseHub/RiffRind/tones` shows up in the Studio.

```
dotnet run -c Release --project tools/spikes/S7.ToneMatch -- examples
dotnet run -c Release --project tools/spikes/S7.ToneMatch -- song <file> [track] [--tone name] [--from s] [--to s]
dotnet run -c Release --project tools/spikes/S7.ToneMatch -- gear
```

## Open

- Done (2026-11-28, the user's decision): a song tone nobody chose for, with no library tone of its name, plays the
  chart's translation; the Song tones screen offers it as "From the chart" ([A6-song-tones.md](../../work/milestones/A6-song-tones.md)).
  The translated chains' loudness against the user's own tones hasn't been checked.
- By ear on a real isolated guitar hasn't been tried (no stems here; the synthesized guitar on both sides flatters
  the result). A DI take replayed through a known chain would be the next test.
- Reverb detection; tape against digital delay; drive pedal against amp gain; wah and pitch effects aren't searched.
- Source separation (a stem from the mix) would move the full-mix case toward the isolated one. No permissively
  licensed separator has been looked at.
