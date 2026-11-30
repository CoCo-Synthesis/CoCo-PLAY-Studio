using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

internal static class Preview
{
    // Extended BASIC 1.1 octave delay tables. The DAC loop visits mid, high,
    // mid, low. Preview assumes NTSC interrupts and omits BASIC parser overhead.
    static readonly int[] Delays={
        424,400,378,356,336,317,299,282,266,251,237,223,
        211,199,187,177,166,157,148,140,131,124,117,110,
        166,156,147,139,131,123,116,109,103,97,91,86,
        81,76,71,67,62,59,55,52,49,46,43,40,
        38,35,33,31,29,27,25,24,22,20,19,18};
    public static double Hz(int key,bool fast)
    {
        double cycles=key<24?8*Delays[key]+26.75:5*Delays[key]+25.75;
        return (fast?1789772.5:894886.25)/(4*cycles);
    }
    public static AudioClip Render(List<Tone> score,bool fast)
    {
        const int rate=24000,perTick=rate/60;
        long count=score.Sum(t=>(long)t.Ticks)*perTick;
        if(count>(int.MaxValue-44)/2)throw new InvalidDataException("Choose a shorter range for preview.");
        var samples=new short[(int)count];
        int offset=0;
        foreach(var t in score)
        {
            double phase=0,step=t.Key<0?0:Hz(t.Key,fast)/rate;
            int level=t.Volume*640;
            for(int i=0;i<t.Ticks*perTick;i++)
            {
                int quarter=(int)(phase*4);
                samples[offset++]=(short)(quarter==1?level:quarter==3?-level:0);
                phase+=step;if(phase>=1)phase-=1;
            }
        }
        return new AudioClip{Samples=samples,Rate=rate};
    }
}

internal sealed class AudioPlayback:IDisposable
{
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct WaveFormat
    {
        public ushort Format,Channels;
        public uint Rate,BytesPerSecond;
        public ushort BlockAlign,Bits,Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader
    {
        public IntPtr Data;
        public uint Length,Recorded;
        public UIntPtr User;
        public uint Flags,Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct WaveTime {public uint Type,Value,Reserved;}
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr device,uint id,ref WaveFormat format,IntPtr callback,IntPtr instance,uint flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr device,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr device,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern int waveOutSetVolume(IntPtr device,uint volume);
    [DllImport("winmm.dll")] static extern int waveOutGetVolume(IntPtr device,out uint volume);
    [DllImport("winmm.dll")] static extern int waveOutGetPosition(IntPtr device,ref WaveTime position,int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr device,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr device);
    [DllImport("winmm.dll",CharSet=CharSet.Unicode)] static extern int waveOutGetErrorText(int code,System.Text.StringBuilder text,int length);
    const uint TimeMilliseconds=1,TimeSamples=2,TimeBytes=4;
    const int HeaderDone=1;
    static readonly int HeaderSize=Marshal.SizeOf(typeof(WaveHeader));
    static readonly int FlagsOffset=Marshal.OffsetOf(typeof(WaveHeader),"Flags").ToInt32();

    GCHandle samples;
    IntPtr device,header;
    bool prepared;
    uint? initialVolume;
    readonly int rate;

    static void Check(int code)
    {
        if(code==0)return;
        var message=new System.Text.StringBuilder(256);
        waveOutGetErrorText(code,message,message.Capacity);
        throw new InvalidOperationException(message.Length>0?message.ToString():"Windows audio error "+code+".");
    }
    public AudioPlayback(AudioClip clip,int start,int end,int percent=100)
    {
        rate=clip.Rate;
        var format=new WaveFormat{Format=1,Channels=1,Rate=(uint)rate,BytesPerSecond=(uint)rate*2,BlockAlign=2,Bits=16};
        Check(waveOutOpen(out device,uint.MaxValue,ref format,IntPtr.Zero,IntPtr.Zero,0));
        try
        {
            if(percent!=100)SetListeningVolume(percent);
            samples=GCHandle.Alloc(clip.Samples,GCHandleType.Pinned);
            header=Marshal.AllocHGlobal(HeaderSize);
            var buffer=new WaveHeader{
                Data=IntPtr.Add(samples.AddrOfPinnedObject(),checked(start*2)),
                Length=checked((uint)(end-start)*2)};
            Marshal.StructureToPtr(buffer,header,false);
            Check(waveOutPrepareHeader(device,header,HeaderSize));
            prepared=true;
            Check(waveOutWrite(device,header,HeaderSize));
        }
        catch {Dispose();throw;}
    }
    public bool Playing {get{return (Marshal.ReadInt32(header,FlagsOffset)&HeaderDone)==0;}}
    public void SetListeningVolume(int percent)
    {
        if(!initialVolume.HasValue){
            uint volume;
            Check(waveOutGetVolume(device,out volume));
            initialVolume=volume;
        }
        uint level=(uint)Math.Max(0,Math.Min(100,percent));
        uint left=(initialVolume.Value & 0xffff)*level/100;
        uint right=(initialVolume.Value >> 16)*level/100;
        Check(waveOutSetVolume(device,left | (right << 16)));
    }
    public double PositionSamples()
    {
        var position=new WaveTime{Type=TimeSamples};
        Check(waveOutGetPosition(device,ref position,Marshal.SizeOf(typeof(WaveTime))));
        switch(position.Type)
        {
            case TimeSamples:return position.Value;
            case TimeMilliseconds:return position.Value*(rate/1000.0);
            case TimeBytes:return position.Value/2.0;
            default:throw new InvalidOperationException("Windows returned an unsupported playback position.");
        }
    }
    public void Dispose()
    {
        if(device==IntPtr.Zero)return;
        waveOutReset(device);
        if(initialVolume.HasValue)waveOutSetVolume(device,initialVolume.Value);
        if(prepared)waveOutUnprepareHeader(device,header,HeaderSize);
        waveOutClose(device);
        if(header!=IntPtr.Zero)Marshal.FreeHGlobal(header);
        if(samples.IsAllocated)samples.Free();
        device=IntPtr.Zero;
    }
}
