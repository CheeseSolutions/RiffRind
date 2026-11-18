using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Views;
using ImGuiNET;
using Silk.NET.OpenGL;

namespace Fretbuzz.App;

/// <summary>The Play tab (M8): the current song on the 3D highway, with transport and view settings.</summary>
internal sealed class PlayPanel : IDisposable
{
    private readonly SongSession _session;
    private readonly SongsPanel _songs;
    private readonly Func<Settings> _settings;
    private readonly Action<Settings> _change;
    private readonly RenderTarget _target, _tabTarget;
    private readonly HighwayView _highway;
    private readonly TabView _tab;
    private static readonly string[] ModeNames = ["Highway", "Tab", "Technical tab", "Highway + tab"];
    private Task<(Song? Song, string? Error)>? _restoring;
    private LibraryEntry? _restoringEntry;
    private string? _restoreError;
    private double? _seekOnOpen;
    private readonly PlayDetection _detection;
    private static readonly string[] StrictnessNames = ["Lenient", "Normal", "Strict"];

    public PlayPanel(GL gl, Font font, SongSession session, SongsPanel songs, PlayDetection detection, Func<Settings> settings, Action<Settings> change, double? seek)
    {
        _detection = detection;
        _session = session;
        _songs = songs;
        _settings = settings;
        _change = change;
        _seekOnOpen = seek;
        _target = new RenderTarget(gl, samples: 4);
        _tabTarget = new RenderTarget(gl, samples: 4);
        _highway = new HighwayView(gl, font);
        _tab = new TabView(gl, font);
    }

    public void Draw()
    {
        Restore();
        if (_session.Song is not { } song || _session.Clock is not { } clock)
        {
            _detection.Hide();
            ImGui.Spacing();
            ImGui.TextDisabled(_restoring is not null ? "Loading the last song..." : _restoreError ?? "Pick a song in the Songs tab and press \"Open in Play tab\".");
            return;
        }
        if (_seekOnOpen is { } seek) { clock.Seek(seek); _seekOnOpen = null; }

        // Transport.
        var playing = clock.IsPlaying;
        if (ImGui.Button(playing ? "Pause" : "Play", new Vector2(60, 0))) Toggle();
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220);
        var tracks = song.Tracks;
        var current = _session.TrackIndex >= 0 ? tracks[_session.TrackIndex] : null;
        if (ImGui.BeginCombo("##track", current is null ? "(no track)" : $"{current.Name} ({SongsPanel.TuningName(current.Instrument, current.Tuning)})"))
        {
            for (var i = 0; i < tracks.Count; i++)
                if (ImGui.Selectable($"{tracks[i].Name} ({SongsPanel.TuningName(tracks[i].Instrument, tracks[i].Tuning)})##{i}", i == _session.TrackIndex))
                {
                    _session.SelectTrack(i);
                    _change(_settings() with { PlayTrack = tracks[i].Name });
                }
            ImGui.EndCombo();
        }
        SongsPanel.DrawPosition(_session, _settings, _change);

        DrawViewSettings();
        DrawDetection();
        var view = _settings().View;
        _highway.Settings = view;
        _tab.Settings = view;
        _highway.Results = _detection.Results;
        _tab.Results = _detection.Results;

        // The view fills the rest of the tab.
        var size = ImGui.GetContentRegionAvail();
        if (size.X < 16 || size.Y < 16 || _session.Chart is not { } chart) return;
        var time = _session.ViewTime;
        switch (view.Mode)
        {
            case ViewMode.Tab or ViewMode.TechnicalTab:
                Show(_tabTarget, size, (t, w, h) => _tab.Draw(t, w, h, chart, time, view.Mode == ViewMode.TechnicalTab));
                break;
            case ViewMode.HighwayAndTab:
                var tabHeight = MathF.Round(Math.Clamp(size.Y * 0.36f, 120, 420));
                Show(_target, size with { Y = size.Y - tabHeight }, (t, w, h) => _highway.Draw(t, w, h, chart, time));
                Show(_tabTarget, size with { Y = tabHeight }, (t, w, h) => _tab.Draw(t, w, h, chart, time, technical: false));
                break;
            default:
                Show(_target, size, (t, w, h) => _highway.Draw(t, w, h, chart, time));
                break;
        }

        if (!ImGui.GetIO().WantTextInput && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            if (ImGui.IsKeyPressed(ImGuiKey.Space, false)) Toggle();
            if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) clock.Seek(Math.Max(0, _session.AudioTime - 5));
            if (ImGui.IsKeyPressed(ImGuiKey.RightArrow)) clock.Seek(_session.AudioTime + 5);
        }
    }

    /// <summary>Renders a view at the panel's pixel size and shows it as an image. (The lambdas allocate a little per
    /// frame in this dev panel; the views themselves don't.)</summary>
    private static void Show(RenderTarget target, Vector2 size, Action<RenderTarget, int, int> draw)
    {
        var scale = ImGui.GetIO().DisplayFramebufferScale;
        draw(target, (int)(size.X * scale.X), (int)(size.Y * scale.Y));
        ImGui.Image((nint)target.Texture, size, new Vector2(0, 1), new Vector2(1, 0));
    }

    private void DrawViewSettings()
    {
        var view = _settings().View;
        void Set(ViewSettings next) => _change(_settings() with { View = next });
        ImGui.SetNextItemWidth(150);
        var mode = (int)view.Mode;
        if (ImGui.Combo("##mode", ref mode, ModeNames, ModeNames.Length)) Set(view with { Mode = (ViewMode)mode });
        var highway = view.Mode is ViewMode.Highway or ViewMode.HighwayAndTab;
        var tab = view.Mode != ViewMode.Highway;
        if (highway)
        {
            ImGui.SameLine();
            var speed = view.NoteSpeed;
            ImGui.SetNextItemWidth(120);
            if (ImGui.SliderFloat("note speed", ref speed, 4, 20, "%.1f")) Set(view with { NoteSpeed = speed });
        }
        if (tab)
        {
            ImGui.SameLine();
            var speed = view.TabSpeed;
            ImGui.SetNextItemWidth(120);
            if (ImGui.SliderFloat("tab speed", ref speed, 80, 600, "%.0f")) Set(view with { TabSpeed = speed });
        }
        if (highway)
        {
            ImGui.SameLine();
            var left = view.LeftHanded;
            if (ImGui.Checkbox("left-handed", ref left)) Set(view with { LeftHanded = left });
        }
        ImGui.SameLine();
        var lowTop = view.LowStringOnTop;
        if (ImGui.Checkbox("low string on top", ref lowTop)) Set(view with { LowStringOnTop = lowTop });
        if (highway)
        {
            ImGui.SameLine();
            var numbers = view.ShowFretNumbersOnNotes;
            if (ImGui.Checkbox("fret numbers", ref numbers)) Set(view with { ShowFretNumbersOnNotes = numbers });
        }
        if (view.Mode == ViewMode.TechnicalTab)
        {
            ImGui.SameLine();
            var fingers = view.ShowFingers;
            if (ImGui.Checkbox("fingers", ref fingers)) Set(view with { ShowFingers = fingers });
        }
        ImGui.SameLine();
        ImGui.TextDisabled("Space: play/pause, arrows: ±5 s, V: next view");
        if (!ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.V, false))
            Set(view with { Mode = (ViewMode)(((int)view.Mode + 1) % ModeNames.Length) });
    }

    /// <summary>Note detection (M9): on/off, strictness and the running score.</summary>
    private void DrawDetection()
    {
        var s = _settings();
        _detection.Update();
        var on = s.Detection;
        if (ImGui.Checkbox("detect notes", ref on)) _change(s with { Detection = on });
        if (!on) return;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(100);
        var strictness = (int)s.Strictness;
        if (ImGui.Combo("##strictness", ref strictness, StrictnessNames, StrictnessNames.Length))
            _change(s with { Strictness = (Fretbuzz.Analysis.Detection.Strictness)strictness });
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Lenient: accepts ~97 %% of correct notes, catches most wrong frets.\nNormal: ~95 %%, also catches more notes that weren't struck again.\nStrict: ~85-90 %%, wrong notes and missed re-strikes are nearly always caught.");
        ImGui.SameLine();
        if (!_detection.Listening)
        {
            ImGui.TextDisabled(_session.EngineRunning ? "(no chart or input)" : "(start the engine to detect notes)");
            return;
        }
        var judged = _detection.Judged;
        var percent = judged > 0 ? 100.0 * _detection.Hits / judged : 0;
        var timing = double.IsNaN(_detection.MeanTiming) ? "" : $"   timing {_detection.MeanTiming * 1000:+0;-0} ms";
        var results = _detection.Results;
        var techniques = results is { TechniquesJudged: > 0 } ? $"   techniques {results.TechniquesHit} / {results.TechniquesJudged}" : "";
        ImGui.Text($"{_detection.Hits} / {judged} notes ({percent:0}%%)   streak {_detection.Streak}{timing}{techniques}");
        ImGui.SameLine();
        if (ImGui.SmallButton("reset")) _detection.ResetScore();
        ImGui.SameLine();
        if (_detection.RecordingTake)
        {
            if (ImGui.SmallButton("stop take")) _detection.StopTake();
            ImGui.SameLine();
            ImGui.TextColored(new Vector4(1, 0.35f, 0.3f, 1), "recording");
        }
        else if (ImGui.SmallButton("record take")) _detection.StartTake();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Records your DI with the chart alignment, to tune detection on real playing (Takes folder).");
        if (_detection.RecordingTake is false && _detection.LastTake is { } take)
        {
            ImGui.SameLine();
            ImGui.TextDisabled($"saved {Path.GetFileName(take)}");
        }
        ImGui.SameLine();
        ImGui.TextDisabled($"(input {s.TunerInput + 1}, as in the tuner)");
    }

    /// <summary>The Play tab isn't showing: stop listening.</summary>
    public void Hide() => _detection.Hide();

    private void Toggle()
    {
        if (_session.Clock is not { } clock) return;
        if (clock.IsPlaying) clock.Pause(); else clock.Play();
    }

    /// <summary>Reopens the song the Play tab had last time.</summary>
    private void Restore()
    {
        if (_restoring is { IsCompleted: true } done)
        {
            var (song, error) = done.Result;
            _restoring = null;
            if (song is not null && _session.Song is null)
            {
                var track = song.Tracks.FindIndex(t => t.Name == _settings().PlayTrack);
                _session.Open(_restoringEntry!, song, track);
            }
            _restoreError = error is null ? null : $"Couldn't load the last song: {error}";
        }
        if (_session.Song is not null || _restoring is not null || _restoreError is not null) return;
        var key = _settings().PlaySong;
        if (key.Length == 0) return;
        var entry = _songs.Songs.FirstOrDefault(e => e.Key == key);
        if (entry is null) return; // the library may still be scanning
        _restoringEntry = entry;
        _restoring = _songs.Load(entry);
    }

    public void Dispose()
    {
        _detection.Dispose();
        _highway.Dispose();
        _tab.Dispose();
        _target.Dispose();
        _tabTarget.Dispose();
    }
}
