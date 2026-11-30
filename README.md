# CoCo PLAY Studio

Turn a WAV or MP3 clip into numbered Extended Color BASIC `PLAY` statements for the Tandy Color Computer. Listen to the original clip, preview how the CoCo will play it, and export an ASCII `.BAS` listing for your own program.

## Video walkthrough

[![Watch the CoCo PLAY Studio walkthrough on YouTube](https://img.youtube.com/vi/GnyzlRVeRHg/hqdefault.jpg)](https://www.youtube.com/watch?v=GnyzlRVeRHg)

Watch the walkthrough to see source audio selection, PLAY conversion, pitch and tempo adjustments, and the Pac-Man chomp effect running in VCC. [Watch on YouTube](https://www.youtube.com/watch?v=GnyzlRVeRHg).

## Screenshots

Select and audition part of a WAV or MP3 clip.

![CoCo PLAY Studio previewing a selected audio range with the gold playback indicator](docs/images/source-preview.png)

Convert the selection to numbered BASIC PLAY statements and adjust transpose, tempo, or volume.

![CoCo PLAY Studio showing the generated PLAY listing and output controls](docs/images/play-conversion.png)

Paste the generated chomp listing into VCC and run it in Extended Color BASIC.

![VCC showing the generated chomp PLAY statement and successful RUN](docs/images/vcc-playback.png)

## From BASIC Pac-Man to PLAY Studio

CoCo PLAY Studio grew out of a Python script I used to imitate the arcade sounds for my BASIC Pac-Man game. I wanted the CoCo to play those effects using BASIC's own `PLAY` command. The script listened to the arcade recording in slices of about 1/60 second, picked the strongest frequency in each slice, and mapped it to a note the CoCo could play. The loudness of each slice set the volume, and quiet slices became rests. Strung together, those notes traced the changing pitch, rhythm, and volume of the effect.

The Windows app brings that approach into a waveform editor. It estimates the fundamental pitch in each slice and maps it to the closest note the CoCo can play at the selected CPU speed. You can isolate an effect or melody, compare it with the synthesized BASIC version, and adjust tempo, transpose, or volume before copying the listing into a game.

[Original Python converter](https://github.com/CoCo-Synthesis/BASIC-Pac-Man/blob/main/ConvertWav2Play.py) · [BASIC Pac-Man for the CoCo](https://github.com/CoCo-Synthesis/BASIC-Pac-Man)

## Run it on Windows

1. Download and extract [CoCoPlayStudio-Windows.zip](https://github.com/CoCo-Synthesis/CoCo-PLAY-Studio/releases/latest/download/CoCoPlayStudio-Windows.zip).
2. Double-click `CoCoPlayStudio.exe`. The app uses the .NET Framework and media codecs included with standard Windows 10 and 11. Windows N editions need the Media Feature Pack for audio decoding.
3. Open a WAV or MP3. Drag the waveform handles around the effect and click **Hear source** to check the selection.
4. Set **High-speed POKE** to match your target CoCo clock. Click **Convert selection**, then **Preview PLAY**. Adjust tempo, transpose, and volume while comparing the result with the source.
5. Click **Copy BASIC** to paste the numbered lines into a program, or **Save .BAS** to export a plain-text listing.

You can also open an existing plain-text listing from the Python converter. If your game set `T255 L255` before calling those sound routines, enable **Use T255 L255 as the initial timing** to preview them with the same starting settings.

## Build from source

On Windows, run `source\build.cmd` from the extracted project. It invokes the .NET Framework C# compiler and writes `CoCoPlayStudio.exe` in the project root.

See the [user guide](README.txt) for the CPU-speed settings, conversion limits, and timing details.
