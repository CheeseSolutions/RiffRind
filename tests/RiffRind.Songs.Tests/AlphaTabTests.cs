using RiffRind.Formats.GuitarPro;
using RiffRind.Music;
using RiffRind.Songs.Guitar;

namespace RiffRind.Songs.Tests;

public sealed class AlphaTabTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-gp").FullName;

    /// <summary>
    /// 120 BPM, 4/4, drop D. Bar 1 (Intro): palm-muted D, F, hammer-on to G. Bars 2–3 (Riff) repeat once: a bend tied
    /// into the next beat, a slide, then two chords. Bar 4 slows to 60 BPM: a whole note with vibrato. Plus a bass.
    /// </summary>
    private const string Tex = """
        \title "Tex Song" \artist "Tex Artist" \album "Tex Album" \tempo 120
        .
        \track "Lead"
        \staff {tabs}
        \tuning (E4 B3 G3 D3 A2 D2)
        \section "Intro"
        :4 0.6{pm} 3.6{h} 5.6 r |
        \ro \section "Riff" :4 7.4{b (0 4 4)} -.4 5.3{sl} 7.3 |
        \rc 2 :2 (0.6 0.5 2.4) (0.6 0.5 2.4) |
        \tempo 60 :1 12.1{v}
        \track "Bass"
        \staff {tabs}
        \tuning (G2 D2 A1 E1)
        \instrument 33
        :1 0.4 | 5.4 | 0.4 | 3.3
        """;

    private Song ImportTex()
    {
        var path = Path.Combine(_dir, "song.atex");
        File.WriteAllText(path, Tex);
        var warnings = new List<string>();
        var song = AlphaTabImporter.Import(path, warnings);
        Assert.Empty(warnings);
        return song;
    }

    private static void AssertTexSong(Song song)
    {
        Assert.Equal(("Tex Song", "Tex Artist", "Tex Album"), (song.Info.Title, song.Info.Artist, song.Info.Album));
        Assert.Equal(24, song.Beats.Count); // 5 bars at 120 (the riff twice) + 1 bar at 60
        Assert.Equal([1, 2, 3, 4, 5, 6], song.Beats.Where(b => b.IsDownbeat).Select(b => b.Measure));
        Assert.Equal(10, song.Beats.Single(b => b.Measure == 6).Time, 6);
        Assert.Equal([(0.0, 120.0), (10.0, 60.0)], song.Tempos.Select(t => (Math.Round(t.Time, 6), t.Bpm)));
        Assert.Equal(14, song.Info.Length, 6);
        Assert.Equal(["Intro", "Riff", "Riff"], song.Sections.Select(s => s.Name));
        Assert.Equal([0.0, 2.0, 6.0], song.Sections.Select(s => Math.Round(s.Start, 6)));

        Assert.Equal(2, song.Parts.Count);
        var lead = song.GuitarParts()[0];
        Assert.Equal(("Lead", Instrument.Guitar), (lead.Name, lead.Instrument));
        Assert.Equal([38, 45, 50, 55, 59, 64], lead.Tuning);
        Assert.Equal(22, lead.Notes.Count);
        Assert.True(lead.Notes[0].Has(Technique.PalmMute));
        Assert.True(lead.Notes[2].Has(Technique.HammerOn));

        var bend = lead.Notes[3];
        Assert.Equal((2.0, 2, 7), (Math.Round(bend.Time, 6), bend.String, bend.Fret));
        Assert.Equal(1.0, bend.Sustain, 6); // tied into the next beat
        // (One long note: it links into nothing, so the next note on its string is struck and fingered as its own.)
        Assert.False(bend.Has(Technique.LinkNext));
        Assert.All(lead.PitchNotes(), n => Assert.Equal(-1, n.TiedFrom));
        Assert.Equal(2, bend.MaxBend);      // a full step
        Assert.Equal((0.0, 2.0), (bend.Bend![0].Semitones, bend.Bend[^1].Semitones));
        Assert.Equal(7, lead.Notes[4].SlideTo);

        Assert.Equal([4.0, 5.0, 8.0, 9.0], lead.Chords.Select(c => Math.Round(c.Time, 6)));
        Assert.Single(lead.Shapes);
        Assert.Equal([0, 0, 2, -1, -1, -1], lead.Shapes[0].Frets);
        Assert.Equal(3, lead.Notes.Count(n => n.Chord == 2));

        var last = lead.Notes[^1];
        Assert.Equal((10.0, 5, 12), (Math.Round(last.Time, 6), last.String, last.Fret));
        Assert.True(last.Has(Technique.Vibrato));
        Assert.Equal(4.0, last.Sustain, 6);
        Assert.Equal(76, lead.Pitch(last));

        var bass = song.GuitarParts()[1];
        Assert.Equal((Instrument.Bass, PartRole.Bass), (bass.Instrument, bass.Role));
        Assert.Equal([28, 33, 38, 43], bass.Tuning);
        Assert.Equal(6, bass.Notes.Count); // the repeat plays the bass bars twice too
        Assert.Equal((10.0, 1, 3), (Math.Round(bass.Notes[^1].Time, 6), bass.Notes[^1].String, bass.Notes[^1].Fret));
    }

    [Fact]
    public void AlphaTex_imports_with_repeats_ties_and_tempo_changes() => AssertTexSong(ImportTex());

    [Fact]
    public void A_capo_makes_frets_absolute_and_pitches_as_they_sound()
    {
        const string tex = """
            \\title "Capo" \\tempo 120
            .
            \\track "Lead"
            \\staff {tabs}
            \\tuning (E4 B3 G3 D3 A2 E2)
            \\capo 2
            :4 0.6 3.6 0.1 r
            """;
        var score = AlphaTabImporter.Alone(() => AlphaTab.Importer.ScoreLoader.LoadAlphaTex(tex, new AlphaTab.Settings()));
        var sounding = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(b => !b.IsRest).Select(b => (int)b.Notes[0].RealValue).ToArray();
        Assert.Equal([42, 45, 66], sounding); // open E2, G2 and open E4, each a capo higher

        var path = Path.Combine(_dir, "capo.atex");
        File.WriteAllText(path, tex);
        var part = AlphaTabImporter.Import(path, []).GuitarParts().Single();
        Assert.Equal(2, part.Capo);
        Assert.Equal([2, 5, 2], part.Notes.Select(n => n.Fret)); // counted from the nut: the capo's fret is the open string
        Assert.Equal(sounding, part.Notes.Select(n => part.Pitch(n)));
    }

    [Fact]
    public void Guitar_pro_7_files_import_the_same()
    {
        var bytes = AlphaTabImporter.Alone(() =>
        {
            var settings = new AlphaTab.Settings();
            var score = AlphaTab.Importer.ScoreLoader.LoadAlphaTex(Tex, settings);
            var exported = new AlphaTab.Exporter.Gp7Exporter().Export(score, settings);
            return exported.Buffer.Raw.AsSpan((int)exported.ByteOffset, (int)exported.Length).ToArray();
        });
        var path = Path.Combine(_dir, "song.gp");
        File.WriteAllBytes(path, bytes);
        var song = AlphaTabImporter.Import(path, []);
        Assert.Equal("guitarpro", song.Info.Format);
        AssertTexSong(song);
    }

    [Fact]
    public void A_piano_score_imports_as_a_keyboard_part_with_hands_fingers_and_pedal()
    {
        var path = Path.Combine(_dir, "piano.musicxml");
        File.WriteAllText(path, """
            <?xml version="1.0" encoding="UTF-8"?>
            <score-partwise version="3.1">
              <work><work-title>Two hands</work-title></work>
              <part-list><score-part id="P1"><part-name>Piano</part-name><midi-instrument id="P1-I1"><midi-channel>1</midi-channel><midi-program>1</midi-program></midi-instrument></score-part></part-list>
              <part id="P1">
                <measure number="1">
                  <attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>
                    <clef number="1"><sign>G</sign><line>2</line></clef><clef number="2"><sign>F</sign><line>4</line></clef></attributes>
                  <direction placement="below"><direction-type><pedal type="start" line="yes"/></direction-type><staff>2</staff></direction>
                  <note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type><staff>1</staff><notations><technical><fingering>1</fingering></technical></notations></note>
                  <note><pitch><step>D</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type><staff>1</staff><notations><technical><fingering>2</fingering></technical></notations></note>
                  <note><pitch><step>E</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type><staff>1</staff><notations><technical><fingering>3</fingering></technical></notations></note>
                  <note><pitch><step>F</step><alter>1</alter><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type><staff>1</staff><notations><technical><fingering>5</fingering></technical></notations></note>
                  <backup><duration>4</duration></backup>
                  <note><pitch><step>C</step><octave>3</octave></pitch><duration>2</duration><voice>5</voice><type>half</type><staff>2</staff><notations><technical><fingering>5</fingering></technical></notations></note>
                  <note><chord/><pitch><step>G</step><octave>3</octave></pitch><duration>2</duration><voice>5</voice><type>half</type><staff>2</staff><notations><technical><fingering>1</fingering></technical></notations></note>
                  <direction placement="below"><direction-type><pedal type="stop" line="yes"/></direction-type><staff>2</staff></direction>
                  <note><pitch><step>E</step><octave>3</octave></pitch><duration>2</duration><voice>5</voice><type>half</type><staff>2</staff></note>
                </measure>
              </part>
            </score-partwise>
            """);
        var warnings = new List<string>();
        var song = AlphaTabImporter.Import(path, warnings);
        Assert.Empty(warnings);
        Assert.Empty(song.GuitarParts());
        var part = Assert.IsType<Keyboard.KeyboardPart>(Assert.Single(song.Parts));
        Assert.Equal(("Piano", PartRole.Keys), (part.Name, part.Role));
        // 120 BPM by default: a quarter is half a second. The upper staff is the right hand's, the lower the left's;
        // fingers are the score's, thumb 1 in either hand, 0 where none is written.
        Assert.Equal(
            [(0.0, 48, Keyboard.KeyHand.Left, 5), (0.0, 55, Keyboard.KeyHand.Left, 1), (0.0, 72, Keyboard.KeyHand.Right, 1), (0.5, 74, Keyboard.KeyHand.Right, 2),
             (1.0, 52, Keyboard.KeyHand.Left, 0), (1.0, 76, Keyboard.KeyHand.Right, 3), (1.5, 78, Keyboard.KeyHand.Right, 5)],
            part.Notes.Select(n => (n.Time, n.Pitch, n.Hand, n.Finger)));
        Assert.Equal([1.0, 1.0, 0.5, 0.5, 1.0, 0.5, 0.5], part.Notes.Select(n => Math.Round(n.Length, 6)));
        Assert.Equal([(0.0, 1.0)], part.Pedal.Select(p => (p.Down, p.Up)));
    }

    [Fact]
    public void MusicXml_tablature_imports()
    {
        var path = Path.Combine(_dir, "song.musicxml");
        File.WriteAllText(path, """
            <?xml version="1.0" encoding="UTF-8"?>
            <score-partwise version="3.1">
              <work><work-title>XML Song</work-title></work>
              <part-list><score-part id="P1"><part-name>Guitar</part-name></score-part></part-list>
              <part id="P1">
                <measure number="1">
                  <attributes>
                    <divisions>1</divisions>
                    <time><beats>4</beats><beat-type>4</beat-type></time>
                    <clef><sign>TAB</sign><line>5</line></clef>
                    <staff-details>
                      <staff-lines>6</staff-lines>
                      <staff-tuning line="1"><tuning-step>E</tuning-step><tuning-octave>2</tuning-octave></staff-tuning>
                      <staff-tuning line="2"><tuning-step>A</tuning-step><tuning-octave>2</tuning-octave></staff-tuning>
                      <staff-tuning line="3"><tuning-step>D</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>
                      <staff-tuning line="4"><tuning-step>G</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>
                      <staff-tuning line="5"><tuning-step>B</tuning-step><tuning-octave>3</tuning-octave></staff-tuning>
                      <staff-tuning line="6"><tuning-step>E</tuning-step><tuning-octave>4</tuning-octave></staff-tuning>
                    </staff-details>
                  </attributes>
                  <direction><sound tempo="90"/></direction>
                  <note><pitch><step>G</step><octave>2</octave></pitch><duration>1</duration><type>quarter</type>
                    <notations><technical><string>6</string><fret>3</fret></technical></notations></note>
                  <note><pitch><step>A</step><octave>2</octave></pitch><duration>1</duration><type>quarter</type>
                    <notations><technical><string>5</string><fret>0</fret></technical></notations></note>
                  <note><pitch><step>E</step><octave>4</octave></pitch><duration>2</duration><type>half</type>
                    <notations><technical><string>1</string><fret>0</fret></technical></notations></note>
                </measure>
              </part>
            </score-partwise>
            """);
        var warnings = new List<string>();
        var song = AlphaTabImporter.Import(path, warnings);
        Assert.Empty(warnings);
        Assert.Equal("XML Song", song.Info.Title); // alphaTab gives non-breaking spaces
        Assert.Equal("musicxml", song.Info.Format);
        var track = Assert.Single(song.GuitarParts());
        Assert.Equal([40, 45, 50, 55, 59, 64], track.Tuning);
        Assert.Equal([(0, 3), (1, 0), (5, 0)], track.Notes.Select(n => (n.String, n.Fret)));
        Assert.Equal([43, 45, 64], track.Notes.Select(n => track.Pitch(n)));
        Assert.Equal(2.0 / 3, track.Notes[1].Time, 6); // 90 BPM
    }

    [Fact]
    public void Unreadable_files_report_an_error()
    {
        var path = Path.Combine(_dir, "broken.gp5");
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        Assert.Throws<InvalidDataException>(() => AlphaTabImporter.Import(path, []));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}
