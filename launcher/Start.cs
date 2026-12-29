using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Text;
using System.Security.Cryptography;

static partial class Start {
#if TEST
    static readonly string Root=Path.Combine(Package.Cache,Guid.NewGuid().ToString("N"));
#else
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
#endif
    static readonly string Versions=Path.Combine(Root,"versions");
    static readonly string Pointer=Path.Combine(Root,"current.txt");
    static readonly string Previous=Path.Combine(Root,"previous.txt");
    static string ReadName(string path){
        string v=Encoding.UTF8.GetString(Package.Read(path,64)).Trim();
        Package.Order(v);return v;
    }
    static string Verify(string v){
        Package.Order(v);
        string folder=Path.Combine(Versions,v);
        Package.Installed(folder,v);
        return Path.Combine(folder,"DiskCheck.App.exe");
    }
    static void Set(string file,string v){Package.Atomic(file,Encoding.ASCII.GetBytes(v));}
    static int Run(string v,bool probe){
        string app=Verify(v);
        using(var p=Process.Start(new ProcessStartInfo(app,probe?"--probe":"--managed"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(app)})){
            if(probe&&!p.WaitForExit(30000))throw new IOException("Истекло время проверки запуска.");
            p.WaitForExit();return p.ExitCode;
        }
    }
    static string Prepare(string old,bool rollback){
        Package.Safe(Root);
        if(rollback){
            string v=ReadName(Previous);
            if(Package.Order(v)>=Package.Order(old))throw new InvalidDataException("Нет более ранней версии.");
            Verify(v);return v;
        }
        var dir=Package.Cache;
        byte[] manifest=Package.Read(Path.Combine(dir,"update.json"),65536);
        byte[] signature=Package.Read(Path.Combine(dir,"update.sig"),1024);
        var pkg=Package.Verify(manifest,signature);
        if(Package.Order(pkg.version)<=Package.Order(old))throw new InvalidDataException("Понижение версии заблокировано.");
        if(File.Exists(Path.Combine(Root,"highest.txt"))&&Package.Order(pkg.version)<=Package.Order(ReadName(Path.Combine(Root,"highest.txt"))))
            throw new InvalidDataException("Эта версия уже отменена. Дождитесь следующего выпуска.");
        byte[] zip=Package.Read(Path.Combine(dir,Package.Archive),pkg.size);
        pkg.CheckArchive(zip);
        string target=Path.Combine(Versions,pkg.version);
        if(!Directory.Exists(target)){
            Package.Safe(Versions);
            string staging=Path.Combine(Versions,".stage-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            pkg.Unpack(zip,staging);
            Package.Atomic(Path.Combine(staging,"update.json"),manifest);
            Package.Atomic(Path.Combine(staging,"update.sig"),signature);
            Package.Installed(staging,pkg.version);
            Directory.Move(staging,target);
        }
        Verify(pkg.version);return pkg.version;
    }
    static void Notify(string msg){MessageBox.Show(msg,"DiskCheck",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    static void Restore(string old,string failed){
        Verify(old);Set(Pointer,old);
        Notify("Версия "+failed+" не запустилась. Восстановлена версия "+old+".");
    }
    static string Switch(string current,bool back,Func<string,bool,int> run){
        string next=Prepare(current,back);
        if(run(next,true)!=0)throw new IOException("Новая версия не прошла проверку запуска. Текущая версия сохранена.");
        if(!back)Set(Previous,current);
        Set(Path.Combine(Root,"highest.txt"),back?current:next);
        Set(Pointer,next);
        return next;
    }
    static int Loop(){
        string current=ReadName(Pointer);
        for(;;){
            var timer=Stopwatch.StartNew();
            int exit;
            try{exit=Run(current,false);}catch(Exception){
                if(!File.Exists(Previous))throw;
                string backup=ReadName(Previous);
                if(Package.Order(backup)>=Package.Order(current))throw;
                Restore(backup,current);current=backup;continue;
            }
            if(exit!=19&&exit!=20&&exit!=21){
                if(exit!=0&&timer.Elapsed.TotalSeconds<20&&File.Exists(Previous)){
                    string backup=ReadName(Previous);
                    if(Package.Order(backup)<Package.Order(current)){Restore(backup,current);current=backup;continue;}
                }
                return exit;
            }
            current=Switch(current,exit==21,Run);
            if(exit==20)return 0;
        }
    }
    [STAThread] static int Main(string[] args){
        try{
            if(args.Length==1&&args[0]=="--verify")return Run(ReadName(Pointer),true);
            using(var gate=new Mutex(false,@"Global\DiskCheck.Updates.1.9")){
                bool owned;
                try{owned=gate.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
                if(!owned){Notify("DiskCheck уже запущен. Перейдите к открытому окну.");return 0;}
                try{return Loop();}finally{gate.ReleaseMutex();}
            }
        }catch(Exception e){
            if(args.Length==0)Notify("Операция отменена. "+e.GetBaseException().Message);
            return 1;
        }
    }
}
