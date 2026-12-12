using RiffRind.Charts.Keyboard.Hands;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Tests;

/// <summary>The keyboard's fingering plan against what every piano method teaches (docs/keyboard-hands.md, section 4).</summary>
public sealed class KeyFingeringTests
{
    /// <summary>A legato line of eighth notes at 120 BPM.</summary>
    private static PartNote[] Line(params int[] keys) => [.. keys.Select((k, i) => new PartNote(i * 0.25, 0.25) { Pitch = k, Attack = k })];
    /// <summary>Chords of a beat each: every array is struck together.</summary>
    private static PartNote[] Chords(params int[][] chords) =>
        [.. chords.SelectMany((c, i) => c.Order().Select(k => new PartNote(i * 0.5, 0.5) { Pitch = k, Attack = k, Traits = NoteTraits.InChord }))];
    private static KeyHand[] All(PartNote[] sounds, KeyHand hand) => [.. sounds.Select(_ => hand)];
    private static string Fingers(PartNote[] sounds, KeyHand hand, HandSize? size = null) =>
        string.Concat(KeyFingering.Plan(sounds, All(sounds, hand), size: size).Fingers.Select(f => (char)('0' + f)));

    private static int[] Scale(int from, int[] steps, int octaves)
    {
        var keys = new List<int> { from };
        for (var o = 0; o < octaves; o++) foreach (var step in steps) keys.Add(keys[^1] + step);
        return [.. keys];
    }
    private static readonly int[] Major = [2, 2, 1, 2, 2, 2, 1];
    private static readonly int[] HarmonicMinor = [2, 1, 2, 2, 1, 3, 1];

    [Fact]
    public void A_scale_from_a_black_key_starts_on_a_long_finger_and_keeps_the_thumb_on_white_keys()
    {
        // B flat major: methods teach 2-1-2-3-1-2-3-4 (some 4-1-2-3-1-2-3-4): the thumb on C and F.
        var keys = Scale(58, Major, 2);
        var fingers = Fingers(Line(keys), KeyHand.Right);
        for (var i = 0; i < keys.Length; i++)
            if (fingers[i] == '1') Assert.False(Music.Keyboard.KeyLayout.IsBlack(keys[i]), $"the thumb on a black key at {i} in {fingers}");
        Assert.DoesNotContain("11", fingers);
        Assert.NotEqual('1', fingers[0]);
    }

    [Fact]
    public void No_finger_plays_two_different_keys_in_a_row_in_a_legato_line()
    {
        foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
        {
            for (var from = 48; from < 60; from++)
            {
                foreach (var steps in new[] { Major, HarmonicMinor })
                {
                    var fingers = Fingers(Line([.. Scale(from, steps, 2), .. Scale(from, steps, 2).Reverse().Skip(1)]), hand);
                    for (var i = 1; i < fingers.Length; i++) Assert.True(fingers[i] != fingers[i - 1], $"{hand} from {from}: {fingers}");
                    Assert.DoesNotContain('0', fingers);
                }
            }
        }
    }

    [Theory]
    [InlineData(60, "123123412312345")] // C
    [InlineData(62, "123123412312345")] // D
    [InlineData(64, "123123412312345")] // E
    [InlineData(55, "123123412312345")] // G
    [InlineData(57, "123123412312345")] // A
    public void The_right_hand_goes_up_a_major_scale_with_the_thumb_under_after_three_and_four(int from, string fingers) =>
        Assert.Equal(fingers, Fingers(Line(Scale(from, Major, 2)), KeyHand.Right));

    [Fact]
    public void And_comes_down_it_with_the_fingers_over_the_thumb() =>
        Assert.Equal("543213214321321", Fingers(Line([.. Scale(60, Major, 2).Reverse()]), KeyHand.Right));

    [Fact]
    public void Long_scales_the_paper_fingers_otherwise_than_methods_still_pass_cleanly()
    {
        // Methods teach the left hand 5-4-3-2-1-3-2-1-4-3-2-1-3-2-1 up C major (the thumb on G and C) and the mirror
        // coming down. The paper's points put the passes where the fingers cross a semitone instead, and so more of
        // them (docs/keyboard-hands.md, section 7: the taught scale fingerings as a habit are not built). What holds:
        // every pass is the thumb's, no finger plays twice in a row, and the hand never leaps.
        foreach (var (keys, hand) in new[] { (Scale(48, Major, 2), KeyHand.Left), ([.. Scale(48, Major, 2).Reverse()], KeyHand.Left), (Scale(57, HarmonicMinor, 2), KeyHand.Right), (Scale(64, HarmonicMinor, 2), KeyHand.Right) })
        {
            var fingers = Fingers(Line(keys), hand);
            for (var i = 1; i < keys.Length; i++)
            {
                var outward = Music.Keyboard.KeyReach.Outward(keys[i - 1], keys[i], hand == KeyHand.Right);
                Assert.True(Music.Keyboard.KeyReach.Of().Between(fingers[i - 1] - '0', fingers[i] - '0').Practical(outward), $"{hand}: {fingers} at {i}");
                if ((fingers[i] > fingers[i - 1]) != (outward > 0)) Assert.Contains('1', new[] { fingers[i], fingers[i - 1] });
            }
        }
        Assert.Equal("432132143214321", Fingers(Line(Scale(48, Major, 2)), KeyHand.Left));
    }

    [Fact]
    public void In_f_major_the_thumb_keeps_off_the_black_key() =>
        Assert.Equal("123412312341234", Fingers(Line(Scale(65, Major, 2)), KeyHand.Right));

    [Fact]
    public void Five_notes_side_by_side_take_a_finger_each()
    {
        Assert.Equal("123454321", Fingers(Line(60, 62, 64, 65, 67, 65, 64, 62, 60), KeyHand.Right));
        Assert.Equal("543212345", Fingers(Line(48, 50, 52, 53, 55, 53, 52, 50, 48), KeyHand.Left));
    }

    [Fact]
    public void Triads_and_their_inversions_are_fingered_as_taught()
    {
        // Root position 1-3-5, first inversion 1-2-5, second inversion 1-3-5; an octave is thumb and little finger.
        Assert.Equal("135125135", Fingers(Chords([60, 64, 67], [64, 67, 72], [67, 72, 76]), KeyHand.Right));
        Assert.Equal("531531521", Fingers(Chords([48, 52, 55], [52, 55, 60], [55, 60, 64]), KeyHand.Left));
        Assert.Equal("15", Fingers(Chords([60, 72]), KeyHand.Right));
        Assert.Equal("51", Fingers(Chords([36, 48]), KeyHand.Left));
    }

    [Fact]
    public void A_broken_chord_over_two_octaves_passes_the_thumb()
    {
        var up = Fingers(Line(60, 64, 67, 72, 76, 79, 84), KeyHand.Right);
        Assert.Equal("1231235", up);
    }

    [Fact]
    public void A_held_note_keeps_its_finger_and_the_others_play_around_it()
    {
        // The thumb holds C for two beats while E, F, G are played above it: not with the thumb.
        PartNote[] sounds = [new(0, 2) { Pitch = 60, Attack = 60 }, new(0.5, 0.5) { Pitch = 64, Attack = 64 }, new(1, 0.5) { Pitch = 65, Attack = 65 }, new(1.5, 0.5) { Pitch = 67, Attack = 67 }];
        var fingers = KeyFingering.Plan(sounds, All(sounds, KeyHand.Right)).Fingers;
        Assert.Equal(1, fingers[0]);
        Assert.DoesNotContain((byte)1, fingers.Skip(1));
        Assert.Equal(3, fingers.Skip(1).Distinct().Count());
    }

    [Fact]
    public void Written_fingers_win_and_the_plan_fingers_around_them()
    {
        var sounds = Line(60, 62, 64, 65, 67);
        var fingers = KeyFingering.Plan(sounds, All(sounds, KeyHand.Right), [0, 0, 1, 0, 0]).Fingers;
        Assert.Equal(1, fingers[2]);
        Assert.All(fingers, f => Assert.InRange(f, 1, 5));
        Assert.True(fingers[3] > 1 && fingers[4] > fingers[3]);
    }

    [Fact]
    public void A_tied_note_keeps_its_finger_and_a_note_without_a_key_gets_none()
    {
        PartNote[] sounds = [new(0, 0.5) { Pitch = 60, Attack = 60 }, new(0.5, 0.5) { Pitch = 60, Attack = 60, TiedFrom = 0 }, new(1, 0.5) { Traits = NoteTraits.Dead }];
        var plan = KeyFingering.Plan(sounds);
        Assert.Equal(plan.Fingers[0], plan.Fingers[1]);
        Assert.Equal(plan.Hands[0], plan.Hands[1]);
        Assert.Equal((KeyHand.None, 0), (plan.Hands[2], plan.Fingers[2]));
    }

    [Fact]
    public void A_part_without_hands_is_divided_a_bass_under_a_melody()
    {
        // An octave bass on the beat under a melody two octaves up.
        var sounds = new List<PartNote>();
        int[] melody = [72, 74, 76, 77, 79, 77, 76, 74];
        for (var i = 0; i < melody.Length; i++)
        {
            if (i % 2 == 0) sounds.Add(new PartNote(i * 0.5, 1) { Pitch = 36 + i, Attack = 36 + i });
            if (i % 2 == 0) sounds.Add(new PartNote(i * 0.5, 1) { Pitch = 48 + i, Attack = 48 + i });
            sounds.Add(new PartNote(i * 0.5, 0.5) { Pitch = melody[i], Attack = melody[i] });
        }
        var plan = KeyFingering.Plan([.. sounds]);
        for (var i = 0; i < sounds.Count; i++) Assert.Equal(sounds[i].Pitch < 60 ? KeyHand.Left : KeyHand.Right, plan.Hands[i]);
        Assert.All(plan.Fingers, f => Assert.InRange(f, 1, 5));
    }

    [Fact]
    public void A_line_stays_in_one_hand_and_a_wide_chord_takes_both()
    {
        var line = KeyFingering.Plan(Line(64, 60, 67, 59, 72, 62, 65, 57));
        Assert.Single(line.Hands.Distinct());
        var chord = KeyFingering.Plan(Chords([36, 43, 48, 64, 67, 72, 76]));
        Assert.Equal([KeyHand.Left, KeyHand.Left, KeyHand.Left, KeyHand.Right, KeyHand.Right, KeyHand.Right, KeyHand.Right], chord.Hands);
    }

    [Fact]
    public void A_small_hand_does_not_take_a_tenth_at_once()
    {
        // C to E a tenth up, struck together, hand unwritten: a large hand may take it, a small one divides it.
        var tenth = Chords([48, 64]);
        Assert.Equal(2, KeyFingering.Plan(tenth, size: HandSize.Small).Hands.Distinct().Count());
    }

    private static KeyHandMotion Motion(PartNote[] sounds, KeyHand hand) => new(sounds, KeyFingering.Plan(sounds, All(sounds, hand)));

    [Fact]
    public void A_pressing_finger_is_on_its_own_key_all_through_its_note()
    {
        var keys = Scale(60, Major, 2);
        var sounds = Line(keys);
        var plan = KeyFingering.Plan(sounds, All(sounds, KeyHand.Right));
        var motion = new KeyHandMotion(sounds, plan);
        var pose = new KeyHandPose();
        for (var i = 0; i < sounds.Length; i++)
        {
            motion.At(sounds[i].Time, KeyHand.Right, ref pose);
            ref var finger = ref pose[plan.Fingers[i] - 1];
            Assert.Equal(keys[i], finger.Key);
            Assert.Equal(1, finger.Press, 3);
            Assert.Equal(0, finger.Lift, 3);
            Assert.Equal(Music.Keyboard.KeyLayout.Along(keys[i]) * Music.Keyboard.KeyLayout.WhiteMm, finger.Along, 2);
            Assert.Equal(1, pose.Presence);
        }
    }

    [Fact]
    public void Fingers_move_without_leaps_and_never_two_on_one_key_pressed()
    {
        var sounds = Line([.. Scale(60, Major, 2), .. Scale(60, Major, 2).Reverse().Skip(1)]);
        var motion = Motion(sounds, KeyHand.Right);
        KeyHandPose pose = default, before = default;
        for (var t = -2.0; t < sounds[^1].End + 3; t += 0.005)
        {
            motion.At(t, KeyHand.Right, ref pose);
            for (var f = 0; f < 5; f++)
            {
                if (t > -2) Assert.True(Math.Abs(pose[f].Along - before[f].Along) < 12, $"finger {f + 1} leaps at {t:0.000}");
                for (var g = f + 1; g < 5; g++)
                    Assert.False(pose[f].Press > 0.5f && pose[g].Press > 0.5f && pose[f].Key == pose[g].Key, $"two fingers on a key at {t:0.000}");
            }
            before = pose;
        }
        motion.At(sounds[^1].End + 10, KeyHand.Right, ref pose);
        Assert.Equal(0, pose.Presence);
    }

    [Fact]
    public void The_thumb_is_at_its_key_under_the_hand_before_it_plays()
    {
        // C major up: the thumb plays F after the middle finger's E. A moment before, it is already near F.
        var sounds = Line(Scale(60, Major, 1));
        var motion = Motion(sounds, KeyHand.Right);
        var pose = new KeyHandPose();
        motion.At(sounds[3].Time - 0.04, KeyHand.Right, ref pose);
        var f = (float)(Music.Keyboard.KeyLayout.Along(65) * Music.Keyboard.KeyLayout.WhiteMm);
        Assert.InRange(pose.Thumb.Along, f - 6, f + 6);
        Assert.True(pose.Middle.Press > 0.5f);
    }

    [Fact]
    public void A_hand_with_nothing_to_play_is_not_there_and_nothing_allocates()
    {
        var sounds = Line(Scale(60, Major, 2));
        var motion = Motion(sounds, KeyHand.Right);
        Assert.True(motion.Plays(KeyHand.Right));
        Assert.False(motion.Plays(KeyHand.Left));
        var pose = new KeyHandPose();
        motion.At(1, KeyHand.Right, ref pose);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var t = 0.0; t < 4; t += 0.01) { motion.At(t, KeyHand.Right, ref pose); motion.At(t, KeyHand.Left, ref pose); }
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void The_demo_is_fingered_throughout()
    {
        var song = Keyboard.KeyboardDemo.Build();
        var chart = ChartFactory.Make(song, song.Parts[0]);
        var hands = Keyboard.KeyHands.Of(chart);
        Assert.Same(hands, Keyboard.KeyHands.Of(chart));
        Assert.All(hands.Fingering.Fingers, f => Assert.InRange(f, 1, 5));
        var notes = ((KeyboardPart)song.Parts[0]).Sorted();
        for (var i = 0; i < notes.Length; i++) if (notes[i].Hand != KeyHand.None) Assert.Equal(notes[i].Hand, hands.Fingering.Hands[i]);
    }

    [Fact]
    public void A_note_with_no_length_is_let_go_soon_however_late_its_finger_plays_again()
    {
        // A guitar's line played on keys has notes without a length. The left hand plays, then only the right for a
        // minute, on the same keys (reported with the Little Fugue: the left hand stayed down on its keys).
        var sounds = new List<PartNote>();
        int[] line = [55, 62, 58, 57, 55, 58, 57, 55];
        for (var i = 0; i < 8; i++) sounds.Add(new PartNote(i * 0.5, 0) { Pitch = line[i], Attack = line[i] });
        for (var i = 0; i < 120; i++) sounds.Add(new PartNote(4 + i * 0.5, 0) { Pitch = line[i % 8], Attack = line[i % 8] });
        sounds.Add(new PartNote(70, 0) { Pitch = 55, Attack = 55 });
        KeyHand[] hands = [.. sounds.Select((_, i) => i < 8 || i == sounds.Count - 1 ? KeyHand.Left : KeyHand.Right)];
        var motion = new KeyHandMotion([.. sounds], KeyFingering.Plan([.. sounds], hands));
        var pose = new KeyHandPose();
        motion.At(5.0, KeyHand.Left, ref pose);
        for (var d = 0; d < 5; d++) Assert.Equal(0, pose[d].Press);
        // And it is out of the other hand's way.
        motion.At(7.0, KeyHand.Left, ref pose);
        Assert.Equal(0, pose.Presence);
        motion.At(7.0, KeyHand.Right, ref pose);
        Assert.Equal(1, pose.Presence);
    }

    [Fact]
    public void A_line_in_one_register_does_not_change_hands_at_a_leap()
    {
        // The fugue's subject an octave under middle C, a leap of an octave in it.
        var plan = KeyFingering.Plan(Line(55, 62, 58, 57, 55, 58, 57, 55, 54, 57, 50, 62, 60, 58, 57, 55));
        Assert.Single(plan.Hands.Distinct());
    }

    [Fact]
    public void Hands_that_play_in_one_place_are_stacked_the_visiting_one_on_top()
    {
        // Für Elise's bar before the theme returns: the left hand comes up from the bass and both alternate on D#5 and E5.
        var sounds = new List<PartNote>();
        var hands = new List<KeyHand>();
        void Add(double time, int key, KeyHand hand) { sounds.Add(new PartNote(time, 0.2) { Pitch = key, Attack = key }); hands.Add(hand); }
        for (var i = 0; i < 4; i++) { Add(i * 0.5, 45 + i, KeyHand.Left); Add(i * 0.5 + 0.25, 76, KeyHand.Right); }
        for (var i = 0; i < 4; i++) { Add(3 + i * 0.5, 75 + i % 2, KeyHand.Left); Add(3.25 + i * 0.5, 75 + i % 2, KeyHand.Right); }
        for (var i = 0; i < 4; i++) { Add(6 + i * 0.5, 45 + i, KeyHand.Left); Add(6.25 + i * 0.5, 76, KeyHand.Right); }
        var motion = new KeyHandMotion([.. sounds], KeyFingering.Plan([.. sounds], [.. hands]));
        KeyHandPose left = default, right = default;
        motion.At(0.6, KeyHand.Left, ref left);
        motion.At(0.6, KeyHand.Right, ref right);
        Assert.Equal(0, left.Over);
        Assert.Equal(0, right.Over);
        motion.At(4.1, KeyHand.Left, ref left);
        motion.At(4.1, KeyHand.Right, ref right);
        Assert.Equal(1, left.Over, 2);
        Assert.Equal(-1, right.Over, 2);
        // The upper hand plays further in on its keys than the lower one.
        Assert.True(left.Index.Depth > right.Index.Depth);
    }
}
