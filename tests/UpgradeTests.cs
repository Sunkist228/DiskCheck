using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

static partial class Start {
    static void Check(bool success){if(!success)throw new Exception("Update transaction failed");}
    static void Stage(RSACryptoServiceProvider rsa,string dir,Package data){
        var json=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
        Package.Atomic(Path.Combine(dir,"update.json"),json);
        Package.Atomic(Path.Combine(dir,"update.sig"),rsa.SignData(json,"SHA256"));
    }
    public static void TestUpgrade(RSACryptoServiceProvider rsa,Package update,byte[] zip){
        string next=update.version,old="1.9.0";
        Package.FixtureKey=rsa.ToXmlString(false);
        try{
            var folder=Path.Combine(Versions,old);
            update.Unpack(zip,folder);
            update.version=old;Stage(rsa,folder,update);Set(Pointer,old);
            update.version=next;Stage(rsa,Package.Cache,update);
            Package.Atomic(Path.Combine(Package.Cache,Package.Archive),zip);
            bool probed=false;
            try{Switch(old,false,(v,probe)=>{probed=probe;return 1;});}catch(IOException){}
            Check(probed&&ReadName(Pointer)==old&&!File.Exists(Previous));
            Check(Switch(old,false,(v,probe)=>probe&&v==next?0:1)==next);
            Check(ReadName(Pointer)==next&&ReadName(Previous)==old);
            Check(Switch(next,true,(v,probe)=>probe&&v==old?0:1)==old);
            Check(ReadName(Pointer)==old);
            bool refused=false;
            try{Prepare(old,false);}catch(InvalidDataException){refused=true;}
            Check(refused);
            Console.WriteLine("Failed probe, atomic version switch, rollback and replay rejection OK");
        }finally{Package.FixtureKey=null;}
    }
}
