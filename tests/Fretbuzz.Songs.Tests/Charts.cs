namespace Fretbuzz.Songs.Tests;

/// <summary>Small Rocksmith XML arrangements written for the tests.</summary>
internal static class Charts
{
    /// <summary>
    /// Drop D lead, capo 0, 120 BPM in 4/4 (beats every 0.5 s, 3 bars), two phrases. Level 0 has one note per phrase;
    /// level 1 adds a bend, a slide, a chord with per-string techniques and a hand shape. Phrase "riff" tops out at
    /// level 0, so the full chart takes riff from level 0 and "solo" from level 1.
    /// </summary>
    public const string DropDLead = """
        <?xml version="1.0" encoding="utf-8"?>
        <song version="7">
          <title>Test Song</title>
          <arrangement>Lead</arrangement>
          <songLength>6.000</songLength>
          <tuning string0="-2" string1="0" string2="0" string3="0" string4="0" string5="0" />
          <capo>0</capo>
          <artistName>Test Artist</artistName>
          <albumName>Test Album</albumName>
          <albumYear>2026</albumYear>
          <centOffset>0</centOffset>
          <arrangementProperties represent="1" bonusArr="0" pathLead="1" pathRhythm="0" pathBass="0" />
          <tonebase>Clean</tonebase>
          <tonea>Clean</tonea>
          <toneb>Dist</toneb>
          <phrases count="2">
            <phrase disparity="0" ignore="0" maxDifficulty="0" name="riff" solo="0" />
            <phrase disparity="0" ignore="0" maxDifficulty="1" name="solo" solo="1" />
          </phrases>
          <phraseIterations count="2">
            <phraseIteration time="0.000" phraseId="0" />
            <phraseIteration time="2.000" phraseId="1" />
          </phraseIterations>
          <chordTemplates count="2">
            <chordTemplate chordName="D5" displayName="D5" finger0="1" finger1="1" finger2="-1" finger3="-1" finger4="-1" finger5="-1" fret0="0" fret1="0" fret2="-1" fret3="-1" fret4="-1" fret5="-1" />
            <chordTemplate chordName="A" displayName="A-arp" finger0="-1" finger1="-1" finger2="1" finger3="2" finger4="3" finger5="-1" fret0="-1" fret1="0" fret2="2" fret3="2" fret4="2" fret5="0" />
          </chordTemplates>
          <ebeats count="12">
            <ebeat time="0.000" measure="1" /><ebeat time="0.500" measure="-1" /><ebeat time="1.000" measure="-1" /><ebeat time="1.500" measure="-1" />
            <ebeat time="2.000" measure="2" /><ebeat time="2.500" measure="-1" /><ebeat time="3.000" measure="-1" /><ebeat time="3.500" measure="-1" />
            <ebeat time="4.000" measure="3" /><ebeat time="4.500" measure="-1" /><ebeat time="5.000" measure="-1" /><ebeat time="5.500" measure="-1" />
          </ebeats>
          <sections count="2">
            <section name="intro" number="1" startTime="0.000" />
            <section name="solo" number="1" startTime="2.000" />
          </sections>
          <tones count="1">
            <tone time="2.000" id="1" name="Dist" />
          </tones>
          <levels count="2">
            <level difficulty="0">
              <notes count="2">
                <note time="0.500" string="0" fret="0" sustain="0.000" palmMute="1" />
                <note time="2.500" string="3" fret="7" sustain="0.250" />
              </notes>
              <chords count="0" />
              <anchors count="1"><anchor time="0.000" fret="1" width="4" /></anchors>
              <handShapes count="0" />
            </level>
            <level difficulty="1">
              <notes count="4">
                <note time="0.500" string="0" fret="0" sustain="0.000" palmMute="1" />
                <note time="0.750" string="0" fret="3" sustain="0.000" hammerOn="1" />
                <note time="2.500" string="3" fret="7" sustain="0.500" bend="2" vibrato="80">
                  <bendValues count="2"><bendValue time="2.600" step="1" /><bendValue time="2.800" step="2" /></bendValues>
                </note>
                <note time="3.000" string="4" fret="5" sustain="0.250" slideTo="7" leftHand="1" />
              </notes>
              <chords count="1">
                <chord time="4.000" chordId="0" strum="down" palmMute="0">
                  <chordNote time="4.000" string="0" fret="0" sustain="0.500" />
                  <chordNote time="4.000" string="1" fret="0" sustain="0.500" harmonic="1" />
                </chord>
              </chords>
              <anchors count="2"><anchor time="2.000" fret="5" width="4" /><anchor time="4.000" fret="1" width="4" /></anchors>
              <handShapes count="1"><handShape chordId="0" startTime="4.000" endTime="4.500" /></handShapes>
            </level>
          </levels>
        </song>
        """;
}
