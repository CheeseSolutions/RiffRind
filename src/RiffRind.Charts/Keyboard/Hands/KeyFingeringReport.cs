using System.Globalization;
using RiffRind.Music;
using RiffRind.Music.Keyboard;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Keyboard.Hands;

/// <summary>
/// A keyboard fingering read by a person or measured (tools/RiffRind.Takes --keys ... --fingering): the notes with
/// their hands and fingers, how many of a part's written fingers a plan made without them gives, and what looks
/// wrong in a plan (<see cref="Lint"/>).
/// </summary>
public static class KeyFingeringReport
{
    /// <summary>How a plan agrees with fingers written by a person: of the notes that have one.</summary>
    public readonly record struct Agreement(int Notes, int Same, int LeftNotes, int LeftSame, int RightNotes, int RightSame)
    {
        public double Share => Notes == 0 ? 0 : (double)Same / Notes;
        public static Agreement operator +(Agreement a, Agreement b) =>
            new(a.Notes + b.Notes, a.Same + b.Same, a.LeftNotes + b.LeftNotes, a.LeftSame + b.LeftSame, a.RightNotes + b.RightNotes, a.RightSame + b.RightSame);
    }

    /// <summary>The plan made without the written fingers (the written hands kept) against them.</summary>
    public static Agreement Score(PartNote[] sounds, KeyHand[] hands, byte[] written, IReadOnlyList<PedalSpan>? pedal = null, HandSize? size = null)
    {
        var plan = KeyFingering.Plan(sounds, hands, null, pedal, size);
        var score = new Agreement();
        for (var i = 0; i < sounds.Length; i++)
        {
            if (written[i] == 0 || sounds[i].TiedFrom >= 0) continue;
            var same = plan.Fingers[i] == written[i] ? 1 : 0;
            score += hands[i] == KeyHand.Left ? new Agreement(1, same, 1, same, 0, 0) : new Agreement(1, same, 0, 0, 1, same);
        }
        return score;
    }

    /// <summary>A keyboard part's written hands and fingers per sound of its chart.</summary>
    public static (KeyHand[] Hands, byte[] Fingers) Written(KeyboardPart part)
    {
        var notes = part.Sorted();
        return ([.. notes.Select(n => n.Hand)], [.. notes.Select(n => (byte)Math.Clamp(n.Finger, 0, KeyFinger.Count))]);
    }

    /// <summary>One line per moment of each hand: the time, the keys and their fingers (a written finger that the
    /// plan would have chosen otherwise: both, the written one first).</summary>
    public static IEnumerable<string> Listing(PartNote[] sounds, KeyFingering plan, KeyFingering? blind = null, double from = 0, double to = double.MaxValue)
    {
        for (var i = 0; i < sounds.Length;)
        {
            var j = i;
            while (j < sounds.Length && sounds[j].Time - sounds[i].Time <= Chart.Together) j++;
            if (sounds[i].Time >= from && sounds[i].Time <= to)
            {
                string Hand(KeyHand hand)
                {
                    var notes = Enumerable.Range(i, j - i).Where(k => plan.Hands[k] == hand && HandSplit.KeyOf(sounds[k]) is not null).OrderBy(k => HandSplit.KeyOf(sounds[k])).ToArray();
                    return string.Join(" ", notes.Select(k =>
                        $"{Notes.Name(HandSplit.KeyOf(sounds[k])!.Value)}:{plan.Fingers[k]}{(blind is not null && blind.Fingers[k] != plan.Fingers[k] ? $"(plan {blind.Fingers[k]})" : "")}{(sounds[k].TiedFrom >= 0 ? "~" : "")}"));
                }
                yield return string.Create(CultureInfo.InvariantCulture, $"{sounds[i].Time,8:0.000}  L {Hand(KeyHand.Left),-34} R {Hand(KeyHand.Right)}");
            }
            i = j;
        }
    }

    /// <summary>What looks wrong in a fingering, with where: kinds and the times of each.</summary>
    public static Dictionary<string, List<double>> Lint(PartNote[] sounds, KeyFingering plan)
    {
        var found = new Dictionary<string, List<double>>
        {
            [SameFinger] = [],
            [Leap] = [],
            [Crossed] = [],
            [ThumbOnBlack] = [],
            [TwoOnOne] = [],
            [Unfingered] = [],
        };
        foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
        {
            var right = hand == KeyHand.Right;
            // The hand's notes, moment by moment.
            var moments = new List<List<int>>();
            for (var i = 0; i < sounds.Length; i++)
            {
                if (plan.Hands[i] != hand || sounds[i].TiedFrom >= 0 || HandSplit.KeyOf(sounds[i]) is null) continue;
                if (plan.Fingers[i] == 0) { found[Unfingered].Add(sounds[i].Time); continue; }
                if (moments.Count > 0 && sounds[i].Time - sounds[moments[^1][0]].Time <= Chart.Together) moments[^1].Add(i);
                else moments.Add([i]);
            }
            for (var m = 0; m < moments.Count; m++)
            {
                var now = moments[m];
                var time = sounds[now[0]].Time;
                if (now.Select(i => plan.Fingers[i]).Distinct().Count() < now.Count) found[TwoOnOne].Add(time);
                // Within a chord: fingers in the keys' order.
                for (var a = 0; a < now.Count; a++)
                {
                    for (var b = a + 1; b < now.Count; b++)
                    {
                        int ka = Key(now[a]), kb = Key(now[b]);
                        if (ka != kb && plan.Fingers[now[a]] != plan.Fingers[now[b]] && (plan.Fingers[now[b]] > plan.Fingers[now[a]]) != (KeyReach.Outward(ka, kb, right) > 0)) found[Crossed].Add(time);
                    }
                }

                if (m == 0 || now.Count != 1 || moments[m - 1].Count != 1) continue;
                int before = moments[m - 1][0], note = now[0];
                // A line: bound notes only (after a rest the hand has moved anyway).
                if (sounds[note].Time - sounds[before].End > Bound) continue;
                int f = plan.Fingers[before], g = plan.Fingers[note], from = Key(before), key = Key(note);
                if (from == key) continue;
                var outward = KeyReach.Outward(from, key, right);
                if (f == g) { found[SameFinger].Add(time); continue; }
                if (!plan.Reach.Between(f, g).Practical(outward)) found[Leap].Add(time);
                else if ((g > f) != (outward > 0) && f != KeyFinger.Thumb && g != KeyFinger.Thumb) found[Crossed].Add(time);
                if (g == KeyFinger.Thumb && KeyLayout.IsBlack(key) && !KeyLayout.IsBlack(from)) found[ThumbOnBlack].Add(time);
            }
        }
        return found;

        int Key(int i) => HandSplit.KeyOf(sounds[i])!.Value;
    }

    /// <summary>Two notes of a line are bound when the second is struck within this of the first's end (seconds).</summary>
    private const double Bound = 0.12;
    public const string SameFinger = "one finger on two keys in a row, legato", Leap = "a legato step no two fingers span", Crossed = "fingers crossed without the thumb",
        ThumbOnBlack = "the thumb onto a black key from a white one", TwoOnOne = "one finger on two keys at once", Unfingered = "a note without a finger";
}
