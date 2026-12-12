namespace RiffRind.Ui;

/// <summary>
/// The text of a text field and how it is edited: a caret, a selection (from <see cref="Anchor"/> to
/// <see cref="Cursor"/>), moves by character and word, and undo. The one model of editing a line: the field
/// (<see cref="Gui.TextField"/>) only maps keys and the pointer onto it. A fixed buffer edited in place, so typing
/// doesn't allocate (the undo steps are allocated once, when first needed).
/// </summary>
public sealed class TextBuffer(int capacity = 128)
{
    /// <summary>How many steps back Undo goes.</summary>
    public const int UndoSteps = 32;

    /// <summary>What an edit was, to undo a run of typing or erasing as one step.</summary>
    private enum Edit { Other, Typing, Erasing }

    private struct Snapshot
    {
        public char[]? Chars;
        public int Length, Cursor, Anchor;
    }

    private readonly char[] _chars = new char[capacity];
    // The states before each edit, oldest first; while steps are undone, [_count] holds the newest state to redo to.
    private Snapshot[]? _history;
    private int _count, _at;
    private Edit _last;
    private Snapshot _origin;

    public int Length { get; private set; }
    /// <summary>Where typing goes: an index between characters, 0 to <see cref="Length"/>.</summary>
    public int Cursor { get; private set; }
    /// <summary>The selection's other end; equal to <see cref="Cursor"/> when nothing is selected.</summary>
    public int Anchor { get; private set; }
    public int Capacity => _chars.Length;
    public ReadOnlySpan<char> Span => _chars.AsSpan(0, Length);

    public bool HasSelection => Anchor != Cursor;
    public int SelectionStart => Math.Min(Anchor, Cursor);
    public int SelectionEnd => Math.Max(Anchor, Cursor);
    public ReadOnlySpan<char> Selected => _chars.AsSpan(SelectionStart, SelectionEnd - SelectionStart);

    public TextBuffer(string text, int capacity = 128) : this(Math.Max(capacity, text.Length)) => Set(text);

    /// <summary>Replaces the text from outside (not an edit: nothing to undo afterwards). The caret goes to the end.</summary>
    public void Set(ReadOnlySpan<char> text)
    {
        Length = Math.Min(text.Length, _chars.Length);
        text[..Length].CopyTo(_chars);
        Cursor = Anchor = Length;
        _count = _at = 0;
        _last = Edit.Other;
    }

    // ---- The caret and the selection -----------------------------------------------------------------------------

    /// <summary>Puts the caret at <paramref name="index"/>; with <paramref name="select"/> the selection reaches from where it started to there.</summary>
    public void MoveTo(int index, bool select = false)
    {
        Cursor = Whole(Math.Clamp(index, 0, Length), -1);
        if (!select) Anchor = Cursor;
        _last = Edit.Other;
    }

    /// <summary>
    /// Moves the caret one character or one word (<paramref name="word"/>) to the left (<paramref name="direction"/>
    /// −1) or right (+1). Without <paramref name="select"/>, a selection collapses to its end on that side.
    /// </summary>
    public void Move(int direction, bool word = false, bool select = false)
    {
        if (!select && HasSelection && !word) MoveTo(direction < 0 ? SelectionStart : SelectionEnd);
        else MoveTo(Next(Cursor, direction, word), select);
    }

    /// <summary>Moves the caret to the start (−1) or the end (+1) of the line.</summary>
    public void MoveToEdge(int direction, bool select = false) => MoveTo(direction < 0 ? 0 : Length, select);

    public void SelectAll()
    {
        Anchor = 0;
        Cursor = Length;
        _last = Edit.Other;
    }

    /// <summary>Selects the word at <paramref name="index"/> (a double-click), or the run of other characters there.</summary>
    public void SelectWord(int index)
    {
        index = Math.Clamp(index, 0, Length);
        if (Length == 0) return;
        var at = Math.Min(index, Length - 1);
        var kind = IsWord(_chars[at]);
        int start = at, end = at + 1;
        while (start > 0 && IsWord(_chars[start - 1]) == kind) start--;
        while (end < Length && IsWord(_chars[end]) == kind) end++;
        Anchor = start;
        Cursor = end;
        _last = Edit.Other;
    }

    /// <summary>Letters and digits make words; everything else separates them.</summary>
    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || char.IsSurrogate(c) || c == '_';

    /// <summary>The index one character or word away from <paramref name="from"/>: a word move stops at the word's far edge.</summary>
    private int Next(int from, int direction, bool word)
    {
        var at = from;
        if (direction < 0)
        {
            if (at > 0) at = Whole(at - 1, -1);
            if (!word) return at;
            while (at > 0 && !IsWord(_chars[at])) at--;
            while (at > 0 && IsWord(_chars[at - 1])) at--;
            return at;
        }
        if (!word) return at < Length ? Whole(at + 1, +1) : at;
        while (at < Length && !IsWord(_chars[at])) at++;
        while (at < Length && IsWord(_chars[at])) at++;
        return at;
    }

    /// <summary>An index that doesn't split a character made of two (a surrogate pair): moved off its middle towards <paramref name="direction"/>.</summary>
    private int Whole(int index, int direction) =>
        index > 0 && index < Length && char.IsLowSurrogate(_chars[index]) && char.IsHighSurrogate(_chars[index - 1]) ? index + (direction < 0 ? -1 : 1) : index;

    // ---- Editing -------------------------------------------------------------------------------------------------

    /// <summary>Types <paramref name="c"/> at the caret, over the selection; false when the buffer is full.</summary>
    public bool Insert(char c) => Insert(new ReadOnlySpan<char>(in c));

    /// <summary>
    /// Types or pastes <paramref name="text"/> at the caret, over the selection. What doesn't fit the buffer is left
    /// out; false when nothing changed.
    /// </summary>
    public bool Insert(ReadOnlySpan<char> text) => Insert(text, text.Length == 1 || (text.Length == 2 && char.IsSurrogatePair(text[0], text[1])) ? Edit.Typing : Edit.Other);

    private bool Insert(ReadOnlySpan<char> text, Edit edit)
    {
        var room = _chars.Length - (Length - (SelectionEnd - SelectionStart));
        if (text.Length > room)
        {
            text = text[..room];
            if (text.Length > 0 && char.IsHighSurrogate(text[^1])) text = text[..^1];
        }
        if (text.IsEmpty && !HasSelection) return false;
        // (Typing over a selection is a step of its own: undo brings the selection's text back.)
        if (HasSelection) edit = Edit.Other;
        Record(edit);
        Cut(SelectionStart, SelectionEnd);
        Array.Copy(_chars, Cursor, _chars, Cursor + text.Length, Length - Cursor);
        text.CopyTo(_chars.AsSpan(Cursor));
        Length += text.Length;
        Cursor = Anchor = Cursor + text.Length;
        _last = edit;
        return true;
    }

    /// <summary>
    /// Erases the selection, or else the character or the word (<paramref name="word"/>) before the caret
    /// (<paramref name="direction"/> −1: Backspace) or after it (+1: Delete). False when there was nothing to erase.
    /// </summary>
    public bool Delete(int direction, bool word = false)
    {
        int start = SelectionStart, end = SelectionEnd;
        var edit = HasSelection || word ? Edit.Other : Edit.Erasing;
        if (!HasSelection)
        {
            var to = Next(Cursor, direction, word);
            (start, end) = (Math.Min(Cursor, to), Math.Max(Cursor, to));
        }
        if (start == end) return false;
        Record(edit);
        Cut(start, end);
        _last = edit;
        return true;
    }

    private void Cut(int start, int end)
    {
        Array.Copy(_chars, end, _chars, start, Length - end);
        Length -= end - start;
        Cursor = Anchor = start;
    }

    // ---- Undo ----------------------------------------------------------------------------------------------------

    /// <summary>Called before an edit: keeps the state to undo to, unless the edit continues a run of typing or erasing.</summary>
    private void Record(Edit edit)
    {
        if (edit != Edit.Other && edit == _last && _at == _count && _count > 0) return;
        if (_history is null)
        {
            // All at once, at the first edit: typing never allocates after it.
            _history = new Snapshot[UndoSteps + 1];
            for (var i = 0; i < _history.Length; i++) _history[i].Chars = new char[_chars.Length];
        }
        _count = _at; // an edit after undoing: what was undone can't be redone any more
        if (_count == UndoSteps)
        {
            // The oldest step is forgotten; its buffer is used again.
            var oldest = _history[0];
            Array.Copy(_history, 1, _history, 0, UndoSteps);
            _history[UndoSteps] = oldest;
            _count--;
        }
        Save(ref _history[_count++]);
        _at = _count;
    }

    private void Save(ref Snapshot to)
    {
        to.Chars ??= new char[_chars.Length];
        Span.CopyTo(to.Chars);
        (to.Length, to.Cursor, to.Anchor) = (Length, Cursor, Anchor);
    }

    private void Restore(in Snapshot from)
    {
        from.Chars.AsSpan(0, from.Length).CopyTo(_chars);
        (Length, Cursor, Anchor) = (from.Length, from.Cursor, from.Anchor);
        _last = Edit.Other;
    }

    /// <summary>Takes the last edit back; false when there is none.</summary>
    public bool Undo()
    {
        if (_history is null || _at == 0) return false;
        if (_at == _count) Save(ref _history[_count]);
        Restore(_history[--_at]);
        return true;
    }

    /// <summary>Does the edit again that <see cref="Undo"/> took back; false when there is none.</summary>
    public bool Redo()
    {
        if (_history is null || _at >= _count) return false;
        Restore(_history[++_at]);
        return true;
    }

    /// <summary>Remembers the text as it is, for <see cref="Revert"/> (a field does when its editing starts).</summary>
    public void Keep() => Save(ref _origin);

    /// <summary>Back to the text of the last <see cref="Keep"/> (Escape), as an edit that can be undone; false when it is the same.</summary>
    public bool Revert()
    {
        if (_origin.Chars is null || Span.SequenceEqual(_origin.Chars.AsSpan(0, _origin.Length))) return false;
        Record(Edit.Other);
        _origin.Chars.AsSpan(0, _origin.Length).CopyTo(_chars);
        Length = Cursor = Anchor = _origin.Length;
        _last = Edit.Other;
        return true;
    }

    public override string ToString() => new(_chars, 0, Length);
}
