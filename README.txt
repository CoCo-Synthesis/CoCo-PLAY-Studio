CoCo PLAY Studio
================

Extract the ZIP and double-click CoCoPlayStudio.exe. The program uses the
.NET Framework and media codecs included in standard Windows 10 and 11.
Windows N editions need the Windows Media Feature Pack for audio decoding.
No Python, FFmpeg, internet access, or installer is required.

Converting a clip
-----------------
1. Open a WAV or MP3. Drag the mint handles on the waveform, or type the
   start and end in seconds. Hear source auditions the selected audio.
   A gold playhead and highlight track the played portion of the waveform.
   Adjust the Source slider while listening. It starts at 100% and goes
   down to mute. Conversion reads the audio file at its recorded level.
2. Set High-speed POKE to match the clock your BASIC program uses. Click
   Convert selection to generate numbered Extended Color BASIC PLAY statements.
3. Drag a dial up or right to increase its value. For one-step changes,
   hover and scroll, or focus the dial and use the arrow keys. Double-click
   the dial (or press Home) to reset it.
4. Preview PLAY synthesizes the current listing. The High-speed POKE
   checkbox simulates POKE 65497,0 when on and POKE 65496,0 when off.
   Changing the clock updates converted audio and restarts an active PLAY
   preview. Choose Copy BASIC or Save .BAS to export the listing as plain
   ASCII text. Run it at the same clock speed you used for conversion.

Existing PLAY listings
----------------------
Open a plain-text .BAS file containing literal PLAY strings, one statement
per line. The importer accepts the output from ConvertWav2Play.py as well
as this application. It understands letter notes, accidentals, numeric
notes, O, V, T, L and P. It does not execute arbitrary BASIC programs.

Old converter output often depends on timing set by the calling program.
Select "Use T255 L255 as the initial timing" if that is how you ran it.
Unchecked, playback starts with the ordinary BASIC defaults. Explicit T
and L settings in a listing override the initial settings.

Conversion and preview
----------------------
The converter estimates pitch between FFT bins, checks for fundamentals
below strong harmonics, and uses a wider window where it can resolve low
notes without blurring rapid pitch changes. It maps pitches to the closest
note in cents using the same ROM frequency model as the preview. The
available range is roughly 65 to 1,933 Hz at 1x and 131 to 3,866 Hz at 2x.
The app reports source ticks outside the target range.

WAV uses the first channel. MP3 mixes channels. The silence gate is 0.02 RMS
and volume is relative to the loudest frame. Each complete analysis frame
represents about 1/60 s. A partial last frame is omitted. A single PLAY
voice can follow one pitch per frame.

Consecutive frames with the same note and volume are held together.
The listing begins with T255L255. For multi-tick notes and rests, the
exporter switches to T1 and sets lengths to encode their durations.
At 100% tempo, each detected frame takes
one NTSC tick. Tempo changes are encoded in the listing, including pauses.
Faster settings can skip frames to fit the 60 Hz clock. Transpose moves in
semitones. The dial stops at the largest shift that keeps every note
between O1 C and O5 B. A selection that uses both endpoints locks the
dial at zero. The listing header shows the actual output pitch range.
Volume scales the original dynamics. Turning volume to zero exports pauses.
Adjustments always start from the original conversion.

The preview reads the generated listing, uses the ROM delay tables, and
approximates the stepped DAC waveform. Hardware pitch depends on CPU
speed. Interpreter overhead and analog output can also change the result.
The clock setting remaps converted audio. With imported BASIC it changes
the preview clock while preserving the pitches in the listing. Exported
listings contain PLAY statements, so set the clock in your calling program.
Listings use CRLF line endings and fit within 245 characters per line.
A long recording can exceed the target CoCo's available BASIC memory.

Source
------
The source folder contains the C# port and a build.cmd that invokes the
Windows .NET Framework compiler. Double-click build.cmd to rebuild
CoCoPlayStudio.exe beside this readme.

PLAY reference: Tandy, Getting Started with Extended Color BASIC, ch. 24.
Timing / DAC: Extended BASIC Unravelled II, Appendix B, $9B2B-$9C60.

