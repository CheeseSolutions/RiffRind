namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The fourth pass: what comes more than once is fingered the same way each time.</summary>
public static partial class FingeringPlanner
{
    /// <summary>
    /// How the part's figures are fingered most often along a first path. A figure is <see cref="FigureEvents"/>
    /// events in a row, close in time, on the same strings and frets; a single note is in up to as many figures as
    /// that (as their first note, their second, ...), and has a usual finger in each. Players finger what repeats
    /// alike; costs that look at one move vary it by what happened to come before. (Shapes struck together aren't
    /// leaned on: measured, the way a shape is most often fingered along a first path is as often the wrong one, and
    /// the chord book already gives chords one way. They are part of the figures around them.)
    /// </summary>
    private sealed class Figured(long[][] keys, Dictionary<long, sbyte> usual)
    {
        /// <summary>What <paramref name="hold"/> costs for fingering event <paramref name="n"/> otherwise than its
        /// figures usually are: <see cref="Unlike"/> when all of them have it otherwise, the share when some do.</summary>
        public float Unlikeness(int n, Hold hold, Event e)
        {
            if (keys[n].Length == 0) return 0;
            var finger = hold.FingerOf(e.Struck[0]);
            int known = 0, other = 0;
            foreach (var key in keys[n])
            {
                if (usual.TryGetValue(key, out var most))
                {
                    known++;
                    if (most != finger) other++;
                }
            }

            return known == 0 ? 0 : Unlike * other / known;
        }
    }

    private sealed partial class Planning
    {
        /// <summary>The part's figures as <paramref name="path"/> fingers them, or null when nothing comes twice.</summary>
        public Figured? Figures(int[] path)
        {
            // An event's own key: its struck notes' strings and frets.
            var own = new long[_events.Count];
            for (var n = 0; n < _events.Count; n++)
            {
                long key = 17;
                foreach (var i in _events[n].Struck) key = key * 1000003 + notes[i].String * 64 + notes[i].Fret + 1;
                own[n] = key;
            }
            // Every run of events close to each other is a figure; a single note's keys are the figures it is in,
            // each with its place in it.
            var keys = new List<long>[_events.Count];
            for (var n = 0; n < _events.Count; n++) keys[n] = [];
            for (var start = 0; start + FigureEvents <= _events.Count; start++)
            {
                long figure = 31;
                var whole = true;
                for (var k = 0; k < FigureEvents && whole; k++)
                {
                    whole = k == 0 || _events[start + k].Time - _events[start + k - 1].Time <= FigureGap;
                    figure = figure * 1000003 + own[start + k];
                }
                // (One note struck again and again is no figure: it says nothing about the hand, which is wherever the
                // music around it has it. Hurricane's intro, one note under the index, took the middle finger a later
                // passage has on that note.)
                var one = true;
                for (var k = 1; k < FigureEvents && one; k++) one = own[start + k] == own[start];
                if (!whole || one) continue;
                for (var k = 0; k < FigureEvents; k++)
                    if (_events[start + k] is { Fixed: false, Struck.Length: 1 }) keys[start + k].Add(figure * FigureEvents + k);
            }
            var ways = new Dictionary<long, int[]>();
            for (var n = 0; n < _events.Count; n++)
            {
                foreach (var key in keys[n])
                {
                    if (!ways.TryGetValue(key, out var seen)) ways[key] = seen = new int[Fingers + 1];
                    seen[Math.Max(0, (int)_events[n].Holds[path[n]].FingerOf(_events[n].Struck[0]))]++;
                }
            }

            var usual = new Dictionary<long, sbyte>();
            foreach (var (key, seen) in ways)
                if (seen.Sum() >= 2 && seen.Count(c => c > 0) >= 2) usual[key] = (sbyte)Array.IndexOf(seen, seen.Max());
            return usual.Count == 0 ? null : new Figured([.. keys.Select(k => k.ToArray())], usual);
        }
    }
}
