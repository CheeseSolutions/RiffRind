namespace RiffRind.Ui;

/// <summary>
/// The icons of the UI, in the order of their cells in the atlas (<see cref="IconAtlas"/>). They are Lucide's
/// (third_party/lucide, ISC): a name here is the file's name there, PascalCase for kebab-case (Trash2 is
/// trash-2.svg). After adding one: scripts/icons.sh draws the atlas again.
/// </summary>
/// <summary>The tools of a list of things the user owns (<see cref="Gui.ListTools"/>).</summary>
[Flags]
public enum ListTool { None = 0, Add = 1, Copy = 2, Edit = 4, Up = 8, Down = 16, Delete = 32, Star = 64 }

public enum Icon
{
    None,
    Play, Pause, Square, SkipBack, Repeat, BookOpen, GraduationCap, SlidersVertical,
    Gauge, User, Users, Plug, Settings, Power, Search, Plus,
    Minus, X, Check, ChevronLeft, ChevronRight, ChevronDown, ChevronUp, ArrowLeft,
    ArrowRight, Trash2, Pencil, Copy, Save, Undo2, Redo2, Folder,
    FolderOpen, Download, Upload, RefreshCw, Music, Guitar, Piano, KeyboardMusic,
    Mic, Headphones, Speaker, Volume2, VolumeX, AudioWaveform, AudioLines, Monitor,
    Palette, Eye, CircleDot, Info, TriangleAlert, CircleHelp, Clock, List,
    Library, Star, Heart, Lock, Ellipsis, GripVertical, Zap, Hand,
    Timer, Image,
}

/// <summary>
/// The picture all icons are in (assets/ui/icons.png, drawn by scripts/icons.sh): a grid of square cells, one icon
/// each in the order of <see cref="Icon"/>, white on black: the red channel is the shape.
/// </summary>
public static class IconAtlas
{
    /// <summary>The file's name, in the folder <c>assets/ui</c> next to the app.</summary>
    public const string File = "icons.png";
    public const int Columns = 10;
    /// <summary>A cell's side in the file, and the margin around the icon in it (pixels): the margin keeps neighbours apart when the picture is drawn small.</summary>
    public const int Cell = 96, Margin = 6;

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "assets", "ui", File);

    /// <summary>The app's logo in colour (assets/ui/logo.png, drawn by scripts/logo.sh from the master icon): the main menu's and the window's.</summary>
    public static string LogoPath => Path.Combine(AppContext.BaseDirectory, "assets", "ui", "logo.png");

    /// <summary>How many rows the picture has for all of <see cref="Icon"/>.</summary>
    /// (Worked out once: <see cref="CellOf"/> is called for every icon drawn, and a frame must not allocate.)
    public static int Rows { get; } = (Enum.GetValues<Icon>().Length - 1 + Columns - 1) / Columns;

    /// <summary>The part of the picture <paramref name="icon"/> is in (0..1 from its top left), without the margin.</summary>
    public static Render.RectF CellOf(Icon icon)
    {
        var index = (int)icon - 1;
        float w = Columns * Cell, h = Rows * Cell;
        return new Render.RectF((index % Columns * Cell + Margin) / w, (index / Columns * Cell + Margin) / h, (Cell - 2 * Margin) / w, (Cell - 2 * Margin) / h);
    }
}
