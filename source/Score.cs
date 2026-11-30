using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

internal struct Tone
{
    public int Key, Volume, Ticks;
    public Tone(int key,int volume,int ticks) {Key=key;Volume=volume;Ticks=ticks;}
}
internal struct PitchFrame
{
    public readonly double Hz;
    public readonly int Volume;

    public PitchFrame(double hz,int volume) {Hz=hz;Volume=volume;}
}
internal static class Converter
{
    static readonly double[] NormalNotes=NoteFrequencies(false);
    static readonly double[] FastNotes=NoteFrequencies(true);

    static double[] NoteFrequencies(bool fast)
    {
        return Enumerable.Range(0,60).Select(key=>Preview.Hz(key,fast)).ToArray();
    }

    static int Nearest(double[] notes,double hz)
    {
        int found=Array.BinarySearch(notes,hz);
        if(found>=0)return found;
        int hi=~found;
        if(hi==0 || hi==notes.Length)return Math.Min(hi,notes.Length-1);
        // The midpoint in cents is the geometric mean of the two frequencies.
        return hz*hz<=notes[hi-1]*notes[hi]?hi-1:hi;
    }

    public static List<PitchFrame> Analyze(AudioClip clip,int start,int end)
    {
        int window=clip.Rate/60;
        int frames=(end-start)/window;
        if(frames<1)throw new InvalidDataException("Select at least one complete 1/60-second analysis window.");
        var shortSpectrum=new Spectrum(window,clip.Rate);
        int longWindow=Math.Min(4*window,end-start);
        var longSpectrum=longWindow>window?new Spectrum(longWindow,clip.Rate):null;
        var rms=new double[frames];
        double peak=0;
        for(int f=0;f<frames;f++)
        {
            double energy=0;
            for(int i=0;i<window;i++){double v=clip.Samples[start+f*window+i]/32768.0;energy+=v*v;}
            rms[f]=Math.Sqrt(energy/window);
            peak=Math.Max(peak,rms[f]);
        }

        var pitches=new List<PitchFrame>(frames);
        for(int f=0;f<frames;f++)
        {
            if(rms[f]<0.02){pitches.Add(new PitchFrame(0,0));continue;}
            int offset=start+f*window;
            double strongest;
            double hz=shortSpectrum.Pitch(clip.Samples,offset,out strongest);
            if(longSpectrum!=null && strongest<600)
            {
                int centered=offset-(longWindow-window)/2;
                int extendedOffset=Math.Max(start,Math.Min(end-longWindow,centered));
                double extendedStrongest;
                double extendedHz=longSpectrum.Pitch(clip.Samples,extendedOffset,out extendedStrongest);
                // The wider window resolves low notes and their harmonics. Use
                // it only when the dominant tone still agrees with this tick.
                if(Math.Abs(extendedStrongest-strongest)<=Math.Max(28,strongest*0.025)
                    && shortSpectrum.HasEnergyAt(extendedHz))
                    hz=extendedHz;
            }
            int volume=Math.Max(1,Math.Min(31,(int)Math.Round(rms[f]/peak*31)));
            pitches.Add(new PitchFrame(hz,volume));
        }
        return pitches;
    }

    public static List<Tone> Quantize(List<PitchFrame> pitches,bool fast,out int outsideRange)
    {
        double[] notes=fast?FastNotes:NormalNotes;
        double minimum=notes[0]*Math.Sqrt(notes[0]/notes[1]);
        int last=notes.Length-1;
        double maximum=notes[last]*Math.Sqrt(notes[last]/notes[last-1]);
        outsideRange=0;
        var result=new List<Tone>();
        foreach(PitchFrame pitch in pitches)
        {
            int key=pitch.Hz==0?-1:Nearest(notes,pitch.Hz);
            if(key>=0 && (pitch.Hz<minimum || pitch.Hz>maximum))outsideRange++;

            // Sustain an unchanged note or rest across ticks.
            int tail=result.Count-1;
            if(tail>=0 && result[tail].Key==key && result[tail].Volume==pitch.Volume)
                result[tail]=new Tone(key,pitch.Volume,result[tail].Ticks+1);
            else
                result.Add(new Tone(key,pitch.Volume,1));
        }
        return result;
    }
}

internal sealed class Spectrum
{
    readonly Complex[] buffer,twiddles;
    readonly int[] reversed;
    readonly double[] hann,power;
    readonly double binHz,resolution;
    double peakPower;

    public Spectrum(int length,int rate)
    {
        int size=1;
        while(size<2*length)size*=2;
        buffer=new Complex[size];
        twiddles=new Complex[size/2];
        reversed=new int[size];
        hann=new double[length];
        power=new double[size/2+1];
        binHz=rate/(double)size;
        resolution=rate/(double)length;
        for(int i=1;i<size;i++)
            reversed[i]=(reversed[i>>1]>>1)|((i&1)*(size>>1));
        for(int i=0;i<twiddles.Length;i++)
            twiddles[i]=Complex.FromPolarCoordinates(1,-2*Math.PI*i/size);
        for(int i=0;i<length;i++)
            hann[i]=0.5-0.5*Math.Cos(2*Math.PI*i/(length-1));
    }

    public double Pitch(short[] samples,int offset,out double strongest)
    {
        double mean=0;
        for(int i=0;i<hann.Length;i++)mean+=samples[offset+i];
        mean/=hann.Length;
        Array.Clear(buffer,0,buffer.Length);
        for(int i=0;i<hann.Length;i++)
            buffer[reversed[i]]=new Complex((samples[offset+i]-mean)*hann[i],0);
        Transform();

        int best=1;
        for(int i=0;i<power.Length;i++)
        {
            double real=buffer[i].Real,imaginary=buffer[i].Imaginary;
            power[i]=real*real+imaginary*imaginary;
            if(i>0 && power[i]>power[best])best=i;
        }
        strongest=Frequency(best);
        peakPower=power[best];

        // A lower peak must be a distinct partial with appreciable energy.
        // Check integer divisors of the strongest peak for the fundamental.
        for(int harmonic=4;harmonic>=2;harmonic--)
        {
            double expected=strongest/harmonic;
            if(expected<2.3*resolution)continue;
            double tolerance=Math.Max(0.20*resolution,0.015*expected);
            int first=Math.Max(1,(int)Math.Floor((expected-tolerance)/binHz));
            int last=Math.Min(best-1,(int)Math.Ceiling((expected+tolerance)/binHz));
            for(int i=first;i<=last;i++)
            {
                if(power[i]<0.04*power[best] || power[i]<=power[i-1] || power[i]<power[i+1])continue;
                double candidate=Frequency(i);
                if(Math.Abs(candidate-expected)<=tolerance)return candidate;
            }
        }
        return strongest;
    }

    public bool HasEnergyAt(double hz)
    {
        double bin=hz/binHz;
        int lower=(int)bin;
        int upper=Math.Min(lower+1,power.Length-1);
        double estimated=power[lower]+(bin-lower)*(power[upper]-power[lower]);
        return estimated>=0.04*peakPower;
    }

    double Frequency(int bin)
    {
        if(bin==power.Length-1)return bin*binHz;
        double left=Math.Log(Math.Max(1e-20,power[bin-1]));
        double center=Math.Log(Math.Max(1e-20,power[bin]));
        double right=Math.Log(Math.Max(1e-20,power[bin+1]));
        double curvature=left-2*center+right;
        double delta=curvature<0?0.5*(left-right)/curvature:0;
        return (bin+Math.Max(-0.5,Math.Min(0.5,delta)))*binHz;
    }

    void Transform()
    {
        for(int span=2;span<=buffer.Length;span*=2)
        {
            int half=span/2,step=buffer.Length/span;
            for(int i=0;i<buffer.Length;i+=span)
            {
                for(int k=0;k<half;k++)
                {
                    Complex even=buffer[i+k],odd=twiddles[k*step]*buffer[i+k+half];
                    buffer[i+k]=even+odd;
                    buffer[i+k+half]=even-odd;
                }
            }
        }
    }
}

internal static class BasicScore
{
    static readonly string[] Names={"C","D-","D","E-","E","F","G-","G","A-","A","B-","B"};
    public static bool PitchRange(List<Tone> notes,out int low,out int high)
    {
        low=60;high=-1;
        foreach(var tone in notes){
            if(tone.Key==-1)continue;
            if(tone.Key<0 || tone.Key>59)throw new InvalidDataException("Pitch outside O1 C through O5 B.");
            low=Math.Min(low,tone.Key);high=Math.Max(high,tone.Key);
        }
        return high>=0;
    }
    public static string PitchName(int key){return "O"+(1+key/12)+" "+Names[key%12];}
    public static int Duration(int tempo,int length){return (254/(tempo*length))+1;}
    static readonly int[] Lengths=Enumerable.Range(1,255).GroupBy(l=>Duration(1,l)).Select(g=>g.Last()).ToArray();
    public static List<Tone> Adjust(List<Tone> input,int shift,int speed,int gain,out int clipped)
    {
        var result=new List<Tone>(input.Count);long elapsed=0,previous=0;clipped=0;
        foreach(Tone t in input)
        {
            elapsed+=t.Ticks;
            long next=(elapsed*100+speed/2)/speed;
            int ticks=(int)(next-previous);previous=next;
            if(ticks==0)continue;
            int key=t.Key<0?-1:Math.Max(0,Math.Min(59,t.Key+shift));
            if(t.Key>=0 && key!=t.Key+shift)clipped++;
            int vol=Math.Min(31,Math.Max(1,(t.Volume*gain+50)/100));
            result.Add(new Tone(gain==0?-1:key,vol,ticks));
        }
        return result;
    }
    public static string Format(List<Tone> notes)
    {
        int octave=-1,volume=-1,length=255,tempo=255;
        var lines=new List<string>();var line=new StringBuilder("T255L255");
        foreach(Tone tone in notes)
        {
            int ticks=tone.Ticks;
            while(ticks>0)
            {
                int len=255;
                if(ticks>1)foreach(int candidate in Lengths)if(Duration(1,candidate)<=ticks){len=candidate;break;}
                var token=new StringBuilder();
                // A T255 event always ends on the next IRQ. Switch only if
                // the score contains a sustained note or a multi-tick rest.
                if(ticks>1 && tempo==255){token.Append("T1");tempo=1;}
                ticks-=Duration(tempo,len);
                if(tone.Key<0)token.Append("P").Append(len);
                else
                {
                    if(len!=length){token.Append("L").Append(len);length=len;}
                    if(tone.Volume!=volume){token.Append("V").Append(tone.Volume);volume=tone.Volume;}
                    int oct=1+tone.Key/12;
                    if(oct!=octave){token.Append("O").Append(oct);octave=oct;}
                    token.Append(Names[tone.Key%12]);
                }
                if(line.Length+token.Length>230){lines.Add(line.ToString());line.Clear();}
                line.Append(token);
            }
        }
        lines.Add(line.ToString());
        if(lines.Count>63999)throw new InvalidDataException("This selection exceeds the BASIC line-number range. Choose a shorter range.");
        int step=lines.Count<=6399?10:1;
        var output=new StringBuilder();
        for(int i=0;i<lines.Count;i++)output.Append((i+1)*step).Append(" PLAY \"").Append(lines[i]).Append("\"\r\n");
        return output.ToString();
    }
    static readonly Regex Statement=new Regex(@"^\s*(?:\d+\s*)?PLAY\s*""([^""]*)""\s*$",RegexOptions.IgnoreCase);
    static int Number(string s,ref int at,int max)
    {
        int start=at,value=0;
        while(at<s.Length && s[at]>='0' && s[at]<='9'){value=value*10+s[at++]-'0';if(value>max)break;}
        if(at==start||value<1||value>max)throw new FormatException("Expected a number from 1 to "+max+".");
        return value;
    }
    static readonly int[] Naturals={0,2,4,5,7,9,11};
    public static List<Tone> Parse(string program,bool frameDefaults=false)
    {
        var notes=new List<Tone>();int octave=3,tempo=frameDefaults?255:2,length=frameDefaults?255:4,volume=15;
        int lineNo=0;
        foreach(string raw in program.TrimEnd('\u001a','\r','\n').Split('\n'))
        {
            lineNo++; if(string.IsNullOrWhiteSpace(raw))continue;
            var match=Statement.Match(raw);
            if(!match.Success)throw new FormatException("Line "+lineNo+" must contain a literal PLAY statement.");
            string s=Regex.Replace(match.Groups[1].Value.ToUpperInvariant(),@"[\s;]","");
            try{
                for(int at=0;at<s.Length;)
                {
                    char c=s[at++];int key;
                    switch(c)
                    {
                        case 'O':octave=Number(s,ref at,5);continue;
                        case 'V':volume=Number(s,ref at,31);continue;
                        case 'L':length=Number(s,ref at,255);continue;
                        case 'T':tempo=Number(s,ref at,255);continue;
                        case 'P':notes.Add(new Tone(-1,0,Duration(tempo,Number(s,ref at,255))));continue;
                        case 'N':key=Number(s,ref at,12)-1;break;
                        default:
                            if(char.IsDigit(c)){at--;key=Number(s,ref at,12)-1;break;}
                            int k="CDEFGAB".IndexOf(c);
                            if(k<0)throw new FormatException("Unsupported PLAY command '"+c+"'.");
                            key=Naturals[k];
                            if(at<s.Length && "#+-".IndexOf(s[at])>=0)key+=s[at++]=='-'?-1:1;
                            if(key<0||key>11)throw new FormatException("Accidental outside the octave.");
                            break;
                    }
                    notes.Add(new Tone((octave-1)*12+key,volume,Duration(tempo,length)));
                }
            }catch(FormatException ex){throw new FormatException("Line "+lineNo+". "+ex.Message);}
        }
        if(notes.Count==0)throw new FormatException("No notes or pauses found.");
        return notes;
    }
}
