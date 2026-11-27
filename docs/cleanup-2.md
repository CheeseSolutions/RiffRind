# Cleanup 2: layering inside the projects

Branch `cleanup-2` (2026-11-27), asked for by the user after a review of the whole code base (API, layers,
dependencies). The review found the project-level layering sound (no UI or render references below the screens, only
`Render` sees SDL and OpenGL, the engine core is reached only through its contract) and the problems inside the
projects: game rules in the views and the screens, presentation in `Game` and `AppCore`, screens acting as the
composition root, an engine contract that had become a grab bag, hard-wired audio formats, and copies. Every
package below is one commit. Nothing here changes what the player sees or hears, except where it says so.

## 1. Bugs and quick fixes

- One rule for a typed or pasted path, `AppPaths.FromTyped` / `ExistingFile`, instead of three. The song folder field
  replaced every `~` in a path, not only a leading one; a typed model or IR that doesn't exist no longer clears the
  block's file.
- `RocksmithKeys.DefaultPath` is in the application data folder, like `AppPaths.Default` (on Windows they were two
  different folders).
- Settings → Details read the Rocksmith key file twice a second on the UI thread; now when it opens and on a full rescan.
- `SongSyncEditor.Save`: the background re-import can't fault (an import error lands in the library's errors as
  before), `UnauthorizedAccessException` is reported like an `IOException`.
- `LiveDetector.RecordingError` is volatile (it is written on the detection thread).
- Dead members removed: `PluginLibrary.DefaultFolder`, `ToneService.Auditioned`, `Ui.ActionName`, `Ui.PopupOpen`.

## 2. The views only draw

- `Fretbuzz.Views` no longer references `Fretbuzz.Ui`. The views take a `ViewOptions` (drawing terms: note speed,
  left-handed, theory labels on or off, numerals, the string colours as a function, the words they write). The
  player's `ViewSettings` (with `ViewMode` and `TheoryLabels`) moved from `Game` to `AppCore`, where profiles keep it;
  `ChartViewsPanel` (App) turns one into the other when the profile changes and splits a view between highway and
  tab. The Play screen (one per seat) and the sync screen share it instead of copying it.
- One place per rule both views follow:
  - `NoteLook`: a note's verdict, whether it is the note to play, the wrong-attack flash (0.6 s in both now; the tab
    flashed 0.5 s and lit notes that did sound);
  - `NoteMarks`: bend steps, the highway's letters, the tab's marks (one bend table; the highway's arrow version is gone);
  - `ViewColors`: marks, bends, hits, misses, wrong attacks (the copies had drifted apart slightly);
  - `Neck`: the frets of the neck and the span of an open string (shared with `HighwayCamera`);
  - `Easing`; `Note.SlideTarget` in `Songs` (the camera took the larger of the two slide targets, the views the pitched one).
- `HighwayView` is split by job: the frame and camera, the neck (`HighwayView.Neck.cs`), notes
  (`HighwayView.Notes.cs`), the words over the picture (`HighwayView.Hud.cs`). The HUD's words come from the string
  table (`view.*` keys); its unused song-info branch is gone.
- `TabMarks`: what the tab writes per onset (P.M. and let-ring spans, bends, vibrato), which slides run into the next
  note and the strings' names (spelled for the song's key, from `Music.Notes`) are worked out once per chart instead
  of while drawing.
- `NoteResults`: the wrong attack is timed on its own steady clock (`SinceWrong`) instead of a static `WallNow`; the
  notes heard in it are found once when it happens, not per note per frame; `Accuracy` and `OnTime` (35 ms) for the
  score the HUD showed; ties are counted once per chart, not on every verdict.
- `ChartData.MaxFret` is the chart's highest fret (the views apply their own minimum neck); `LyricLines` (line breaking
  for the lyrics strip) moved to `Views`.
- The Play screen updates detection before it draws, not inside a draw method.
- Checked: screenshots of the highway, highway + tab, tab and technical tab at the same song time are pixel for pixel
  the same before and after.
