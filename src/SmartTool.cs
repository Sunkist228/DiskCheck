using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;

static partial class SmartTool {
    const string Hash="B5DB94E5082C042BE44994B7A4FA8F7B5C8E713B2AB1C9A560D8F7A7995EA27D";
    static object At(object node,params string[] path){
        foreach(var key in path){
            var obj=node as Dictionary<string,object>;
            if(obj==null||!obj.TryGetValue(key,out node))return null;
        }
        return node;
    }
    static string Str(object node,params string[] path){
        var s=At(node,path) as string;
        return s==null?null:Regex.Replace(s,@"[\p{C}\s]+"," ").Trim();
    }
    static long Number(object node,params string[] path){
        long n;return Int64.TryParse(Convert.ToString(At(node,path)),out n)?n:-1;
    }
    static string Id(string s){return Regex.Replace((s??"").ToUpperInvariant(),"[^A-Z0-9]","");}
    static bool Matches(Disk d,object data){
        string a=Id(d.Model),b=Id(Str(data,"model_name")),sn=Id(Str(data,"serial_number"));
        bool model=Math.Min(a.Length,b.Length)>=6&&(a.Contains(b)||b.Contains(a));
        return d.Size>0&&Number(data,"user_capacity","bytes")==d.Size&&(model||sn.Length>=5&&sn==Id(d.Serial));
    }
    internal static bool Merge(Disk d,Smart s,string json,string protocol){
        var data=ParseJson(json);
        long status=Number(data,"smartctl","exit_status");
        if(status<0||(status&3)!=0){s.Source="SMART через USB недоступен ("+protocol+")";return false;}
        string serial=Str(data,"serial_number"),model=Str(data,"model_name");
        long bytes=Number(data,"user_capacity","bytes");
        string a=Id(d.Model),b=Id(model);
        bool matchModel=Math.Min(a.Length,b.Length)>=6&&(a.Contains(b)||b.Contains(a));
        bool matchSerial=Id(serial).Length>=5&&Id(d.Serial)==Id(serial);
        if(!Matches(d,data)){
            s.Source="smartctl — нет подтверждения модели и ёмкости. Ответ исключён.";
            if(bytes>0&&bytes!=d.Size||!matchSerial&&a.Length>=6&&b.Length>=6&&!matchModel)s.Conflict=true;
            return false;
        }
        object pass=At(data,"smart_status","passed");
        var table=At(data,"ata_smart_attributes","table") as object[];
        if(!(pass is bool)&&(table==null||table.Length==0)&&At(data,"nvme_smart_health_information_log")==null){
            s.Source="smartctl — нет SMART в ответе "+protocol;return false;
        }
        s.Protocol=protocol;
        Media(s,data,table);
        var attrs=new Dictionary<int,long>();var normal=new Dictionary<int,string>();
        if(table!=null)foreach(var row in table){
            int id=(int)Number(row,"id");long raw=Number(row,"raw","value");
            if(id<=0||id>=255||raw<0||attrs.ContainsKey(id))continue;
            string formatted;
            long first;
            if(id==196&&s.RawText.TryGetValue(id,out formatted)&&formatted.Contains(" (")&&Int64.TryParse(formatted.Split(' ')[0],out first)&&first>=0)raw=first;
            attrs[id]=raw;
            normal[id]=Number(row,"value").ToString().PadLeft(6)+"    "+Number(row,"worst").ToString().PadLeft(6);
        }
        s.Source="smartctl 7.5 / "+protocol+" / "+model+" / S/N "+(serial??"—");
        if(s.ToolSerial!=null&&!String.IsNullOrWhiteSpace(serial)&&Id(s.ToolSerial)!=Id(serial))s.Conflict=true;
        if(s.ToolModel!=null&&!String.IsNullOrWhiteSpace(model)&&Id(s.ToolModel)!=Id(model))s.Conflict=true;
        if(!String.IsNullOrWhiteSpace(model))s.ToolModel=model;
        s.ToolSerial=String.IsNullOrWhiteSpace(serial)?null:serial;
        if(pass is bool){
            if(s.Prediction&&s.Warning==(bool)pass)s.Conflict=true;
            s.Prediction=true;s.Warning|=!(bool)pass;
        }
        if((status&24)!=0){s.Prediction=true;s.Warning=true;}
        s.PastThreshold|=(status&32)!=0;
        s.PartialTool|=(status&4)!=0;
        foreach(var p in attrs){
            long old;
            if(s.Attr.TryGetValue(p.Key,out old)&&old!=p.Value&&new[]{5,197,198,199}.Contains(p.Key)){
                s.Conflict=true;
                s.Source+=" / ATA "+p.Key.ToString("X2")+" Windows "+old+", smartctl "+p.Value;
                if(old>p.Value)continue;
            }
            s.Attr[p.Key]=p.Value;s.Normal[p.Key]=normal[p.Key];
        }
        long temp=Number(data,"temperature","current"),hours=Number(data,"power_on_time","hours");
        if(hours>=0)s.Hours=hours.ToString();
        if(temp>0&&temp<=125)s.Temp=temp.ToString();
        return true;
    }
    internal static string Execute(string path,string args){
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create()){
            if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=Hash)throw new IOException("Версия smartctl не прошла проверку.");
            var info=new ProcessStartInfo(path,args){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
            using(var child=Process.Start(info)){
                var json=child.StandardOutput.ReadToEndAsync();var errors=child.StandardError.ReadToEndAsync();
                if(!child.WaitForExit(15000)){
                    try{child.Kill();child.WaitForExit(2000);}catch(InvalidOperationException){}
                    throw new TimeoutException("smartctl не ответил за 15 секунд.");
                }
                if(!json.Wait(2000)||!errors.Wait(2000))throw new TimeoutException("Вывод smartctl недоступен.");
                return json.Result;
            }
        }
    }
    public static Smart Read(Disk d,Smart s){
        s.WindowsHours=s.Hours;
        try{
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"smartmontools","bin","smartctl.exe");
            if(!File.Exists(exe))exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"smartmontools","bin","smartctl.exe");
            if(!File.Exists(exe)){
                if(d.UsbModel=="152D:2352")return new Smart{Conflict=true,Source="Для раздельного SMART JMicron нужна папка smartmontools рядом с DiskCheck."};
                s.Source="smartctl 7.5 не найден. Доступны только данные Windows.";return s;
            }
            if(d.Number<0||d.Number>255){s.Source="Номер диска вне диапазона smartctl.";return s;}
            if(d.UsbModel=="152D:2352")s=new Smart();
            Func<string,string> probe=protoName=>Execute(exe,"-j -i -H -A -d "+protoName+" /dev/pd"+d.Number);
            foreach(string proto in new[]{"auto","sat"}){
                string json=probe(proto);
                if(proto=="auto"&&Dual(json)){
                    s=new Smart{Conflict=true};
                    return Ports(d,probe);
                }
                if(Merge(d,s,json,proto)){
                    if(s.Nvme||s.Attr.Count>0||proto=="sat"||Str(ParseJson(json),"device","protocol")=="NVMe")break;
                    string saved=s.Source;
                    if(!Merge(d,s,Execute(exe,"-j -i -H -A -d sat /dev/pd"+d.Number),"sat"))s.Source=saved+" / ATA недоступны";
                    break;
                }
                if(s.Conflict)return new Smart{Conflict=true,Source=s.Source};
                if(proto=="auto"&&Str(ParseJson(json),"device","protocol")=="NVMe")break;
            }
        }catch(Exception e){
            if(d.UsbModel=="152D:2352")s=new Smart{Conflict=true};
            s.Source="smartctl недоступен. "+e.GetBaseException().Message;
        }
        if(d.UsbModel=="152D:2352"&&s.ToolSerial==null)return new Smart{Conflict=true,Source="Не удалось привязать SMART JMicron к диску. "+s.Source};
        return s;
    }
}
