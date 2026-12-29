using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

class CameraFeed {
    const int Size=640*480*3/2;
    static readonly byte[] black=new byte[Size];
    static readonly object gate=new object();
    static readonly ManualResetEvent end=new ManualResetEvent(false);
    static byte[] last;
    static long stamp;
    static bool demand, pattern;
    // Synthetic grayscale bands are generated only when a client reads samples.
    static void Paint(byte[] frame,int tick){
        int phase=(tick*8)%640;
        for(int y=0;y<480;y++){
            int offset=y*640;
            for(int x=0;x<640;x++)frame[offset+x]=(byte)(32+((x+phase)%640)/80*27);
        }
    }
    static int session, generation;
    static void Signal(string action,int id){
        if(!demand){Console.Error.WriteLine("camera."+action);return;}
        Console.WriteLine("{{\"event\":\"camera.{0}\",\"session\":{1},\"format\":\"NV12\",\"width\":640,\"height\":480,\"fps\":15}}",action,id);
        Console.Out.Flush();
    }
    static readonly Stopwatch clock=Stopwatch.StartNew();
    static bool ReadFrame(Stream s,byte[] b) {
        int pos=0;
        while(pos<b.Length){
            int count=s.Read(b,pos,b.Length-pos);
            if(count==0){if(pos>0)throw new InvalidDataException("incomplete NV12 frame");return false;}
            pos+=count;
        }
        return true;
    }
    static NamedPipeServerStream Open(string name,bool test) {
        var acl=new PipeSecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
        if(!test)foreach(var sid in new[]{WellKnownSidType.LocalServiceSid,WellKnownSidType.LocalSystemSid})
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid,null),PipeAccessRights.Read,AccessControlType.Allow));
        return new NamedPipeServerStream(name,PipeDirection.Out,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,0,Size,acl);
    }
    static void Serve(string name,bool test){
        while(!end.WaitOne(0)){
            try{
                using(var pipe=Open(name,test)){
                    var request=pipe.BeginWaitForConnection(null,null);
                    if(WaitHandle.WaitAny(new WaitHandle[]{end,request.AsyncWaitHandle})==0)return;
                    pipe.EndWaitForConnection(request);
                    int id;
                    lock(gate){id=session=++generation;if(demand)last=null;}
                    int tick=0;
                    byte[] bands=pattern?(byte[])black.Clone():null;
                    Signal("request",id);
                    try{
                        while(pipe.IsConnected && !end.WaitOne(0)){
                            byte[] data;
                            lock(gate)data=last!=null && (test || clock.ElapsedMilliseconds-stamp<1200)?last:black;
                            if(pattern){Paint(bands,tick++);data=bands;}
                            var sent=pipe.BeginWrite(data,0,data.Length,null,null);
                            if(WaitHandle.WaitAny(new WaitHandle[]{end,sent.AsyncWaitHandle},1500)!=1)break;
                            pipe.EndWrite(sent);
                            if(test)return;
                            end.WaitOne(66);
                        }
                    }finally{
                        lock(gate){session=0;if(demand)last=null;}
                        Signal("release",id);
                    }
                }
            }catch(IOException){if(test)throw;end.WaitOne(150);}
        }
    }
    static int Main(string[] args){
        if(args.Length!=1 || args[0]!="--on-demand")return 2;
        bool test=args.Length==1 && args[0]=="--test";
        pattern=args.Length==1 && args[0]=="--demo-demand";
        demand=pattern || (args.Length==1 && args[0]=="--on-demand");
        if(!test && !demand && !(args.Length==1 && args[0]=="--live-nv12")){
            Console.Error.WriteLine("Use --test (one red NV12 frame) or --live-nv12 / --on-demand (640x480 @ 15 fps).");return 2;
        }
        for(int i=0;i<Size;i++)black[i]=(byte)(i<307200?16:128);
        var input=Console.OpenStandardInput();
        // In demand mode, create the virtual source before waiting for the phone.
        if(!demand){
            last=new byte[Size];
            if(!ReadFrame(input,last))return 3;
        }
        stamp=clock.ElapsedMilliseconds;
        string name=test?"RS-Lab-Test-71c33b5d":"RSPhoneFrame-71c33b5d";
        string host=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"RSCamera.exe");
        using(var instance=new Mutex(false,@"Local\RS-Lab-Feed-"+name)){
            if(!instance.WaitOne(0))return 4;
            Exception failure=null;
            var worker=new Thread(delegate(){try{Serve(name,test);}catch(Exception e){failure=e;end.Set();}});
            worker.IsBackground=true;worker.Start();
            try{
                var si=new ProcessStartInfo(host,test?"--test":""){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,CreateNoWindow=true};
                using(var proc=Process.Start(si)){
                    try{
                        if(test){
                            if(!proc.WaitForExit(8000))return 5;
                            string report=proc.StandardOutput.ReadToEnd();
                            Console.Write(report);
                            return proc.ExitCode==0 && report.Contains("460800 bytes: 81 90 240")?0:6;
                        }
                        if(pattern){
                            while(!end.WaitOne(100) && clock.ElapsedMilliseconds<90000){
                                if(proc.HasExited)return 7;
                            }
                            return failure==null?0:8;
                        }
                        var reader=new Thread(delegate(){
                            try{
                                while(!end.WaitOne(0)){
                                    int id=0;
                                    if(demand){
                                        byte[] header=new byte[4];
                                        if(!ReadFrame(input,header))break;
                                        id=BitConverter.ToInt32(header,0);
                                    }
                                    byte[] b=new byte[Size];
                                    if(!ReadFrame(input,b))break;
                                    lock(gate){
                                        if(demand && (session==0 || session!=id))continue;
                                        last=b;stamp=clock.ElapsedMilliseconds;
                                    }
                                }
                            }catch(Exception e){failure=e;}finally{end.Set();}
                        });
                        reader.IsBackground=true;reader.Start();
                        while(!end.WaitOne(100))if(proc.HasExited)return 7;
                        return failure==null?0:8;
                    }finally{
                        end.Set();
                        proc.StandardInput.Close();
                        if(!proc.WaitForExit(3000))proc.Kill();
                    }
                }
            }finally{end.Set();worker.Join(2000);instance.ReleaseMutex();}
        }
    }
}
