using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

sealed partial class Smart {
    public string ToolModel;
}

sealed partial class Run {
    public string TrendSummary="Сравнение при сохранении";
    public bool TrendWarning,TrendLinkWarning;
    internal string TrendDetails;

    // Load only on the worker, before grading and writing the final report. A history
    // read failure must never prevent this report from being saved.
    internal void PrepareTrends(Func<string[]> load){
        TrendWarning=TrendLinkWarning=false;
        var current=TrendSnapshot.Capture(this);
        if(current==null){
            TrendSummary="Нет подтверждённой пары замеров SMART";
            TrendDetails="Для сравнения нужен завершённый тест без ошибок чтения. Модель и S/N накопителя должны совпадать в двух ответах smartctl до и после теста. Неполные ответы, конфликты и номер USB-адаптера исключены.";
            return;
        }
        try{
            var history=load().Select(TrendSnapshot.Parse)
                .Where(h=>h!=null&&h.Id!=ReportId&&h.End<=Date.ToUniversalTime()&&current.Matches(h))
                .OrderByDescending(h=>h.End).ToArray();
            TrendDetails=current.Compare(this,history);
        }catch(Exception){
            TrendWarning=TrendLinkWarning=false;
            TrendSummary="Не удалось прочитать историю";
            TrendDetails=TrendSummary+".";
        }
        TrendDetails+="\r\n\r\n"+current.Record();
    }
}

// Only this versioned section is used as input. Earlier reports may show the
// USB bridge serial in place of the drive serial and remain display-only.
sealed class TrendSnapshot {
    const string Marker="\nСнимок SMART v1    ";
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    public string Id;
    public DateTime End;
    string serial,model,kind,wearSource,writeUnit,profile;
    long size;
    double rate,p99;
    readonly Dictionary<string,long> values=new Dictionary<string,long>();
    static readonly string[] counters={"05","C5","C6","NVMe","C7","Used","Spare","Written"};
    static readonly string[] captions={"ATA 05","ATA C5","ATA C6","Ошибки носителя NVMe","ATA C7 (соединение)","Износ SSD, %","Резерв NVMe, %","Записано хостом"};

    static bool ValidId(string value){
        if(String.IsNullOrWhiteSpace(value))return false;
        string id=new string(value.Where(Char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return id.Length>=5&&id.Distinct().Count()>1&&
            !new[]{"UNKNOWN","NOSERIAL","NOSERIALNUMBER","DEFAULT","DEFAULTSTRING","NOTAVAILABLE","TOBEFILLEDBYOEM",
                "UNSPECIFIED","SERIALNUMBER","0123456789","123456789"}.Contains(id);
    }
    public static TrendSnapshot Capture(Run t){
        var a=t.Health;var z=t.After;
        if(!t.Complete||t.Fatal!=null||t.Cancelled||t.Processed!=t.Plan.Count||t.Done!=t.Plan.Bytes||
           t.Errors+t.RecheckErrors!=0||t.DuplicateSmart!=null||t.SourceConflict||
           a==null||z==null||!a.Available||!z.Available||a.PartialTool||z.PartialTool||
           !ValidId(z.ToolSerial)||a.ToolSerial!=z.ToolSerial||!ValidId(z.ToolModel)||a.ToolModel!=z.ToolModel||
           a.Kind!=z.Kind)return null;
        var s=new TrendSnapshot{Id=t.ReportId,End=(t.Ended??t.Date).ToUniversalTime(),serial=z.ToolSerial,
            model=z.ToolModel,size=t.Disk.Size,kind=z.Kind};
        if(z.Nvme){
            if(z.MediaErrors>=0)s.values["NVMe"]=z.MediaErrors;
            if(z.Spare>=0)s.values["Spare"]=z.Spare;
        }else foreach(int id in new[]{5,197,198,199}){
            long raw;
            if(z.Typical(id)&&z.Attr.TryGetValue(id,out raw)&&raw>=0)s.values[id.ToString("X2")]=raw;
        }
        if(z.Ssd&&z.Used>=0&&!String.IsNullOrWhiteSpace(z.WearSource)){
            s.values["Used"]=z.Used;s.wearSource=z.WearSource;
        }
        if(z.Ssd&&z.WrittenBytes>=0&&!String.IsNullOrWhiteSpace(z.WriteUnit)){
            s.values["Written"]=z.WrittenBytes;s.writeUnit=z.WriteUnit;
        }
        // Auto can finish with full coverage in a different order. Only compare
        // strictly sequential solo passes with a known negotiated USB speed.
        var d=t.Disk;
        if((t.Kind==TestMode.Full||t.Kind==TestMode.Deep)&&!t.Paired&&t.Dock==null&&t.Shared.Requests==0&&!t.Plan.Partial&&
           t.Done==d.Size&&t.Linear.Requests==t.Plan.Count&&
           !String.IsNullOrWhiteSpace(d.Link)&&!String.IsNullOrWhiteSpace(d.BridgeId)){
            s.rate=t.Rate;s.p99=t.Linear.P(99);
            // Do not expose the Windows device instance path in shared reports.
            string key=String.Join("\n",t.Kind.ToString(),t.Plan.Unit.ToString(Inv),d.Sector.ToString(Inv),
                d.PhysicalSector.ToString(Inv),d.Firmware,d.Link,d.UsbModel,d.BridgeId,z.Protocol);
            using(var hash=SHA256.Create())s.profile=Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(key)));
        }
        return s;
    }
    public bool Matches(TrendSnapshot other){
        return serial==other.serial&&model==other.model&&size==other.size&&kind==other.kind;
    }
    string DateLabel{get{return End.ToLocalTime().ToString("dd.MM.yyyy HH:mm",Inv);}}
    static string Latency(double v){return v>1000?">1000":v.ToString("0.0");}
    public string Compare(Run t,TrendSnapshot[] history){
        if(history.Length==0){
            t.TrendSummary="Нет предыдущего подтверждённого замера";
            return "В последних 200 отчётах нет предыдущего снимка с теми же моделью, S/N, ёмкостью и типом накопителя.";
        }
        var b=new StringBuilder();var prev=history[0];
        b.AppendLine("Предыдущий замер от "+prev.DateLabel+". Сопоставлены показания после тестов.");
        string change=null,alert=null;
        int compared=0;
        for(int i=0;i<counters.Length;i++){
            string key=counters[i];long before,now;
            if(!values.TryGetValue(key,out now)||!prev.values.TryGetValue(key,out before)||
               key=="Used"&&wearSource!=prev.wearSource||key=="Written"&&writeUnit!=prev.writeUnit)continue;
            compared++;
            if(key=="Written"){
                b.AppendLine(captions[i]+"    "+Fmt.Size(before)+" → "+Fmt.Size(now)+
                    (now==before?"":now>before?"    (+"+Fmt.Size(now-before)+")":"    (счётчик уменьшился)"));
                if(now!=before&&change==null)change=now>before?"Записано хостом +"+Fmt.Size(now-before):"Счётчик записи уменьшился";
                continue;
            }
            string pair=captions[i]+"    "+before+" → "+now;
            b.AppendLine(pair+(now==before?"":"    ("+(now-before).ToString("+0;-0")+")"));
            if(now!=before&&change==null)change=pair;
            if(key=="C7"&&now>before)t.TrendLinkWarning=true;
            if(now>before&&key!="Used"&&key!="Spare"&&alert==null)alert=pair;
        }
        t.TrendWarning=alert!=null;
        t.TrendSummary=compared==0?"Нет общих показателей SMART":
            (alert!=null?"Рост "+alert:change??"Сопоставимые показатели SMART без изменений")+" с "+prev.End.ToLocalTime().ToString("dd.MM.yyyy",Inv);
        if(compared==0)b.AppendLine(t.TrendSummary+".");
        if(t.TrendWarning)b.AppendLine("Проверьте рост счётчиков. По двум замерам нельзя определить момент изменения.");
        var perf=profile==null?null:history.FirstOrDefault(h=>h.profile==profile);
        if(perf==null)b.Append("Скорость и P99 сравниваются при двух одиночных проходах по всему диску в одном режиме («Полный» или «Глубокий»), с тем же размером блока, USB-адаптером и известной скоростью USB.");
        else{
            b.AppendLine("Сравнение с одиночным проходом от "+perf.DateLabel+" при одинаковых параметрах чтения и USB.");
            b.AppendLine("Средняя скорость, МБ/с    "+perf.rate.ToString("0.0")+" → "+rate.ToString("0.0"));
            b.AppendLine("P99 подряд, мс    "+Latency(perf.p99)+" → "+Latency(p99));
            b.Append("Фоновая нагрузка может различаться. Изменение скорости и P99 само по себе не влияет на категорию.");
        }
        return b.ToString();
    }

    public string Record(){
        var b=new StringBuilder();
        b.AppendLine(Marker.Substring(1)+End.ToString("O",Inv));
        b.AppendLine("Модель smartctl    "+model);
        b.AppendLine("S/N smartctl    "+serial);
        b.AppendLine("Ёмкость, байт    "+size.ToString(Inv));
        b.AppendLine("Тип устройства    "+kind);
        if(wearSource!=null)b.AppendLine("Источник износа    "+wearSource);
        if(writeUnit!=null)b.AppendLine("Единица записи    "+writeUnit);
        b.AppendLine("Значения SMART    "+String.Join(" ",counters.Where(values.ContainsKey).Select(k=>k+"="+values[k].ToString(Inv))));
        if(profile!=null){
            b.AppendLine("Код условий чтения    "+profile);
            b.AppendLine("МБ/с и P99 в мс    "+rate.ToString("0.000",Inv)+" "+(p99>1000?">1000":p99.ToString("0.0",Inv)));
        }
        return b.ToString().TrimEnd();
    }
    public static TrendSnapshot Parse(string text){
        if(String.IsNullOrEmpty(text)||!text.StartsWith("DiskCheck ",StringComparison.Ordinal))return null;
        int start=text.LastIndexOf(Marker,StringComparison.Ordinal);
        if(start<0||text.IndexOf(Marker,StringComparison.Ordinal)!=start)return null;
        string section=text.Substring(start+1);
        Func<string,string> field=key=>Archive.Field(section,key);
        var s=new TrendSnapshot{Id=field("Код проверки"),model=field("Модель smartctl"),serial=field("S/N smartctl"),
            kind=field("Тип устройства"),wearSource=field("Источник износа"),writeUnit=field("Единица записи")};
        Guid code;
        if(!Guid.TryParseExact(s.Id,"N",out code)||
            !DateTime.TryParseExact(field("Снимок SMART v1"),"O",Inv,DateTimeStyles.RoundtripKind,out s.End)||s.End.Kind!=DateTimeKind.Utc||
            !Int64.TryParse(field("Ёмкость, байт"),NumberStyles.None,Inv,out s.size)||s.size<=0)return null;
        foreach(string pair in field("Значения SMART").Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)){
            string[] kv=pair.Split('=');long n;
            if(kv.Length!=2||!counters.Contains(kv[0])||s.values.ContainsKey(kv[0])||
                !Int64.TryParse(kv[1],NumberStyles.None,Inv,out n))return null;
            s.values.Add(kv[0],n);
        }
        var perf=field("МБ/с и P99 в мс").Split(' ');
        if(perf.Length==2&&Double.TryParse(perf[0],NumberStyles.AllowDecimalPoint,Inv,out s.rate)&&s.rate>0&&s.rate<Double.MaxValue){
            if(perf[1]==">1000")s.p99=1000.1;
            else if(!Double.TryParse(perf[1],NumberStyles.AllowDecimalPoint,Inv,out s.p99)||s.p99<=0||s.p99>1000)return s;
            s.profile=field("Код условий чтения");
        }
        return s;
    }
}
