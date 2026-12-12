# ADR 0018: Lessons

- Status: accepted (2026-11-28, planned with the user in [learn.md](../learn.md); L1 built on `l1-lessons`).
- Context: the user wants the app to teach guitar and music theory with organised lessons, hands-on practice and
  links into the player's songs. The lessons must work for any instrument the app supports (4–8 strings, bass, any
  tuning, left-handed), so nothing in them can be written down for one guitar.

## Decisions

| Topic | Decision |
|---|---|
| Where it lives | **`RiffRind.Learn`** (Music + Songs only): the catalog (courses → units → lessons), the steps, figures and exercise charts. Content, no engine and no screen. **AppCore** adds who a lesson is for (`Lessons.ContextOf`: the seat's gear and tuning, the profile's hand), what its views force (`Lessons.Apply`), running an exercise (`LessonRun`) and the progress (`ProgressStore`, `LessonProgress`). **App** draws: `LearnScreen`, `LessonScreen`, `Panels/LessonFigures`. |
| Lessons are code | A lesson is a C# function of a `LessonBuilder` (user's decision D6): positions, names and charts are worked out from the `LessonContext`, so a lesson is right in drop D, on a 7-string or on a bass. |
| Words | Every text is a key of the string table. The English words are written next to the lesson that uses them (`LessonBuilder.T`) and collected by building every lesson once per test instrument (`Curriculum.English`); the app adds them to `Strings`. A translation replaces keys. Placeholders (`{low}`, `{s1}`…) are filled per instrument. This is content, so ADR 0011's "words belong to the screens" doesn't apply to it; the screens' own words stay in `Texts`. |
| Steps | Read (words + a figure that sounds), Watch (the chart played for the player), Try (the chart judged), Tool (an app screen, e.g. the tuner). Quizzes, Listen and Check out join in later milestones. |
| Exercise charts | A `Song` with one track, a bar of count-in and the beat grid (`ChartBuilder`, in beats). Watch plays it with `PartSynth` into the seat's input, so it sounds through the player's tone, with the click mixed in (`PartAudition` + `Clicks.Mix`); the views follow the audition's clock. Try opens it as the song being played, its audio a metronome WAV made in memory (`Clicks.Wav`), and judges it with the ordinary `PlayDetection` (wait mode or in time). Nothing of it reaches the song progress or the last song. |
| Forced views | A lesson's exercise names what the views must show (`LessonView`); the rest stays the profile's. A "Lesson view" chip says so (D9). |
| Progress | Per profile in `progress/<profile>.json` (`Lessons`): the step reached, best and last score in percent, done. No stars (D10). |
| Open lessons | Nothing is locked (D2); `Curriculum.Path` only decides Continue. Lessons not written yet are listed, dimmed. |

## Consequences

- `PartSynth` is the one synthesizer for lessons, the tour and song tones' Listen (D5): improving it improves all.
- A Watch without audio moves on a timer, silently; a Try without a seat is played but not judged.
- The tests build every lesson for 6, 7 and 8 strings, drop D, a 4- and a 5-string bass and left-handed, and check
  that every text has words and no placeholder is left.

## Amendment (2026-11-28, L2): quizzes

A **quiz step** holds a generator, not questions: `Quiz.Ask(random, index)` makes each question when it is asked, so
every round is new and a quiz can grow harder with its index. Answers are played (a note by pitch, judged by the
tuner's analysis on a tap of its own that never mutes; a chord by root and kind via `ChordListener`) or chosen.
Played answers are never judged by string (detection can't tell strings apart, docs/learn.md §2): the usual place is
shown after a miss. Texts that many lessons share (interval names, answer words) live under `learn.common.*`; option
texts that are the same in every language (note and chord names) are literals (`Text.Of`).

## Amendment (2026-11-29): song links

Lessons link to the player's own songs through a song index (`SongFacts` per section, in Learn; built and cached by
`AppCore.LearnIndex`). A lesson states what it looks for as `LinkQuery`s (weight and words from a section's facts);
the links are a last step, `CheckOutStep`, attached in the catalog (`Lessons/Links.cs`) so lesson content stays
unaware of them. Ranking and the player's progress live in AppCore. A link opens ordinary practice with a
`PracticeStart` (section, speed, forced view); nothing new in the play screen beyond drawing with the forced view.

## Amendment (2026-11-29): techniques

Technique sounds live in `PartSynth` (D5: one synthesizer). Mistakes are charts, not synth modes, except two flags
combined into one sound (palm mute + dead note = choked). A lesson try is recorded through the detection's take
recording (the same WAV + sidecar as `tools/RiffRind.Takes` reads) and measured offline by
`Analysis.Technique.TechniqueMeter`; its numbers are worded in the app, as descriptions with first-guess limits, until
measured on real takes.

## Amendment (2026-11-29): reference and harmony

The Reference is built from the same pieces as the lessons (`RiffRind.Learn.Reference` makes the figures and sounds,
the app only draws and plays them), so a lesson's figure and the Reference never disagree. Harmony (`Harmony`) and
scale shapes (`ScaleShapes`) are worked out, not looked up, like chord fingerings: any tuning gets its boxes and CAGED
shapes, and a progression is written once as numerals and placed in any key.

## Amendment (2026-11-29): exercises carry their scale, backing and capo

A lesson's chart is still an ordinary `Song`, so practice, detection and the views need nothing lesson-specific: what
the lesson adds rides on the chart (`Track.Scale`, `Track.Capo`) or beside it (`Exercise.Backing`, a track that is
heard and never judged). The views only gain switches (`ScaleDegrees`, `HideNotes`) that lessons force like the other
view settings. Reviews are lessons built from other lessons' quizzes; quiz results are kept per kind of question so
they can lean on what was missed.

## Amendment (2026-11-30, cleanup 4): who a lesson is for

`LessonContext` is what every instrument's lessons need; the guitar's tuning, hand and positions are
`Learn.Guitar.GuitarContext`, and its chart entries `GuitarChartBuilder` (ADR 0019). A lesson names the kind of
instrument it is written for (`Lesson.For`; null: any), the catalog offered is the seat's, and progress is kept per
kind. The two-pass build that fingers a lesson's chord changes is the guitar context's (`LessonContext.Build`).

