using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

class CameraSetup {
    const string url="https://github.com/GyanD/codexffmpeg/releases/download/8.1.1/ffmpeg-8.1.1-essentials_build.zip";
    const string zipHash="6F58CE889F59C311410F7D2B18895B33C03456463486F3B1EBC93D97A0F54541";
    const string oldHash="D2B50CF0478353D664DFEDC119536E656FBC9FC8E2C00EFC775C73643ADFC9E5";
    const string clsid=@"SOFTWARE\Classes\CLSID\{71C33B5D-D35A-44A7-BBAB-1C28D4A4BAEC}\InprocServer32";
#if SANDBOX
    static string root=AppDomain.CurrentDomain.BaseDirectory;
    static string cache=Path.Combine(root,"cache"), folder=Path.Combine(root,"media");
    static RegistryKey hive=Registry.CurrentUser;
    const string key=@"Software\RSSetupSandbox71C33B5D\InprocServer32";
#else
    static string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"RS Phone Camera\ffmpeg-8.1.1");
    static string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"RS Phone Camera");
    static RegistryKey hive=Registry.LocalMachine;
    const string key=clsid;
#endif
    static string dll=Path.Combine(folder,"RSMedia.dll");
    static string Hash(Stream s) {
        using(s) using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");
    }
    static Stream Payload() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("RSMedia.dll"); }
    static void SafePath(string p) {
        if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) throw new IOException("拒绝写入重定向目录或文件");
    }
    static bool Registered() {
#if !SANDBOX
        using(var user=Registry.CurrentUser.OpenSubKey(clsid))
            if(user!=null) throw new Exception("用户级摄像头注册冲突，未覆盖");
#endif
        bool ok=false;
        using(var k=hive.OpenSubKey(key)) {
            if(k!=null) {
                string path=k.GetValue("") as string;
                if(!String.IsNullOrEmpty(path)&&!String.Equals(path,dll,StringComparison.OrdinalIgnoreCase))
                    throw new Exception("已有其他媒体源占用此注册项，未覆盖");
                ok=!String.IsNullOrEmpty(path)&&String.Equals(k.GetValue("ThreadingModel") as string,"Both",StringComparison.OrdinalIgnoreCase);
            }
        }
        if(!Directory.Exists(folder)) return false;
        SafePath(folder);
        if(!File.Exists(dll)) return false;
        SafePath(dll);
        var hash=Hash(File.OpenRead(dll));
        if(hash!=oldHash && hash!=Hash(Payload())) throw new Exception("已有 RSMedia.dll 版本未知，未覆盖");
        return ok;
    }
    static void Register() {
        if(Registered()) return;
        Directory.CreateDirectory(folder);
        SafePath(folder);
        if(!File.Exists(dll)) {
            string tmp=Path.Combine(folder,Guid.NewGuid()+".tmp");
            try {
                using(var src=Payload()) using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)) src.CopyTo(dst);
                if(Hash(File.OpenRead(tmp))!=Hash(Payload())) throw new IOException("媒体源校验失败");
                File.Move(tmp,dll);
            } finally { File.Delete(tmp); }
        }
        using(var k=hive.CreateSubKey(key)) {
            k.SetValue("ThreadingModel","Both");
            k.SetValue("",dll);
        }
    }
    static bool TrustedDecoder(string path) {
        return File.Exists(path) && Hash(File.OpenRead(path))=="228D7A8556258DE907FDB55F36850078EBC7680B84EC30D84EA02E99BEC1D1EB";
    }
    static bool Probe(string file) {
        try {
            if(String.IsNullOrEmpty(file)||file.Length<3||file[1]!=':'||(file[2]!='\\' && file[2]!='/')||!Path.IsPathRooted(file)||!File.Exists(file)) return false;
            using(var p=Process.Start(new ProcessStartInfo(file,"-hide_banner -decoders"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
            })) {
                var stdout=p.StandardOutput.ReadToEndAsync();
                var stderr=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(6000)){p.Kill();return false;}
                return p.ExitCode==0 && stdout.Result.Contains(" h264 ");
            }
        } catch { return false; }
    }
    static string Find(string target) {
#if !SANDBOX
        var custom=Environment.GetEnvironmentVariable("RS_FFMPEG");
        if(Probe(custom)) return custom;
#endif
        if(TrustedDecoder(target) && Probe(target)) return target;
#if !SANDBOX
        var packages=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WinGet\Packages");
        try {
            foreach(var pkg in Directory.GetDirectories(packages,"Gyan.FFmpeg*"))
                foreach(var dir in Directory.GetDirectories(pkg,"ffmpeg-*")){
                    var f=Path.Combine(dir,@"bin\ffmpeg.exe");
                    if(Probe(f)) return f;
                }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        foreach(string dir in (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)+@"\ffmpeg\bin;C:\ffmpeg\bin;"+Environment.GetEnvironmentVariable("PATH")).Split(';')){
            try {
                var f=Path.Combine(dir.Trim().Trim('"'),"ffmpeg.exe");
                if(Probe(f)) return f;
            } catch(ArgumentException){}
        }
#endif
        return null;
    }
    static void Download(string source,string file) {
        var curl=Path.Combine(Environment.SystemDirectory,"curl.exe");
        string options="-q --fail --silent --show-error --location --proto =https --proto-redir =https "+
            "--connect-timeout 20 --speed-limit 1024 --speed-time 45 --max-time 1200 --max-filesize 109282242 ";
        for(int attempt=0;attempt<2;attempt++){
            var args=options+(attempt==0?"":"-C - ")+"-o \""+file+"\" "+source;
            using(var p=Process.Start(new ProcessStartInfo(curl,args){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true
            })){
                var err=p.StandardError.ReadToEndAsync();
                p.WaitForExit();
                if(p.ExitCode==0) return;
                if(attempt!=0 || !File.Exists(file) || new FileInfo(file).Length==0)
                    throw new IOException("FFmpeg 下载失败："+err.Result.Trim());
            }
        }
    }
    static string PrepareDecoder(bool install) {
        string target=Path.Combine(cache,"ffmpeg.exe"), found=Find(target);
        if(found!=null) return found;
        if(!install) throw new Exception("缺少支持 H.264 的 FFmpeg，请点一键修复");
        Directory.CreateDirectory(cache);
        string zip=Path.Combine(cache,Guid.NewGuid()+".zip"), tmp=zip+".exe";
        try {
#if OFFLINE_TEST && SANDBOX
            File.Copy(Path.Combine(root,"ff.zip"),zip);
#else
            try {
                Download(url,zip);
                if(Hash(File.OpenRead(zip))!=zipHash) throw new IOException("直连包校验失败");
            } catch(Exception) { File.Delete(zip); Download("https://gh-proxy.com/"+url,zip); }
#endif
            using(var file=File.OpenRead(zip)){
                using(var sha=SHA256.Create())
                    if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=zipHash) throw new IOException("FFmpeg 下载校验失败");
                file.Position=0;
                using(var z=new ZipArchive(file,ZipArchiveMode.Read)){
                    var e=z.GetEntry("ffmpeg-8.1.1-essentials_build/bin/ffmpeg.exe");
                    if(e==null||e.Length>200*1024*1024) throw new IOException("FFmpeg 文件异常");
                    using(var src=e.Open()) using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write)) src.CopyTo(dst);
                }
            }
            if(!TrustedDecoder(tmp) || !Probe(tmp)) throw new Exception("FFmpeg 解码器不可用");
            if(File.Exists(target)) File.Replace(tmp,target,null); else File.Move(tmp,target);
            return target;
        } finally { File.Delete(zip); File.Delete(tmp); }
    }
    static int Main(string[] args) {
        Console.OutputEncoding=new UTF8Encoding(false);
        try {
            if(args.Length!=1) return 2;
            if(args[0]=="--register"){Register();return Registered()?0:1;}
            if(args[0]!="--prepare"&&args[0]!="--resolve") return 2;
            using(var os=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                if(Int32.Parse((string)os.GetValue("CurrentBuildNumber"))<22000) throw new Exception("虚拟摄像头需要 Windows 11");
            bool install=args[0]=="--prepare";
            bool ready=Registered();
            string ff=PrepareDecoder(install);
            if(!ready && install){
#if SANDBOX
                Register();
#else
                using(var p=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--register"){
                    UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden
                })) { p.WaitForExit(); if(p.ExitCode!=0) throw new Exception("虚拟摄像头注册失败，请重试一键修复"); }
#endif
            }
            if(!Registered()) throw new Exception("缺少媒体源，请点一键修复");
            Console.WriteLine(ff);
            return 0;
        } catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
}
