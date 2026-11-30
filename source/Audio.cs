using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

// Decode using the codecs shipped with Windows. All COM pointers are owned
// by this method and released on the same worker thread that created them.
internal sealed class AudioClip
{
    public short[] Samples;
    public int Rate;
    public double Seconds { get { return Samples.Length / (double)Rate; } }
}
internal static class AudioReader
{
    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr type);
    [DllImport("mfreadwrite.dll", CharSet=CharSet.Unicode)]
    static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);

    delegate int SetGuid(IntPtr obj, ref Guid key, ref Guid value);
    delegate int GetInt(IntPtr obj, ref Guid key, out int value);
    delegate int SetInt(IntPtr obj, ref Guid key, int value);
    delegate int SetType(IntPtr obj,int stream,IntPtr reserved,IntPtr type);
    delegate int GetTypeOfStream(IntPtr obj,int stream,out IntPtr type);
    delegate int ReadSample(IntPtr obj,int stream,int control,out int actual,out int flags,out long time,out IntPtr sample);
    delegate int GetBuffer(IntPtr obj,out IntPtr buffer);
    delegate int LockBuffer(IntPtr obj,out IntPtr data,out int capacity,out int size);
    delegate int UnlockBuffer(IntPtr obj);
    static T Method<T>(IntPtr obj,int slot) where T:class
    {
        IntPtr address=Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),slot*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }
    static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }
    static void Release(ref IntPtr ptr) { if(ptr!=IntPtr.Zero){Marshal.Release(ptr);ptr=IntPtr.Zero;} }
    static readonly Guid Major=new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    static readonly Guid Subtype=new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid Bits=new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    static readonly Guid Channels=new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    static readonly Guid Rate=new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    static void GuidValue(IntPtr type,Guid key,Guid value) {Check(Method<SetGuid>(type,24)(type,ref key,ref value));}
    static int Number(IntPtr type,Guid key) {int n;Check(Method<GetInt>(type,7)(type,ref key,out n));return n;}
    const int FirstAudio=unchecked((int)0xfffffffd);
    public static AudioClip Load(string path)
    {
        Check(MFStartup(0x20070,0));
        IntPtr reader=IntPtr.Zero, requested=IntPtr.Zero, actualType=IntPtr.Zero;
        try
        {
            Check(MFCreateSourceReaderFromURL(path,IntPtr.Zero,out reader));
            Check(MFCreateMediaType(out requested));
            GuidValue(requested,Major,new Guid("73647561-0000-0010-8000-00aa00389b71"));
            GuidValue(requested,Subtype,new Guid("00000001-0000-0010-8000-00aa00389b71"));
            Guid bits=Bits; Check(Method<SetInt>(requested,21)(requested,ref bits,16));
            Check(Method<SetType>(reader,7)(reader,FirstAudio,IntPtr.Zero,requested));
            Check(Method<GetTypeOfStream>(reader,6)(reader,FirstAudio,out actualType));
            int channels=Number(actualType,Channels), rate=Number(actualType,Rate);
            if(channels<1 || rate<240 || Number(actualType,Bits)!=16) throw new InvalidDataException("Windows could not decode this file to PCM audio.");
            var mono=new List<short>();
            short[] block=new short[0];
            bool mix=Path.GetExtension(path).Equals(".mp3",StringComparison.OrdinalIgnoreCase);
            var read=Method<ReadSample>(reader,9);
            while(true)
            {
                int index,flags; long timestamp;
                IntPtr sample=IntPtr.Zero, buffer=IntPtr.Zero;
                try
                {
                    Check(read(reader,FirstAudio,0,out index,out flags,out timestamp,out sample));
                    if((flags&1)!=0) throw new InvalidDataException("Windows reported an audio decoding error.");
                    if((flags&0x20)!=0) throw new InvalidDataException("The audio format changes within this file.");
                    if(sample!=IntPtr.Zero)
                    {
                        Check(Method<GetBuffer>(sample,41)(sample,out buffer));
                        IntPtr data; int capacity,bytes;
                        Check(Method<LockBuffer>(buffer,3)(buffer,out data,out capacity,out bytes));
                        try
                        {
                            int count=bytes/2;
                            if(block.Length<count) block=new short[count];
                            Marshal.Copy(data,block,0,count);
                            for(int i=0;i+channels<=count;i+=channels)
                            {
                                int sum=block[i];
                                if(mix) {for(int c=1;c<channels;c++)sum+=block[i+c];sum/=channels;}
                                mono.Add((short)sum);
                            }
                        }finally{Check(Method<UnlockBuffer>(buffer,4)(buffer));}
                    }
                    if((flags&2)!=0)break;
                }finally{Release(ref buffer);Release(ref sample);}
            }
            if(mono.Count==0)throw new InvalidDataException("This file has no audio samples.");
            return new AudioClip{Samples=mono.ToArray(),Rate=rate};
        }
        finally{Release(ref actualType);Release(ref requested);Release(ref reader);MFShutdown();}
    }
}
