using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;

sealed class UpdateOptions {
    public bool Check{get;set;}
    public bool Background{get;set;}
    public bool OnExit{get;set;}
    public bool Beta{get;set;}
    public string Skip{get;set;}
    public long Checked{get;set;}
    public long Later{get;set;}
    public UpdateOptions(){Check=Background=true;}
    static string FileName{get{return Path.Combine(Package.Cache,"settings.json");}}
    public static UpdateOptions Load(){
        try{return new JavaScriptSerializer().Deserialize<UpdateOptions>(Encoding.UTF8.GetString(Package.Read(FileName,4096)))??new UpdateOptions();}catch{return new UpdateOptions();}
    }
    public void Save(){Package.Atomic(FileName,Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this)));}
}
sealed class Updates {
    public static Updates Instance;
    public const string Releases="https://github.com/"+Package.Repo+"/releases";
    public UpdateOptions Options=UpdateOptions.Load();
    public Package Offer;
    public string Status="Проверка ещё не выполнялась";
    public bool Busy,Ready,Scheduled;
    public int Exit;
    public event Action Changed;
    public string Rollback;
    public readonly string Current=Package.Current;
    readonly string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\.."));
    readonly Timer daily=new Timer{Interval=60000};
    public Updates(){
        try{
            string previous=File.ReadAllText(Path.Combine(root,"previous.txt")).Trim();
            if(Package.Order(previous)<Package.Order(Current))Rollback=previous;
        }catch{}
        daily.Tick+=delegate{Automatic();};
    }
    public void Start(){
        // A verified download remains usable offline after the application closes.
        if(Options.Later<=DateTime.UtcNow.Ticks)try{
            string path=Package.Cache;
            var c=new Candidate{Manifest=Package.Read(Path.Combine(path,"update.json"),65536),Signature=Package.Read(Path.Combine(path,"update.sig"),1024)};
            c.Data=Package.Verify(c.Manifest,c.Signature);
            string v=c.Data.version;
            if(v!=Options.Skip&&(Options.Beta||!v.Contains("-beta."))&&Package.Order(v)>Package.Order(Floor())){
                c.Data.CheckArchive(Package.Read(Path.Combine(path,Package.Archive),c.Data.size));
                candidate=c;Offer=c.Data;Ready=true;Scheduled=Options.OnExit;
                Status="Пакет проверен и готов к установке";Notify();
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.Cryptography.CryptographicException){}
        catch(InvalidDataException){}
        daily.Start();Automatic();
    }
    public void End(){daily.Dispose();}
    void Automatic(){
        if(!Options.Check||Busy||Scheduled||Options.Later>DateTime.UtcNow.Ticks)return;
        if(DateTime.UtcNow.Ticks-Options.Checked>=TimeSpan.TicksPerDay)Check(false);
    }
    public void Notify(){if(Changed!=null)Changed();}
    public void Save(){
        try{Options.Save();}catch(Exception e){Status="Настройки не сохранены. "+e.Message;}
        Notify();
    }
    public void Delay(bool skip){
        if(skip&&Offer!=null)Options.Skip=Offer.version;
        Options.Later=skip?0:DateTime.UtcNow.AddDays(1).Ticks;
        Offer=null;Scheduled=Ready=false;Status=skip?"Выпуск пропущен":"Напомним завтра";Save();
    }
    public void SwitchChannel(){
        Options.Skip=null;Options.Later=Options.Checked=0;Offer=null;Scheduled=Ready=false;Status="Канал изменён";Save();
    }
    public static bool Allowed(Uri u){
        string h=u.IdnHost.ToLowerInvariant();
        return u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&(h=="api.github.com"||h=="github.com"||h=="release-assets.githubusercontent.com"||h=="objects.githubusercontent.com");
    }
    static byte[] Get(string url,int max){
        var uri=new Uri(url);
        for(int i=0;i<5;i++){
            if(!Allowed(uri))throw new InvalidDataException("Переход вне GitHub заблокирован.");
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect=false;req.Timeout=req.ReadWriteTimeout=20000;
            req.UserAgent="DiskCheck/"+Package.Current;
            using(var res=(HttpWebResponse)req.GetResponse()){
                if((int)res.StatusCode>=300&&(int)res.StatusCode<400){
                    uri=new Uri(uri,res.Headers["Location"]);continue;
                }
                if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>max)throw new IOException("Недопустимый ответ GitHub.");
                using(var stream=res.GetResponseStream())using(var buffer=new MemoryStream()){
                    var block=new byte[32768];int n;
                    while((n=stream.Read(block,0,block.Length))>0){
                        if(buffer.Length+n>max)throw new IOException("Превышен размер файла.");
                        buffer.Write(block,0,n);
                    }
                    return buffer.ToArray();
                }
            }
        }
        throw new IOException("Слишком много перенаправлений.");
    }
    public class Release {
        public string tag_name{get;set;}
        public bool prerelease{get;set;}
        public bool draft{get;set;}
    }
    public static string Pick(Release[] rows,bool beta,string floor){
        return rows.Where(r=>r!=null&&!r.draft&&r.tag_name!=null&&r.tag_name.StartsWith("v")&&
            Package.Pattern.IsMatch(r.tag_name.Substring(1))&&r.prerelease==r.tag_name.Contains("-beta.")&&(beta||!r.prerelease))
            .Select(r=>r.tag_name.Substring(1)).Where(v=>Package.Order(v)>Package.Order(floor))
            .OrderByDescending(Package.Order).FirstOrDefault();
    }
    static string Asset(string version,string name){
        Package.Order(version);
        return Releases+"/download/v"+version+"/"+name;
    }
    sealed class Candidate {
        public Package Data;
        public byte[] Manifest,Signature;
    }
    Candidate candidate;
    string Floor(){
        string floor=Current;
        string highest=Path.Combine(root,"highest.txt");
        if(File.Exists(highest)){
            string v=File.ReadAllText(highest).Trim();
            if(Package.Order(v)>Package.Order(floor))floor=v;
        }
        return floor;
    }
    Candidate Find(bool beta,string skip){return FindAbove(beta,skip,Floor());}
    static Candidate FindAbove(bool beta,string skip,string floor){
        string json=Encoding.UTF8.GetString(Get("https://api.github.com/repos/"+Package.Repo+"/releases?per_page=50",2*1024*1024));
        string selected=Pick(new JavaScriptSerializer().Deserialize<Release[]>(json),beta,floor);
        if(selected==null||selected==skip)return null;
        var c=new Candidate{Manifest=Get(Asset(selected,"update.json"),65536),Signature=Get(Asset(selected,"update.sig"),1024)};
        c.Data=Package.Verify(c.Manifest,c.Signature);
        if(c.Data.version!=selected)throw new InvalidDataException("Версия не соответствует тегу.");
        return c;
    }
#if TEST
    public static void TestFeed(){
        // Use the very first HTTP request of a fresh .NET Framework process.
        FindAbove(false,null,"9999.9999.9999");
        Console.WriteLine("GitHub release feed reached with the built-in client");
    }
    public static void TestPublished(){
        var c=FindAbove(Package.Current.Contains("-beta."),null,"0.0.0");
        if(c==null||c.Data.version!=Package.Current)throw new IOException("Current release not found");
        Fetch(c);
        c.Data.Unpack(Package.Read(Path.Combine(Package.Cache,Package.Archive),c.Data.size),
            Path.Combine(Package.Cache,Guid.NewGuid().ToString("N")));
        Console.WriteLine("Public GitHub release v"+c.Data.version+" verified via DiskCheck");
    }
#endif
    static void Fetch(Candidate c){
        string dir=Package.Cache;
        string path=Path.Combine(dir,Package.Archive);
        byte[] zip=null;
        if(File.Exists(path))try{zip=Package.Read(path,c.Data.size);c.Data.CheckArchive(zip);}catch{zip=null;}
        if(zip==null){
            zip=Get(Asset(c.Data.version,Package.Archive),c.Data.size);
            c.Data.CheckArchive(zip);Package.Atomic(path,zip);
        }
        Package.Atomic(Path.Combine(dir,"update.json"),c.Manifest);
        Package.Atomic(Path.Combine(dir,"update.sig"),c.Signature);
    }
    public async void Check(bool manual){
        if(Busy||Scheduled)return;
        Busy=true;Status="Проверяем GitHub Releases…";Notify();
        bool found=false;
        try{
            bool beta=Options.Beta;string skip=manual?null:Options.Skip;
            var fresh=await Task.Run(()=>Find(beta,skip));
            candidate=fresh;Offer=fresh==null?null:fresh.Data;Ready=false;
            if(manual){Options.Skip=null;Options.Later=0;}
            Status=Offer==null?"Новых доступных версий нет":"Доступна версия "+Offer.version;
            found=Offer!=null;
            Options.Checked=DateTime.UtcNow.Ticks;
        }catch(Exception e){
            Status="Проверка не удалась. "+e.GetBaseException().Message;
            Options.Checked=DateTime.UtcNow.Ticks-TimeSpan.TicksPerDay+TimeSpan.TicksPerHour;
        }finally{Busy=false;Save();}
        if(found&&(Options.Background||Options.OnExit))Download(Options.OnExit);
    }
    public async void Download(bool schedule){
        if(Busy||candidate==null||Offer==null)return;
        Busy=true;Status="Загрузка и проверка подписи…";Notify();
        try{
            Candidate c=candidate;
            await Task.Run(()=>Fetch(c));
            Ready=true;Scheduled=schedule;
            Status="Пакет проверен и готов к установке";
        }catch(Exception e){Scheduled=Ready=false;Status="Загрузка не удалась. "+e.GetBaseException().Message;}
        finally{Busy=false;Notify();}
    }
    public void OpenHistory(){
        try{Process.Start(new ProcessStartInfo(Releases){UseShellExecute=true});}
        catch{MessageBox.Show(Releases,"История изменений");}
    }
    public void Show(Form parent,bool busy){
        using(var form=new UpdateForm(this,busy))form.ShowDialog(parent);
    }
}
