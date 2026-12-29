using System;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Text;
using System.Windows.Forms;

static class UpdateTests {
    static void Assert(bool ok){if(!ok)throw new Exception("Update assertion failed");}
    static void Reject(Action f){
        try{f();}catch(InvalidDataException){return;}
        throw new Exception("Expected rejection");
    }
    public static void RunAll(bool render){
        var rows=new[]{
            new Updates.Release{tag_name="v1.9.2"},
            new Updates.Release{tag_name="v1.10.0-beta.2",prerelease=true},
            new Updates.Release{tag_name="v1.10.0-beta.11",prerelease=true},
            new Updates.Release{tag_name="v2.0.0",draft=true},
            new Updates.Release{tag_name="v3.0.0-beta.1"},
            new Updates.Release{tag_name="v3.0.0/../test"}};
        Assert(Updates.Pick(rows,false,"1.9.0")=="1.9.2"&&Updates.Pick(rows,true,"1.9.0")=="1.10.0-beta.11");
        Assert(Updates.Pick(rows,true,"1.10.0")==null&&Updates.Pick(rows,false,"1.9.2")==null);
        Assert(Updates.Allowed(new Uri(Updates.Releases))&&!Updates.Allowed(new Uri("http://github.com"))&&!Updates.Allowed(new Uri("https://github.com.example.com")));
        Reject(()=>Package.Order("1.9.0"+Environment.NewLine));
        byte[] zip;
        using(var bytes=new MemoryStream()){
            using(var archive=new ZipArchive(bytes,ZipArchiveMode.Create,true)){
                foreach(string file in Package.Files)using(var s=archive.CreateEntry(file).Open())s.WriteByte(88);
            }
            zip=bytes.ToArray();
        }
        var p=new Package{version="1.9.2",repository=Package.Repo,size=zip.Length,hash=Package.Hash(zip),files=Package.Files.ToDictionary(k=>k,k=>Package.Hash(new byte[]{88})),notes="Исправлена печать ярлыков.\nУлучшено определение двух дисков в док-станции."};
        var json=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(p));
        using(var rsa=new RSACryptoServiceProvider(2048)){
            rsa.PersistKeyInCsp=false;
            var sig=rsa.SignData(json,"SHA256");
            var verified=Package.VerifyWithKey(json,sig,rsa.ToXmlString(false));
            Reject(()=>Package.Verify(json,sig));
            Start.TestUpgrade(rsa,p,zip);
            json[1]^=1;
            Reject(()=>Package.VerifyWithKey(json,sig,rsa.ToXmlString(false)));
            verified.Unpack(zip,Path.Combine(Package.Cache,Guid.NewGuid().ToString("N")));
            zip[0]^=1;Reject(()=>verified.CheckArchive(zip));
        }
        var u=new Updates{Options=new UpdateOptions(),Offer=p,Ready=true,Status="Пакет проверен и готов к установке"};
        if(render){
            using(var w=new UpdateForm(u,true)){w.ShowInTaskbar=false;w.Opacity=0;w.Show();Application.DoEvents();w.Snapshot();w.Close();}
        }
        u.Delay(true);Assert(!u.Scheduled&&!u.Ready&&UpdateOptions.Load().Skip==p.version);
        u.SwitchChannel();Assert(UpdateOptions.Load().Skip==null);
        u.End();Console.WriteLine("Update channels, version order, settings, RSA, archive integrity and extraction OK");
    }
}
