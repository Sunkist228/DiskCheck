using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

sealed class Package {
    public const string Repo="Sunkist228/DiskCheck";
    public const string Archive="DiskCheck-Package.zip";
    public static readonly string[] Files={"DiskCheck.App.exe","Readme.txt","smartmontools/bin/smartctl.exe","smartmontools/doc/COPYING.txt","smartmontools/doc/README.txt","smartmontools/doc/smartctl.8.html","smartmontools/smartmontools-7.5.tar.gz"};
    public string version{get;set;}
    public string repository{get;set;}
    public string notes{get;set;}
    public string hash{get;set;}
    public int size{get;set;}
    public Dictionary<string,string> files{get;set;}
    public static readonly Regex Pattern=new Regex(@"\A(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})(?:-beta\.([1-9]\d{0,3}))?\z",RegexOptions.CultureInvariant|RegexOptions.ECMAScript);
    public static Version Order(string value){
        var m=Pattern.Match(value??"");if(!m.Success)throw new InvalidDataException("Неверная версия.");
        return new Version(int.Parse(m.Groups[1].Value),int.Parse(m.Groups[2].Value),int.Parse(m.Groups[3].Value),m.Groups[4].Success?int.Parse(m.Groups[4].Value):10000);
    }
    public static string Current{get{return Resource("diskcheck.version").Trim();}}
    static string Resource(string name){
        using(var reader=new StreamReader(typeof(Package).Assembly.GetManifestResourceStream(name)))return reader.ReadToEnd();
    }
    public static string Hash(byte[] bytes){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
    }
    public static byte[] Read(string file,int max){
        using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(f.Length<1||f.Length>max)throw new InvalidDataException("Неверный размер файла.");
            using(var br=new BinaryReader(f))return br.ReadBytes((int)f.Length);
        }
    }
    public static void Safe(string path){
#if !TEST
        if(!Path.IsPathRooted(path)||path.StartsWith(@"\\")||!string.Equals(Path.GetPathRoot(path),Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase))
            throw new IOException("Для обновления перенесите DiskCheck на системный диск.");
#endif
        NoLinks(path);
    }
    static void NoLinks(string path){
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent){
            if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Каталог перенаправлен.");
        }
    }
    public static string Cache {
        get{
#if TEST
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-updates");
#else
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DiskCheck","Updates");
#endif
            Safe(path);Directory.CreateDirectory(path);return path;
        }
    }
    public static void Atomic(string target,byte[] content){
        Safe(Path.GetDirectoryName(target));
        string part=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(content,0,content.Length);f.Flush(true);}
        if(File.Exists(target))File.Replace(part,target,null);else File.Move(part,target);
    }
#if TEST
    internal static string FixtureKey;
#endif
    public static Package Verify(byte[] body,byte[] signature){
#if TEST
        if(FixtureKey!=null)return VerifyWithKey(body,signature,FixtureKey);
#endif
        return VerifyWithKey(body,signature,Resource("diskcheck.public"));
    }
    internal static Package VerifyWithKey(byte[] body,byte[] signature,string key){
        if(body.Length>65536||signature.Length>1024)throw new InvalidDataException();
        using(var rsa=RSA.Create()){
            rsa.FromXmlString(key);
            if(!rsa.VerifyData(body,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
                throw new InvalidDataException("Подпись выпуска не подтверждена.");
        }
        var p=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=6}.Deserialize<Package>(Encoding.UTF8.GetString(body));
        if(p==null||p.repository!=Repo||p.files==null||p.files.Count!=Files.Length||!Files.All(f=>p.files.ContainsKey(f))||
           p.size<=0||p.size>32*1024*1024||p.notes==null||p.notes.Length>8000||!Regex.IsMatch(p.hash??"",@"\A[A-F0-9]{64}\z"))
            throw new InvalidDataException("Некорректное описание выпуска.");
        Order(p.version);
        return p;
    }
    public void CheckArchive(byte[] zip){
        if(zip.Length!=size||Hash(zip)!=hash)throw new InvalidDataException("SHA-256 пакета не совпадает. Установка отменена.");
    }
    public void Unpack(byte[] zip,string folder){
        CheckArchive(zip);
        using(var input=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read)){
            if(input.Entries.Count!=Files.Length||input.Entries.Sum(e=>e.Length)>64*1024*1024)throw new InvalidDataException();
            foreach(string name in Files){
                var item=input.Entries.Single(e=>e.FullName==name);
                byte[] data;
                using(var raw=item.Open())using(var br=new BinaryReader(raw)){
                    data=br.ReadBytes((int)item.Length);
                    if(raw.ReadByte()!=-1||Hash(data)!=files[name])throw new InvalidDataException("Нарушена целостность "+name);
                }
                string dest=Path.Combine(folder,name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write))f.Write(data,0,data.Length);
            }
        }
    }
    public static Package Installed(string folder,string expected){
        NoLinks(folder);
        var p=Verify(Read(Path.Combine(folder,"update.json"),65536),Read(Path.Combine(folder,"update.sig"),1024));
        if(p.version!=expected)throw new InvalidDataException("Несовпадение версии.");
        foreach(string name in Files){
            var file=Path.Combine(folder,name);
            NoLinks(Path.GetDirectoryName(file));
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0||Hash(Read(file,32*1024*1024))!=p.files[name])throw new InvalidDataException("Изменён файл "+name);
        }
        return p;
    }
}
