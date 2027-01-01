using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

sealed class AudioEndpoint {
    public string Id,Name;public bool Output;
    public override string ToString(){return Name;}
}
static class AudioNative {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class EnumeratorCom {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface Enumerator {
        [PreserveSig]int EnumAudioEndpoints(int flow,uint mask,out Collection devices);
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out Device device);
        [PreserveSig]int GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out Device device);
        [PreserveSig]int RegisterEndpointNotificationCallback(IntPtr callback);
        [PreserveSig]int UnregisterEndpointNotificationCallback(IntPtr callback);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface Collection {
        [PreserveSig]int GetCount(out uint count);[PreserveSig]int Item(uint index,out Device device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface Device {
        [PreserveSig]int Activate(ref Guid iid,uint context,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object result);
        [PreserveSig]int OpenPropertyStore(uint access,out Properties properties);
        [PreserveSig]int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        [PreserveSig]int GetState(out uint state);
    }
    [StructLayout(LayoutKind.Sequential)] internal struct PropertyKey {public Guid Format;public uint Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)] internal struct Variant {[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public IntPtr Pointer;}
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface Properties {
        [PreserveSig]int GetCount(out uint count);[PreserveSig]int GetAt(uint index,out PropertyKey key);
        [PreserveSig]int GetValue(ref PropertyKey key,out Variant value);[PreserveSig]int SetValue(ref PropertyKey key,ref Variant value);[PreserveSig]int Commit();
    }
    [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface Client {
        [PreserveSig]int Initialize(int shared,uint flags,long duration,long periodicity,IntPtr format,ref Guid session);
        [PreserveSig]int GetBufferSize(out uint frames);[PreserveSig]int GetStreamLatency(out long latency);[PreserveSig]int GetCurrentPadding(out uint frames);
        [PreserveSig]int IsFormatSupported(int shared,IntPtr format,out IntPtr closest);[PreserveSig]int GetMixFormat(out IntPtr format);
        [PreserveSig]int GetDevicePeriod(out long normal,out long minimum);[PreserveSig]int Start();[PreserveSig]int Stop();[PreserveSig]int Reset();
        [PreserveSig]int SetEventHandle(IntPtr handle);[PreserveSig]int GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object service);
    }
    [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] internal interface Capture {
        [PreserveSig]int GetBuffer(out IntPtr data,out uint frames,out uint flags,out ulong position,out ulong qpc);
        [PreserveSig]int ReleaseBuffer(uint frames);[PreserveSig]int GetNextPacketSize(out uint frames);
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant value);
    internal static void Check(int result){Marshal.ThrowExceptionForHR(result);}
    internal static void Release(object obj){if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    public static List<AudioEndpoint> Devices(bool output){
        var result=new List<AudioEndpoint>();Enumerator enumerator=null;Collection collection=null;string defaultId=null;
        try{
            enumerator=(Enumerator)new EnumeratorCom();Device defaultDevice;
            if(enumerator.GetDefaultAudioEndpoint(output?0:1,1,out defaultDevice)==0){try{defaultDevice.GetId(out defaultId);}finally{Release(defaultDevice);}}
            Check(enumerator.EnumAudioEndpoints(output?0:1,1,out collection));uint count;Check(collection.GetCount(out count));
            for(uint i=0;i<count;i++){
                Device device=null;Properties properties=null;
                try{
                    Check(collection.Item(i,out device));string id;Check(device.GetId(out id));Check(device.OpenPropertyStore(0,out properties));
                    var key=new PropertyKey{Format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Id=14};Variant value;Check(properties.GetValue(ref key,out value));
                    try{result.Add(new AudioEndpoint{Id=id,Name=value.Type==31?Marshal.PtrToStringUni(value.Pointer):"Audio device "+i,Output=output});}finally{PropVariantClear(ref value);}
                }finally{Release(properties);Release(device);}
            }
        }finally{Release(collection);Release(enumerator);}
        result.Sort((a,b)=>(a.Id==defaultId?0:1).CompareTo(b.Id==defaultId?0:1));return result;
    }
}
sealed class RecordingClock {
    public long Origin;public double End=-1;
    readonly object sync=new object();readonly List<long[]> pauses=new List<long[]>();
    public bool Paused {get{lock(sync)return pauses.Count>0&&pauses[pauses.Count-1][1]==0;}}
    public static long Now {get{return (long)(Stopwatch.GetTimestamp()*(10000000.0/Stopwatch.Frequency));}}
    public double Seconds {get{if(End>=0)return End;long mapped;Map(Now,out mapped);return Math.Max(0,(mapped-Origin)/10000000.0);}}
    public void Pause(){PauseAt(Now);}
    public void Resume(){ResumeAt(Now);}
    internal void PauseAt(long at){lock(sync){if(pauses.Count==0||pauses[pauses.Count-1][1]!=0)pauses.Add(new[]{at,0L});}}
    internal void ResumeAt(long at){lock(sync){if(pauses.Count>0&&pauses[pauses.Count-1][1]==0)pauses[pauses.Count-1][1]=at;}}
    internal bool Map(long at,out long mapped){
        lock(sync){long removed=0;bool active=true;foreach(var pause in pauses){if(at<pause[0])break;long end=pause[1]==0?at:Math.Min(at,pause[1]);removed+=Math.Max(0,end-pause[0]);if(pause[1]==0||at<pause[1])active=false;}mapped=at-removed;return active;}
    }
}
sealed class AudioLevel {
    public double Peak,Rms;public bool Clipping;
    internal void Update(byte[] packet,byte[] format){
        if(packet==null){Peak=Rms=0;Clipping=false;return;}
        int tag=BitConverter.ToUInt16(format,0),bits=BitConverter.ToUInt16(format,14),size=bits/8;
        if(tag==65534&&format.Length>=40)tag=BitConverter.ToUInt16(format,24);
        double sum=0,peak=0;int count=0;
        for(int i=0;size>0&&i+size<=packet.Length;i+=size){
            double value=0;if(tag==3&&bits==32)value=BitConverter.ToSingle(packet,i);else if(tag==1&&bits==16)value=BitConverter.ToInt16(packet,i)/32768.0;
            else if(tag==1&&bits==24){int raw=packet[i]|packet[i+1]<<8|packet[i+2]<<16;if((raw&0x800000)!=0)raw|=unchecked((int)0xff000000);value=raw/8388608.0;}else if(tag==1&&bits==32)value=BitConverter.ToInt32(packet,i)/2147483648.0;
            if(Double.IsNaN(value)||Double.IsInfinity(value))continue;peak=Math.Max(peak,Math.Abs(value));sum+=value*value;count++;
        }Peak=peak;Rms=Math.Sqrt(sum/Math.Max(1,count));Clipping=peak>=.995;
    }
}
// RF64 supports long recordings; packets use WASAPI's QPC timestamps on the shared recording timeline.
sealed class AlignedWave:IDisposable {
    readonly FileStream stream;readonly BinaryWriter writer;readonly int rate,block;
    readonly long dataStart;long frames;bool sealedFile;
    internal long Frames {get{return frames;}}
    public AlignedWave(string path,byte[] format){
        if(format.Length<16)throw new Problem("Incomplete Windows audio format.");
        rate=BitConverter.ToInt32(format,4);block=BitConverter.ToUInt16(format,12);
        if(rate<8000||rate>384000||block<1||block>256)throw new Problem("Unsupported audio device format.");
        stream=new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read);writer=new BinaryWriter(stream);
        Text("RF64");writer.Write(UInt32.MaxValue);Text("WAVE");Text("ds64");writer.Write(28);writer.Write((long)0);writer.Write((long)0);writer.Write((long)0);writer.Write(0);
        Text("fmt ");writer.Write(format.Length);writer.Write(format);if(format.Length%2!=0)writer.Write((byte)0);
        Text("data");writer.Write(UInt32.MaxValue);dataStart=stream.Position;
    }
    void Text(string text){writer.Write(Encoding.ASCII.GetBytes(text));}
    void Silence(long count){
        var zeros=new byte[8192*block];
        while(count>0){int n=(int)Math.Min(count,8192);writer.Write(zeros,0,n*block);frames+=n;count-=n;}
    }
    public void Packet(byte[] data,uint count,long timestamp,long origin){
        long desired=(long)Math.Round((timestamp-origin)*(rate/10000000.0));
        long skip=Math.Max(0,frames-desired);
        if(skip>=count)return;
        if(desired>frames)Silence(desired-frames);
        int n=checked((int)(count-skip));
        if(data==null)Silence(n);else{writer.Write(data,checked((int)skip*block),n*block);frames+=n;}
    }
    public void Seal(double seconds){
        if(sealedFile)return;
        long target=(long)Math.Round(seconds*rate);
        if(target>frames)Silence(target-frames);
        if(target<frames){frames=target;stream.SetLength(dataStart+frames*block);}
        long length=stream.Length;stream.Position=20;writer.Write(length-8);writer.Write(frames*block);writer.Write(frames);writer.Flush();stream.Flush(true);sealedFile=true;
    }
    public void Dispose(){writer.Dispose();}
}
sealed class AudioCaptureWorker:IRecordingWorker {
    public readonly AudioLevel Level=new AudioLevel();
    readonly string deviceId,path;readonly bool loopback;readonly RecordingClock clock;readonly ManualResetEventSlim start;
    readonly CancellationToken stop;public readonly TaskCompletionSource<bool> Ready=new TaskCompletionSource<bool>();
    public Task Work;
    public Task Prepared {get{return Ready.Task;}}public Task Completion {get{return Work;}}
    public void Abort(){}
    public AudioCaptureWorker(string id,bool output,string file,RecordingClock timeline,ManualResetEventSlim gate,CancellationToken token){deviceId=id;loopback=output;path=file;clock=timeline;start=gate;stop=token;}
    public void Launch(){Work=Task.Factory.StartNew(Run,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);}
    void Run(){
        AudioNative.Enumerator enumerator=null;AudioNative.Device device=null;AudioNative.Client client=null;AudioNative.Capture capture=null;AlignedWave wave=null;IntPtr format=IntPtr.Zero;bool started=false;
        try{
            enumerator=(AudioNative.Enumerator)new AudioNative.EnumeratorCom();AudioNative.Check(enumerator.GetDevice(deviceId,out device));
            var iid=new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");object instance;AudioNative.Check(device.Activate(ref iid,23,IntPtr.Zero,out instance));client=(AudioNative.Client)instance;
            AudioNative.Check(client.GetMixFormat(out format));int length=18+(ushort)Marshal.ReadInt16(format,16);var bytes=new byte[length];Marshal.Copy(format,bytes,0,length);
            int block=BitConverter.ToUInt16(bytes,12),rate=BitConverter.ToInt32(bytes,4);var session=Guid.Empty;
            AudioNative.Check(client.Initialize(0,loopback?0x20000u:0u,10000000,0,format,ref session));
            iid=new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");AudioNative.Check(client.GetService(ref iid,out instance));capture=(AudioNative.Capture)instance;
            wave=new AlignedWave(path,bytes);Ready.TrySetResult(true);start.Wait(stop);AudioNative.Check(client.Start());started=true;
            while(true){
                uint next;AudioNative.Check(capture.GetNextPacketSize(out next));
                while(next>0){
                    IntPtr data;uint count,flags;ulong position,qpc;AudioNative.Check(capture.GetBuffer(out data,out count,out flags,out position,out qpc));
                    try{
                        long at=(flags&4)!=0?RecordingClock.Now-(long)(count*10000000.0/rate):(long)qpc;
                        // Reject corrupt timestamps rather than writing an enormous silence gap.
                        if(at>RecordingClock.Now+10000000 || at<clock.Origin-10000000)throw new Problem("An audio device returned an invalid timestamp. Reconnect the device and retry.");
                        byte[] packet=null;if((flags&2)==0){packet=new byte[checked((int)count*block)];Marshal.Copy(data,packet,0,packet.Length);}
                        long aligned;bool active=clock.Map(at,out aligned);Level.Update(active?packet:null,bytes);
                        if(active)wave.Packet(packet,count,aligned,clock.Origin);
                    }finally{AudioNative.Check(capture.ReleaseBuffer(count));}
                    AudioNative.Check(capture.GetNextPacketSize(out next));
                }
                if(stop.IsCancellationRequested)break;
                stop.WaitHandle.WaitOne(5);
            }
        }catch(OperationCanceledException){Ready.TrySetCanceled();}
        catch(Exception e){Ready.TrySetException(e);throw;}
        finally{
            if(started)client.Stop();
            try{if(wave!=null){try{if(clock.Origin>0)wave.Seal(clock.Seconds);}finally{wave.Dispose();}}}
            finally{if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);AudioNative.Release(capture);AudioNative.Release(client);AudioNative.Release(device);AudioNative.Release(enumerator);}
        }
    }
}
