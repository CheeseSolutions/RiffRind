namespace Fretbuzz.Ui;

/// <summary>The text of a text field: a fixed buffer the field edits in place, so typing doesn't allocate.</summary>
public sealed class TextBuffer(int capacity = 128)
{
    private readonly char[] _chars = new char[capacity];

    public int Length { get; private set; }
    public int Cursor { get; internal set; }
    public int Capacity => _chars.Length;
    public ReadOnlySpan<char> Span => _chars.AsSpan(0, Length);

    public TextBuffer(string text, int capacity = 128) : this(Math.Max(capacity, text.Length)) => Set(text);

    public void Set(ReadOnlySpan<char> text)
    {
        Length = Math.Min(text.Length, _chars.Length);
        text[..Length].CopyTo(_chars);
        Cursor = Length;
    }

    /// <summary>Inserts at the cursor; false when the buffer is full.</summary>
    public bool Insert(char c)
    {
        if (Length == _chars.Length) return false;
        Array.Copy(_chars, Cursor, _chars, Cursor + 1, Length - Cursor);
        _chars[Cursor++] = c;
        Length++;
        return true;
    }

    /// <summary>Removes the character before the cursor (Backspace) or at it (Delete).</summary>
    public bool Remove(bool before)
    {
        var at = before ? Cursor - 1 : Cursor;
        if (at < 0 || at >= Length) return false;
        Array.Copy(_chars, at + 1, _chars, at, Length - at - 1);
        Length--;
        Cursor = at;
        return true;
    }

    public override string ToString() => new(_chars, 0, Length);
}
