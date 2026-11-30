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
internal static class Converter
{
    // Preserve ConvertWav2Play.py's calibrated note table and nearest-Hz mapping.
    static readonly double[] Notes=Enumerable.Range(0,60).Select(i=>237*Math.Pow(3883.0/237,i/59.0)).ToArray();
    static int Nearest(double hz)
    {
        int found=Array.BinarySearch(Notes,hz);
        if(found>=0)return found;
        int hi=~found;
        if(hi==0 || hi==60)return Math.Min(hi,59);
        return hz-Notes[hi-1]<=Notes[hi]-hz?hi-1:hi;
    }
    public static List<Tone> Analyze(AudioClip clip,int start,int end)
    {
        int window=clip.Rate/60;
        int frames=(end-start)/window;
        if(frames<1)throw new InvalidDataException("Select at least one complete 1/60-second analysis window.");
        var spectrum=new Spectrum(window);
        var rms=new double[frames];
        double peak=0;
        for(int f=0;f<frames;f++)
        {
            double energy=0;
            for(int i=0;i<window;i++){double v=clip.Samples[start+f*window+i]/32768.0;energy+=v*v;}
            rms[f]=Math.Sqrt(energy/window);
            peak=Math.Max(peak,rms[f]);
        }
        var events=new List<Tone>(frames);
        for(int f=0;f<frames;f++)
        {
            if(rms[f]<0.02){events.Add(new Tone(-1,0,1));continue;}
            int bin=spectrum.Peak(clip.Samples,start+f*window);
            int volume=Math.Max(1,Math.Min(31,(int)(rms[f]/peak*31)));
            events.Add(new Tone(Nearest(bin*(double)clip.Rate/window),volume,1));
        }
        return events;
    }
}
// Bluestein's transform keeps exactly the same bins as numpy.fft even when
// the input window is 735 or 800 samples rather than a power of two.
internal sealed class Spectrum
{
    readonly Complex[] chirp,kernel,buffer;
    readonly double[] hann;
    public Spectrum(int n)
    {
        int m=1;while(m<2*n-1)m*=2;
        chirp=new Complex[n];hann=new double[n];kernel=new Complex[m];buffer=new Complex[m];
        for(int i=0;i<n;i++)
        {
            chirp[i]=Complex.FromPolarCoordinates(1,-Math.PI*i*(double)i/n);
            kernel[i]=Complex.Conjugate(chirp[i]);
            if(i!=0)kernel[m-i]=kernel[i];
            hann[i]=0.5-0.5*Math.Cos(2*Math.PI*i/(n-1));
        }
        FFT(kernel,false);
    }
    public int Peak(short[] samples,int offset)
    {
        Array.Clear(buffer,0,buffer.Length);
        for(int i=0;i<chirp.Length;i++)buffer[i]=samples[offset+i]*hann[i]*chirp[i];
        FFT(buffer,false);
        for(int i=0;i<buffer.Length;i++)buffer[i]*=kernel[i];
        FFT(buffer,true);
        double largest=-1;int best=1;
        for(int i=1;i<chirp.Length/2;i++)
        {
            double power=buffer[i].Real*buffer[i].Real+buffer[i].Imaginary*buffer[i].Imaginary;
            if(power>largest){largest=power;best=i;}
        }
        return best;
    }
    static void FFT(Complex[] a,bool inverse)
    {
        int n=a.Length;
        for(int i=1,j=0;i<n;i++)
        {
            int bit=n>>1;while((j&bit)!=0){j^=bit;bit>>=1;}j^=bit;
            if(i<j){var swap=a[i];a[i]=a[j];a[j]=swap;}
        }
        for(int span=2;span<=n;span*=2)
        {
            Complex step=Complex.FromPolarCoordinates(1,(inverse?2:-2)*Math.PI/span);
            int half=span/2;
            for(int i=0;i<n;i+=span)
            {
                Complex w=Complex.One;
                for(int k=0;k<half;k++)
                {
                    Complex even=a[i+k],odd=w*a[i+k+half];
                    a[i+k]=even+odd;a[i+k+half]=even-odd;w*=step;
                }
            }
        }
        // The inverse scale is uniform and cancels when comparing magnitudes.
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
