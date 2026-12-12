using RiffRind.Music.Keyboard;

namespace RiffRind.Charts.Keyboard.Hands;

internal sealed partial class KeyFingeringPlanner
{
    // The twelve rules of Parncutt, Sloboda, Clarke, Raekallio and Desain (1997), in their points [R]
    // (docs/keyboard-hands.md, section 1).

    /// <summary>Per semitone past the comfortable span.</summary>
    private const double Stretch = 2;
    /// <summary>Per semitone under or over the relaxed span: with the thumb, and between two fingers.</summary>
    private const double SpanWithThumb = 1, SpanOfFingers = 2;
    /// <summary>A change of the hand's position over three notes: a full one (the thumb passes between two notes
    /// further apart than the outer fingers span) and a half one; and per semitone it is past the comfortable span.</summary>
    private const double FullChange = 2, HalfChange = 1, ChangeSize = 1;
    /// <summary>Finger 4 or 5 used; 3, 4 and 5 in a row in any order; 3 followed by 4; 3 on white beside 4 on black.</summary>
    private const double Weak = 1, ThreeFourFive = 1, ThreeToFour = 1, FourOnBlack = 1;
    /// <summary>The little finger used: the paper's point for it halved (Jacobs 2001 takes it off altogether: the
    /// little finger is short, not weak [S]). [EST]</summary>
    private const double WeakLittle = 0.5;
    /// <summary>The thumb on a black key, and more with a white key before or after it (the paper's 2 points made 3:
    /// with 2, F major's second octave ends with the thumb on B flat [EST]); the little finger on a black key with a
    /// white one before or after.</summary>
    private const double ThumbOnBlack = 1, ThumbOnBlackBesideWhite = 3, FiveOnBlackBesideWhite = 2;
    /// <summary>The thumb passing under a finger or a finger over it on one level; from a white key to the thumb on a black one.</summary>
    private const double PassLevel = 1, PassToBlackThumb = 3;

    // What the paper leaves out (it fingers one legato line): notes struck together and held, repeated notes, rests,
    // written fingers, a hand's size. [EST] (docs/keyboard-hands.md, section 4.)

    /// <summary>Any pass of the thumb under a finger or of a finger over it, on top of the paper's points: the paper
    /// fingers fragments, and by its points alone a long scale passes at every semitone; methods finger scales with
    /// as few passes as will do (the left hand goes up C major 5-4-3-2-1-3-2-1-4-3-2-1).</summary>
    private const double AnyPass = 2;
    /// <summary>Two fingers down at once further apart or closer than they go, and per semitone past it: nearly
    /// never (a chord a hand can't take is taken anyway, rolled).</summary>
    private const double Unplayable = 15, UnplayablePer = 3;
    /// <summary>One note to the next with fingers that don't span it: the hand moves. And per semitone past the span.</summary>
    private const double Shift = 16, ShiftPer = 0.5;
    /// <summary>One finger from a key to another one: in a line (the paper doesn't allow it at all: dearer than any
    /// pass of the thumb), and among chords (the hand moves as it is); per semitone.</summary>
    private const double SameFingerInLine = 14, SameFingerOfChords = 1.5, SameFingerPer = 0.5;
    /// <summary>How much the way from one moment to the next counts where one of them is a chord, and where both are:
    /// a chord is fingered by its own shape first, the hand is lifted and set down for it.</summary>
    private const double ToOrFromChord = 0.5, ChordToChord = 0.03;
    /// <summary>A key struck again: quicker than <see cref="QuickRepeat"/> with the same finger, slower with another one.</summary>
    private const double RepeatSame = 1.5, RepeatChange = 1, QuickRepeat = 0.18;
    /// <summary>A finger leaving a key it is written to hold on: with the pedal up, and with the pedal holding the note.</summary>
    private const double BreakHold = 6, BreakHoldPedalled = 0.5;
    /// <summary>Finger 4 among notes struck together.</summary>
    private const double FourInChord = 0.5;
    /// <summary>A finger other than the one its figure usually takes (<see cref="Figures"/>).</summary>
    private const double Unlike = 0.75;
    /// <summary>How much of a move's difficulty is left with time between two notes: all of it up to
    /// <see cref="Bound"/> seconds from letting go to striking, down to <see cref="Loose"/> from <see cref="Free"/> on.</summary>
    private const double Bound = 0.08, Free = 0.7, Loose = 0.3;

    /// <summary>Two fingers down at once on keys <paramref name="d"/> apart outward: what holding both costs.</summary>
    private double Together(int f, int g, int d)
    {
        var span = _reach.Between(f, g);
        if (!span.Practical(d)) return Unplayable + UnplayablePer * Math.Max(span.MinPrac - d, d - span.MaxPrac);
        var thumb = f == 1 || g == 1;
        return Stretch * Math.Max(0, Math.Max(span.MinComf - d, d - span.MaxComf))
            + (thumb ? SpanWithThumb : SpanOfFingers) * Math.Max(0, Math.Max(span.MinRel - d, d - span.MaxRel));
    }

    /// <summary>
    /// From a note on <paramref name="from"/> with finger <paramref name="f"/> to the next on <paramref name="to"/>
    /// with <paramref name="g"/>: rules 1 to 3 and 8 to 12 for the pair, with what isn't in the paper (the same key,
    /// the same finger, a leap). <paramref name="tight"/>: how bound the two are (1: legato); <paramref name="since"/>:
    /// seconds from one to the other; <paramref name="line"/>: both are single notes.
    /// </summary>
    private double Step(int f, int from, int g, int to, double tight, double since, bool line)
    {
        if (from == to) return f == g ? (since < QuickRepeat ? RepeatSame : 0) : since < QuickRepeat ? 0 : RepeatChange;
        var d = KeyReach.Outward(from, to, _right);
        if (f == g) return tight * ((line ? SameFingerInLine : SameFingerOfChords) + SameFingerPer * Math.Abs(d));
        var span = _reach.Between(f, g);
        var thumb = f == 1 || g == 1;
        double cost;
        if (!span.Practical(d))
        {
            cost = Shift + ShiftPer * Math.Max(span.MinPrac - d, d - span.MaxPrac);
        }
        else
        {
            cost = Stretch * Math.Max(0, Math.Max(span.MinComf - d, d - span.MaxComf))
                + (thumb ? SpanWithThumb : SpanOfFingers) * Math.Max(0, Math.Max(span.MinRel - d, d - span.MaxRel));
        }

        cost *= tight;
        bool fromBlack = KeyLayout.IsBlack(from), toBlack = KeyLayout.IsBlack(to);
        if (f == 3 && g == 4) cost += ThreeToFour;
        if ((f == 3 && g == 4 && !fromBlack && toBlack) || (f == 4 && g == 3 && fromBlack && !toBlack)) cost += FourOnBlack;
        // A pass: the fingers' order is against the keys'.
        if (thumb && (g > f) != (d > 0) && span.Practical(d))
        {
            var (thumbBlack, fingerBlack) = f == 1 ? (fromBlack, toBlack) : (toBlack, fromBlack);
            cost += AnyPass + (thumbBlack && !fingerBlack ? PassToBlackThumb : thumbBlack == fingerBlack ? PassLevel : 0);
        }
        if (g == 1 && toBlack && !fromBlack || f == 1 && fromBlack && !toBlack) cost += ThumbOnBlackBesideWhite;
        if (g == 5 && toBlack && !fromBlack || f == 5 && fromBlack && !toBlack) cost += FiveOnBlackBesideWhite;
        return cost;
    }

    /// <summary>Rules 4, 5 and 7 over three single notes in a row.</summary>
    private double Three(int f1, int k1, int f2, int k2, int f3, int k3)
    {
        var cost = 0.0;
        if (f1 != f2 && f2 != f3 && f1 != f3 && f1 >= 3 && f2 >= 3 && f3 >= 3) cost += ThreeFourFive;
        if (k1 == k3 && f1 == f3) return cost;
        var d = KeyReach.Outward(k1, k3, _right);
        var span = f1 == f3 ? default : _reach.Between(f1, f3);
        var size = Math.Max(0, Math.Max(span.MinComf - d, d - span.MaxComf));
        if (size <= 0) return cost;
        var full = f2 == 1 && (k2 - k1) * (k3 - k2) > 0 && !span.Practical(d);
        return cost + (full ? FullChange : HalfChange) + ChangeSize * size;
    }

    /// <summary>What a finger on a key costs by itself (rules 6 and 10).</summary>
    private static double Alone(int finger, int key, bool chord) =>
        (finger == 4 ? Weak : finger == 5 ? WeakLittle : 0) + (finger == 1 && KeyLayout.IsBlack(key) ? ThumbOnBlack : 0) + (chord && finger == 4 ? FourInChord : 0);
}
