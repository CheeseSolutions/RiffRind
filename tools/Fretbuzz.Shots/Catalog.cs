using Fretbuzz.Game;
using Fretbuzz.Views;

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
            foreach (var toward in new[] { false, true })
                foreach (var left in new[] { false, true })
                    foreach (var lowTop in new[] { false, true })
                        facing.Add(new Shot(scene, d with { Facing = toward ? NeckFacing.Toward : NeckFacing.Away, LeftHanded = left, LowStringOnTop = lowTop }));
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
            foreach (var hands in new[] { true, false })
                foreach (var press in new[] { true, false })
                    pinch.Add(new Shot(scene, d with { Hands = hands, Press = press }, Crop: Close));
        foreach (var scene in new[] { "barre", "tap" })
            foreach (var hands in new[] { true, false })
                pinch.Add(new Shot(scene, d with { Hands = hands, Facing = NeckFacing.Toward }, Crop: Close));
        groups.Add(new("pinch", "4. Pinch-in", "A fretted string is pressed to the board behind its wire: at the fingertip with ghost hands, mid-fret without. Harmonics and dead notes must not pinch; open strings neither. Close-ups.", pinch));

        var strings = new List<Shot>();
        foreach (var scene in new[] { "bend", "prebend", "vibrato" })
            foreach (var bends in new[] { true, false })
                foreach (var ringing in new[] { true, false })
                    strings.Add(new Shot(scene, d with { Bends = bends, Ringing = ringing }));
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
        return groups;
    }
}
