using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Music.Guitar;
using RiffRind.Views;
using RiffRind.Views.Guitar;

/// <summary>Which stills the catalog holds: curated groups, not every combination.</summary>
internal static class Catalog
{
    /// <summary>The strings at the hand, large: where strings, fret wires and fingertips meet.</summary>
    private static readonly Crop Close = new(0.25f, 0.42f, 0.5f, 0.5f);

    public static List<Group> Groups()
    {
        var d = new Look();
        var groups = new List<Group>();

        var baseline = new List<Shot>();
        foreach (var scene in DemoChart.Scenes) baseline.Add(new Shot(scene.Id, d));
        groups.Add(new("baseline", "1. Base settings, every passage", "The demo's passages with the base settings.", baseline));

        var facing = new List<Shot>();
        foreach (var scene in new[] { "barre", "bend" })
        {
            foreach (var toward in new[] { false, true })
            {
                foreach (var left in new[] { false, true })
                {
                    foreach (var lowTop in new[] { false, true })
                        facing.Add(new Shot(scene, d with { Facing = toward ? NeckFacing.Toward : NeckFacing.Away, LeftHanded = left, LowStringOnTop = lowTop }));
                }
            }
        }

        groups.Add(new("facing", "2. Facing x handedness x string order", "All eight combinations on a barre chord and on a bend: the hand must wrap the right edge, press from the right side, and the bend must push the right way.", facing));

        var necks = new List<Shot>();
        foreach (var toward in new[] { false, true })
        {
            var f = toward ? NeckFacing.Toward : NeckFacing.Away;
            foreach (var neck in NeckShape.Presets) necks.Add(new Shot("barre", d with { Neck = neck, Facing = f, Hands = false }, Crop: Close));
            necks.Add(new Shot("barre", d with { Neck = NeckShape.Strat with { ArchScale = 1 }, Facing = f, Hands = false }, Crop: Close));
            necks.Add(new Shot("barre", d with { Neck = NeckShape.LesPaul with { ThicknessMm = 16 }, Facing = f }, "Barre chord, thin neck (16 mm)"));
            necks.Add(new Shot("barre", d with { Neck = NeckShape.LesPaul with { ThicknessMm = 28 }, Facing = f }, "Barre chord, thick neck (28 mm)"));
        }
        groups.Add(new("necks", "3. Neck shapes", "Every preset close up without hands (strings must clear the fret wires on every curve), in both facings; then the neck's thickness, which moves the thumb.", necks));

        var pinch = new List<Shot>();
        foreach (var scene in new[] { "chord", "barre", "slide", "harmonic", "dead", "tap", "hammer", "scale" })
        {
            foreach (var hands in new[] { true, false })
            {
                foreach (var press in new[] { true, false })
                    pinch.Add(new Shot(scene, d with { Hands = hands, Press = press }, Crop: Close));
            }
        }

        foreach (var scene in new[] { "barre", "tap" })
        {
            foreach (var hands in new[] { true, false })
                pinch.Add(new Shot(scene, d with { Hands = hands, Facing = NeckFacing.Toward }, Crop: Close));
        }

        groups.Add(new("pinch", "4. Pinch-in", "A fretted string is pressed to the board behind its wire: at the fingertip with ghost hands, mid-fret without. Harmonics and dead notes must not pinch; open strings neither. Close-ups.", pinch));

        var strings = new List<Shot>();
        foreach (var scene in new[] { "bend", "prebend", "vibrato" })
        {
            foreach (var bends in new[] { true, false })
            {
                foreach (var ringing in new[] { true, false })
                    strings.Add(new Shot(scene, d with { Bends = bends, Ringing = ringing }));
            }
        }

        strings.Add(new Shot("bend", d with { Press = false }));
        strings.Add(new Shot("bend", d with { Hands = false }));
        strings.Add(new Shot("bend", d with { Hands = false, Facing = NeckFacing.Toward }));
        groups.Add(new("strings", "5. Bends and ringing", "Bent and shaking strings with the switches on and off, together with the pinch-in.", strings));

        var switches = new List<Shot>
        {
            new("scale", d), new("scale", d with { Scales = false }), new("scale", d with { Theory = false }), new("scale", d with { Numbers = false }),
            new("scale", d with { Hands = false }), new("chord", d with { Hands = false }),
            new("palm", d), new("palm", d with { Hands = false }),
            new("scale", d with { Hands = false, Ringing = false, Bends = false, Press = false, Scales = false, Theory = false, Numbers = false }, "Scale run, everything off"),
            new("barre", d with { Hands = false, Ringing = false, Bends = false, Press = false, Scales = false, Theory = false, Numbers = false }, "Barre chord, everything off"),
        };
        groups.Add(new("switches", "6. Switches", "Each switch off by itself, and everything off.", switches));

        var instruments = new List<Shot>();
        foreach (var n in new[] { 4, 5, 7, 8 })
        {
            instruments.Add(new Shot("barre", d with { Strings = n }));
            instruments.Add(new Shot("bend", d with { Strings = n, Facing = NeckFacing.Toward }));
        }
        instruments.Add(new Shot("tap", d with { Frets = 24 }));
        instruments.Add(new Shot("tap", d with { Frets = 19 }));
        instruments.Add(new Shot("chord", d with { Neck = NeckShape.Classical, Frets = 19 }));
        groups.Add(new("instruments", "7. Instruments", "Basses, seven and eight strings, more and fewer frets.", instruments));

        // Moments through a stroke or a tap (seconds of the demo), each a still.
        var picking = new List<Shot>();
        void Run(string scene, string what, params double[] times) => RunWith(d, scene, what, times);
        void RunWith(Look look, string scene, string what, params double[] times)
        {
            var still = DemoChart.SceneOf(scene).Still;
            foreach (var time in times) picking.Add(new Shot(scene, look, $"{what} at {time:0.00} s", Offset: time - still));
        }
        Run("chord", "Strum", 0.9, 0.97, 1.0, 1.03, 1.1, 1.6);
        Run("barre", "Barre label", 5.4);
        Run("palm", "Palm mute", 45.7, 45.98, 46.0, 46.05, 46.25, 46.5);
        Run("scale", "Scale run (wrist picking)", 41.0, 41.06, 41.25, 41.5, 41.75);
        Run("tap", "Tap", 37.2, 37.3, 37.4, 37.47, 37.5, 37.9, 38.0, 38.03, 38.06, 38.1, 39.95, 40.05, 40.15);
        Run("prebend", "Pre-bend", 12.5, 12.6, 12.7, 12.8, 12.9, 13.0);
        Run("bend", "Bend with helper fingers", 9.0, 9.4, 9.8);
        Run("fingers", "Fingerstyle (thumb, index, middle)", 50.6, 50.95, 51.0, 51.04, 51.2, 51.25, 51.3, 51.5, 51.75);
        RunWith(d with { PluckMarks = true }, "fingers", "Plucking fingers marked", 50.97, 51.02, 51.27, 51.45);
        RunWith(d with { Strings = 4, PluckMarks = true, Fingers = true }, "scale", "Bass: index and middle, the thumb anchored a string below", 41.0, 41.25, 41.5);
        RunWith(d with { PluckMarks = true }, "scale", "Pick strokes marked", 41.0, 41.25);
        RunWith(d with { PluckMarks = true }, "hybrid", "Hybrid picking (pick, middle, ring)", 56.0, 56.3, 56.34, 56.6);
        Run("tap", "Tapping with the middle finger (the hand holds a pick)", 37.0, 37.3);
        // What the strings ask of the hands (docs/string-forces.md).
        Run("lightbend", "A quarter tone on the G: the finger's own, the thumb behind the neck", 61.0, 62.0);
        Run("heavybend", "A minor third on the top string: fingers behind it, the thumb hooked over", 64.8, 65.3, 66.2);
        Run("doublebend", "Two strings bent together", 69.0, 70.2);
        RunWith(d with { StringSet = "9-42" }, "heavybend", "The same on a 9-42 set", 66.2);
        Run("accents", "A ghost note, an ordinary stroke, an accent: the string just before it is let go, and ringing", 72.985, 73.2, 73.485, 73.7, 73.985, 74.2);
        // The tremolo bar (docs/whammy.md): held while the pick plays, then reached for and dived.
        Run("bar", "The tremolo bar: the hand on it for a dive", 78.3, 79.0, 79.6, 80.7);
        RunWith(d with { Facing = NeckFacing.Toward }, "bar", "The same from the other side", 79.6);
        Run("barpick", "The tremolo bar held under the ring and little finger while picking", 83.2, 83.72);
        RunWith(d with { Facing = NeckFacing.Toward }, "barpick", "The same from the other side", 83.72);
        // The finger numbers without the hands: mid-fret, from the fingering plan.
        RunWith(d with { Hands = false }, "chord", "Finger numbers, no hands", 1.5);
        RunWith(d with { Hands = false }, "barre", "Finger numbers, no hands", 5.5);
        RunWith(d with { Hands = false }, "bend", "Finger numbers, no hands", 9.8);
        RunWith(d with { Hands = false }, "tap", "Finger numbers, no hands", 37.6);
        RunWith(d with { FingerNumbers = false }, "barre", "No finger numbers", 5.5);
        // (Close up: the finger cocks over its fret and falls onto the note; pulling off, it drags the string toward
        // the floor, lets it snap off on the note, follows through and comes back.)
        var hammerStill = DemoChart.SceneOf("hammer").Still;
        foreach (var time in new[] { 34.2, 34.36, 34.42, 34.46, 34.48, 34.5 })
            picking.Add(new Shot("hammer", d, $"Hammer-on at {time:0.00} s", Offset: time - hammerStill, Crop: Close));
        foreach (var time in new[] { 34.9, 34.96, 34.99, 35.0, 35.02, 35.04, 35.1, 35.2 })
            picking.Add(new Shot("hammer", d, $"Pull-off at {time:0.00} s", Offset: time - hammerStill, Crop: Close));
        groups.Add(new("hands", "8. Picking and finger labels", "Moments through a strum, palm-muted chugs, a picked run, a tap (the hand going onto the neck and back) and its pull-off, a fretting pull-off and a pre-bend: the picking hand's wrist and arm, its heel on the strings for a palm mute, the flick of a pull-off, the finger bending the string before a pre-bent note, and the finger labels.", picking));

        // The frets' spacing: the classic highway's, halfway, a real neck's.
        var frets = new List<Shot>();
        foreach (var scene in new[] { "chord", "barre", "scale", "bend", "tap", "hammer" })
        {
            foreach (var widening in new[] { 1f, 0.5f, 0f })
                frets.Add(new Shot(scene, d with { Neck = NeckShape.LesPaul with { FretWidening = widening } }, $"{DemoChart.SceneOf(scene).Name}, frets widened {widening * 100:0} %"));
        }

        frets.Add(new Shot("chord", d with { Strings = 4, Neck = NeckShape.LesPaul with { FretWidening = 0, ScaleLengthMm = 864 } }, "Bass, a real 34\" neck's frets"));
        groups.Add(new("frets", "9. Fret spacing", "The same passages with the classic highway's wide frets, halfway, and a real neck's spacing (the default, where the hand is life-size and not stretched).", frets));
        return groups;
    }
}
