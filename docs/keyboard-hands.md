# Keyboard hands: fingering and ghost hands on the keys

Asked for by the user (2026-12-03): the keyboard has no fingering and no ghost hands as the guitar has; plan and
build them, on the hand the guitar's hands already use. Decisions: [ADR 0024](adr/0024-keyboard-hands.md). The
keyboard itself: [keyboard.md](keyboard.md). The hand: [hand-anatomy.md](hand-anatomy.md),
[ghost-hands.md](ghost-hands.md).

Sources are marked as in [fingering.md](fingering.md): **[R]** read in the original, **[F]** read through a
summarising fetch, **[S]** a search snippet only, **[EST]** no source, an estimate to tune by eye. Nothing marked
[S] or [EST] is a fact.

## 1. How a piano is fingered

### Spans between fingers

The base of every rule-based planner is Parncutt, Sloboda, Clarke, Raekallio and Desain, *An ergonomic model of
keyboard fingering for melodic fragments* (Music Perception 14/4, 1997) **[R]**. For each pair of right-hand fingers
it gives six spans in semitones, from the lower-numbered finger to the higher: the smallest and largest that are
practical (possible at a tempo), comfortable and relaxed. Negative spans are the thumb under a finger or a finger over
the thumb.

| Pair | MinPrac | MinComf | MinRel | MaxRel | MaxComf | MaxPrac |
|---|---|---|---|---|---|---|
| 1-2 | −5 | −3 | 1 | 5 | 8 | 10 |
| 1-3 | −4 | −2 | 3 | 7 | 10 | 12 |
| 1-4 | −3 | −1 | 5 | 9 | 12 | 14 |
| 1-5 | −1 | 1 | 7 | 10 | 13 | 15 |
| 2-3 | 1 | 1 | 1 | 2 | 3 | 5 |
| 2-4 | 1 | 1 | 3 | 4 | 5 | 7 |
| 2-5 | 2 | 2 | 5 | 6 | 8 | 10 |
| 3-4 | 1 | 1 | 1 | 2 | 2 | 4 |
| 3-5 | 1 | 1 | 3 | 4 | 5 | 7 |
| 4-5 | 1 | 1 | 1 | 2 | 3 | 5 |

The left hand is the mirror image: the same table with the spans' signs turned **[R]**. The paper rounds to whole
semitones "for simplicity" and names the weakness itself: a semitone is not a distance (E to F is a white key's
width, C to C♯ about half of it), and a hand has a size. Jacobs (2001) replaced semitones by key distances for that
reason **[S]**. Fretbuzz keeps the table as the paper gives it and turns it into millimetres through the keys'
places (section 3), scaled by the player's hand size.

### The paper's twelve rules **[R]**

Points of difficulty per pair or triple of consecutive notes; the fingering with the fewest points wins.

1. **Stretch**: 2 points per semitone beyond MaxComf or below MinComf.
2. **Small span**: per semitone below MinRel, 1 point with the thumb, 2 without.
3. **Large span**: per semitone above MaxRel, 1 point with the thumb, 2 without.
4. **Position-change count**: over three notes, where the first and third are further apart than their fingers'
   comfortable span: 2 points for a full change (the middle note is the thumb's, lies between the two, and the outer
   two are past the practical span), 1 for a half change.
5. **Position-change size**: the semitones by which the first and third are past the comfortable span.
6. **Weak finger**: 1 point for each use of finger 4 or 5.
7. **Three-four-five**: 1 point when 3, 4 and 5 follow each other in any order.
8. **Three to four**: 1 point for 3 followed by 4 (4-3 was 45 % more frequent than 3-4 in 30 000 sight-read notes).
9. **Four on black**: 1 point for 3 and 4 in a row with 3 on white and 4 on black.
10. **Thumb on black**: 1 point, 2 more if the note before is white, 2 more if the note after is white.
11. **Five on black**: 2 points if the note before is white, 2 if the note after is.
12. **Thumb passing**: 1 point for a pass on one level (white to white, black to black), 3 where the finger is on a
    white key and the thumb goes to a black one.

The model is for one-voice fragments; it forbids the same finger on two different consecutive notes and says nothing
about chords, repeated notes or held notes. What Fretbuzz adds for those is in section 4 and is **[EST]**.

### What statistics say

Nakamura, Saito and Yoshii, *Statistical learning and estimation of piano fingering* (Information Sciences 517,
2020; arXiv 1904.10237) **[R]** fingered 150 pieces by several pianists each (the PIG dataset: 309 fingerings,
about 100 000 notes) and trained hidden Markov models on them. Two pianists agree on about 71 % of a piece's notes
(least in Bach, most in Chopin): **no planner can be "right" on more than that**, and a match with any of the
pianists is the fairer measure. Their figures over 30 test pieces:

| Method | Any one pianist (M_gen) | The closest pianist (M_high) | Some pianist, per note (M_soft) |
|---|---|---|---|
| A pianist against the others | 71.4 % | 79.1 % | 90.8 % |
| HMM, third order | 64.5 % | 71.0 % | 85.5 % |
| HMM, first order | 61.7 % | 68.3 % | 82.8 % |
| Neural networks | 61.3–61.5 % | 66.1–66.2 % | 82.5–82.8 % |
| A rule-based search (Balliauw's, on the 14 pieces it finished) | 56.7 % | 62.4 % | 78.2 % |

So a rule-based planner in the mid-50s to low 60s against one pianist is the state of the art's lower half, and one
at 65 % matches the best published model.

### The PIG dataset is not used

Its page (beam.kisarazu.ac.jp/research/PianoFingeringDataset, read 2026-12-03) says "Only nonprofit, academic use is
allowed" and hands the download out after a registration. Fretbuzz is not academic research, and a registration is
the user's to make, so **the dataset was not downloaded**; the user chose it as the reference before its terms were
read. `tools/Fretbuzz.Takes --keys --pig <folder>` reads its fingering files (the format is in the paper: one note a
line, `id onset offset pitch onVelocity offVelocity hand finger`, hand 0 right and 1 left, left-hand fingers
negative, `1_2` a change of finger on a held key) for whoever has it under its terms. Measured here instead: the
textbook fingerings in the tests, and fingered public-domain scores through the MusicXML importer (section 6).

## 2. How the hands sit and move **[EST]** unless marked

- The forearm lies about level with the keys and in line with the hand; the elbow hangs a little in front of the
  keyboard. The wrist is level, neither dropped nor raised.
- Fingers are curved; 2 to 5 play on their tips' pads, the thumb on the side of its end bone near the nail, lying
  nearly along the key.
- White keys are played in the front half; a black key further in. With a short finger (1 or 5) on a black key the
  whole hand moves in, which is why the paper's rules 10 and 11 charge for it **[R]**.
- The thumb passes under the palm while the finger before it still holds; the hand travels on over it. A finger
  passes over the thumb the other way. Past the practical spans the hand lifts and shifts.
- A key goes down about 10 mm **[S]**; a finger arrives over its key before the note and falls with the stroke.
- With the pedal down a hand may leave a key that still sounds.

## 3. The keys in millimetres

An octave spans 164 to 165 mm, a white key is about 23.5 mm wide at its front and a black key 13.7 mm **[S]**
(Wikipedia, *Musical keyboard*). White keys are about 150 mm long and black keys about 95 mm **[S]** (one site, and it
calls the measure "height"); a black key stands about 12 mm above the white ones **[EST]**. `Music.Keyboard.KeyLayout`
holds them; the plan and the view both read it.

## 4. The plan

(Written as it is built: the hand split, the planner's passes and costs, what the tests assert.)

## 5. The hands in the view

(Written as it is built.)

## 6. Measured

(Written as it is built.)

## 7. Not built

(Written as it is built.)
