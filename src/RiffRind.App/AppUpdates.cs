using CheeseSolutions.Updater;
using RiffRind.AppCore;

namespace RiffRind.App;

/// <summary>
/// The suite updater (CheeseSolutions.Updater; CheeseHub docs/standards/updater.md) for RiffRind's own UI, which draws
/// the banner itself (<see cref="Screens.UpdateStrip"/>, What's new: <see cref="Screens.WhatsNewScreen"/>); it behaves
/// as the suite's Avalonia banner does. Only a copy that Velopack installed updates itself (the AppImage, the Windows
/// install); a .deb, .rpm or tar.gz says that a new version is out; a development build does nothing.
/// <c>RIFFRIND_UPDATE_SOURCE</c> (a folder or URL with vpk's output) replaces GitHub, to try an update first.
/// One thread (the UI's): the checks and the download run in the background and are taken up in <see cref="Tick"/>.
/// </summary>
internal sealed class AppUpdates
{
    public static UpdaterOptions Options { get; } = new(CheeseApp.Name, CheeseApp.Repository, CheeseApp.Version);

    private readonly SettingsStore _settings;
    private readonly UpdateFlow _flow;
    private volatile bool _saveAsked;
    private volatile int _progress;
    private Task<AvailableUpdate?>? _checking;
    private bool _checkAsked;
    private Task? _downloading;
    private bool _restartAfterDownload;

    public AppUpdates(SettingsStore settings, IUpdateService? service = null)
    {
        _settings = settings;
        var state = settings.Machine.Updates.Bind(() => _saveAsked = true); // (the flow saves from any thread)
        _flow = new UpdateFlow(service ?? CheeseUpdates.Create(Options, state.NightlyBuilds), state, CheeseApp.Version);
    }

    /// <summary>RIFFRIND_CANNED_UPDATE: "&lt;version&gt;" or "&lt;version&gt;;notice".</summary>
    public static IUpdateService Canned(string spec)
    {
        var parts = spec.Split(';', StringSplitOptions.TrimEntries);
        var mode = parts.Length > 1 && parts[1] == "notice" ? UpdateMode.NoticeOnly : UpdateMode.InApp;
        return new CannedUpdateService(mode, new AvailableUpdate(parts[0], "### Fixed\n- A canned update (RIFFRIND_CANNED_UPDATE).", null));
    }

    public string CurrentVersion => _flow.CurrentVersion;
    public UpdateMode Mode => _flow.Service.Mode;
    public bool CanCheck => _flow.CanCheck;
    public bool InApp => Mode == UpdateMode.InApp;

    /// <summary>The offered update: the strip shows while this is set.</summary>
    public AvailableUpdate? Available { get; private set; }
    public bool Downloading => _downloading is not null;
    /// <summary>0–100 while <see cref="Downloading"/>.</summary>
    public int Progress => _progress;
    public bool Checking => _checking is not null;
    /// <summary>Downloaded and handed to Velopack, which installs it once the app quits.</summary>
    public bool ReadyOnExit { get; private set; }
    /// <summary>The answer to "Check now", and what went wrong with a download or an install: for the settings and a toast.</summary>
    public string? LastNote { get; private set; }
    /// <summary>Set when there is something new to say (<see cref="LastNote"/>): the shell shows it once and clears it.</summary>
    public bool NoteIsNew { get; set; }

    /// <summary>Check when the app starts (R19: can be turned off).</summary>
    public bool CheckOnStart
    {
        get => _flow.State.CheckForUpdates;
        set
        {
            if (value == _flow.State.CheckForUpdates) return;
            _flow.State.CheckForUpdates = value;
            _flow.State.Save();
        }
    }

    /// <summary>Installed copies can follow the nightly builds; the choice takes effect at the next start.</summary>
    public bool CanChooseNightlies => InApp;

    /// <summary>Untouched, it follows the install (a nightly stays on nightlies).</summary>
    public bool NightlyBuilds
    {
        get => _flow.State.NightlyBuilds ?? Versions.IsNightlyVersion(CurrentVersion);
        set
        {
            if (value == NightlyBuilds && _flow.State.NightlyBuilds is not null) return;
            _flow.State.NightlyBuilds = value;
            _flow.State.Save();
        }
    }

    /// <summary>The first start of a new version: its notes (Markdown), once.</summary>
    public (string Version, string Notes)? TakeWhatsNew() => _flow.TakeWhatsNew();

    /// <summary>The check at start: quiet whatever happens (a failure waits for the next start or "Check now").</summary>
    public void CheckOnStartup()
    {
        if (!CanCheck || _checking is not null) return;
        _checkAsked = false;
        _checking = Task.Run(async () =>
        {
            try { return await _flow.CheckOnStartAsync().ConfigureAwait(false); }
            catch (Exception) { return null; } // Velopack's own errors too
        });
    }

    /// <summary>"Check now" in the settings: offers a skipped version too, and says how it went.</summary>
    public void CheckNow()
    {
        if (!CanCheck || _checking is not null) return;
        _checkAsked = true;
        _checking = Task.Run(() => _flow.CheckNowAsync());
    }

    /// <summary>Download now, install once RiffRind quits (the gentle default).</summary>
    public void WhenIQuit() => StartDownload(restart: false);

    /// <summary>Download, then install and start again.</summary>
    public void RestartNow() => StartDownload(restart: true);

    public void Skip()
    {
        if (Available is not { } update || Downloading) return;
        _flow.Skip(update);
        Available = null;
    }

    /// <summary>"Later": the strip goes until the next start.</summary>
    public void Dismiss()
    {
        if (!Downloading) Available = null;
    }

    public static string ReleasePage(string version) => Options.ReleasePage(version);

    private void StartDownload(bool restart)
    {
        if (Available is not { } update || Downloading || !InApp) return;
        _restartAfterDownload = restart;
        _progress = 0;
        _downloading = Task.Run(() => _flow.DownloadAsync(update, p => _progress = p));
    }

    /// <summary>Every frame, on the UI thread: takes up finished checks and downloads, and saves the state.</summary>
    public void Tick()
    {
        if (_saveAsked)
        {
            _saveAsked = false;
            _settings.UpdatesChanged();
        }
        if (_checking is { IsCompleted: true } checking)
        {
            _checking = null;
            TookCheck(checking);
        }
        if (_downloading is { IsCompleted: true } downloading)
        {
            _downloading = null;
            TookDownload(downloading);
        }
    }

    private void TookCheck(Task<AvailableUpdate?> checking)
    {
        var asked = _checkAsked;
        if (checking.IsCompletedSuccessfully)
        {
            if (checking.Result is { } update)
            {
                if (!ReadyOnExit) Available = update;
                if (asked) Say($"{CheeseApp.Name} {update.Version} is available.");
            }
            else if (asked)
            {
                Say($"{CheeseApp.Name} {CurrentVersion} is up to date.");
            }
        }
        else if (asked)
        {
            Say($"Could not check for updates: {checking.Exception?.GetBaseException().Message ?? "cancelled"}");
        }
    }

    private void TookDownload(Task downloading)
    {
        if (!downloading.IsCompletedSuccessfully || Available is not { } update)
        {
            Say($"Could not download the update: {downloading.Exception?.GetBaseException().Message ?? "cancelled"}");
            return;
        }
        if (_restartAfterDownload)
        {
            _settings.Flush(); // nothing changed is lost; the audio stops with the process
            try
            {
                _flow.Service.ApplyAndRestart(update); // doesn't return when it works
            }
            catch (Exception e)
            {
                Say($"Could not install the update: {e.Message}");
            }
            return;
        }
        try
        {
            _flow.Service.ApplyOnExit(update);
            ReadyOnExit = true;
            Available = null;
            Say($"{CheeseApp.Name} {update.Version} installs when you quit {CheeseApp.Name}.");
        }
        catch (Exception e)
        {
            Say($"Could not install the update: {e.Message}");
        }
    }

    private void Say(string note)
    {
        LastNote = note;
        NoteIsNew = true;
    }
}
