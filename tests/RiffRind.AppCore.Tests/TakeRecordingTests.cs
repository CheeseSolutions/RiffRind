namespace RiffRind.AppCore.Tests;

public sealed class TakeRecordingTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "riffrind-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly EngineSession _session;
    private readonly TakeRecording _recording;
    private string Folder => Path.Combine(_paths.ConfigDirectory, "takes");

    public TakeRecordingTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { OutputDevice = "out", RecordFolder = Folder });
        _settings.AddGear("cable", 0);
        _session = new EngineSession(_engine, _settings);
        _recording = new TakeRecording(_session, _settings);
    }

    [Fact]
    public void A_take_needs_the_audio()
    {
        Assert.False(_recording.Start());
        Assert.False(_recording.IsRecording);
        Assert.Equal(ProblemKind.AudioOff, _recording.Problem?.Kind);
    }

    [Fact]
    public void A_take_writes_its_files_and_ends_with_the_audio()
    {
        _session.Start();
        _session.Update();
        Assert.True(_recording.Start());
        Assert.True(_recording.IsRecording);
        Assert.Null(_recording.Problem);

        _session.Stop();
        _session.Update();
        _recording.Update();
        Assert.False(_recording.IsRecording);
        var last = Assert.IsType<RiffRind.Analysis.Recording.TakeResult>(_recording.Last);
        Assert.Equal(2, last.Files.Count); // the dry guitar and the processed sound
        Assert.All(last.Files, f => Assert.True(File.Exists(f)));
    }

    public void Dispose()
    {
        _recording.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
