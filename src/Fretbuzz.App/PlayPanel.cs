using System.Numerics;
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
    private readonly RenderTarget _target;
    private readonly HighwayView _highway;
    private Task<(Song? Song, string? Error)>? _restoring;
    private LibraryEntry? _restoringEntry;
    private string? _restoreError;
    private double? _seekOnOpen;

    public PlayPanel(GL gl, Font font, SongSession session, SongsPanel songs, Func<Settings> settings, Action<Settings> change, double? seek)
    {
        _session = session;
        _songs = songs;
        _settings = settings;
        _change = change;
        _seekOnOpen = seek;
        _target = new RenderTarget(gl, samples: 4);
        _highway = new HighwayView(gl, font);
    }

    public void Draw()
    {
        Restore();
        if (_session.Song is not { } song || _session.Clock is not { } clock)
        {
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

        // View settings.
        var view = _settings().View;
        var speed = view.NoteSpeed;
        ImGui.SetNextItemWidth(160);
        if (ImGui.SliderFloat("note speed", ref speed, 4, 20, "%.1f")) _change(_settings() with { View = view with { NoteSpeed = speed } });
        ImGui.SameLine();
        var left = view.LeftHanded;
        if (ImGui.Checkbox("left-handed", ref left)) _change(_settings() with { View = view with { LeftHanded = left } });
        ImGui.SameLine();
        var lowTop = view.LowStringOnTop;
        if (ImGui.Checkbox("low string on top", ref lowTop)) _change(_settings() with { View = view with { LowStringOnTop = lowTop } });
        ImGui.SameLine();
        var numbers = view.ShowFretNumbersOnNotes;
        if (ImGui.Checkbox("fret numbers", ref numbers)) _change(_settings() with { View = view with { ShowFretNumbersOnNotes = numbers } });
        ImGui.SameLine();
        ImGui.TextDisabled("Space: play/pause, arrows: ±5 s");
        _highway.Settings = _settings().View;

        // The view fills the rest of the tab.
        var size = ImGui.GetContentRegionAvail();
        if (size.X < 16 || size.Y < 16 || _session.Chart is not { } chart) return;
        var scale = ImGui.GetIO().DisplayFramebufferScale;
        _highway.Draw(_target, (int)(size.X * scale.X), (int)(size.Y * scale.Y), chart, _session.ChartTime);
        ImGui.Image((nint)_target.Texture, size, new Vector2(0, 1), new Vector2(1, 0));

        if (!ImGui.GetIO().WantTextInput && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            if (ImGui.IsKeyPressed(ImGuiKey.Space, false)) Toggle();
            if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) clock.Seek(Math.Max(0, _session.AudioTime - 5));
            if (ImGui.IsKeyPressed(ImGuiKey.RightArrow)) clock.Seek(_session.AudioTime + 5);
        }
    }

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
        _highway.Dispose();
        _target.Dispose();
    }
}
