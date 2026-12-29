using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;

enum Grade { Incomplete, Sample, Good, Limited, Check, Danger }
sealed class Region {
    public long Reads, Bytes, Errors, Delays;
    public double Seconds, Max;
    public string Rate{get{return Bytes==0?"—":(Bytes/1e6/Seconds).ToString("0.0");}}
}
sealed partial class Run {
    public volatile Smart After;
    public volatile bool Finalizing;
    public DateTime? Ended;
    public readonly Region[] Regions=Enumerable.Range(0,16).Select(i=>new Region()).ToArray();
    public readonly long[] Hist=new long[6];
    public static readonly string[] Bands={"< 10","10–< 25","25–< 50","50–< 150","150–< 500","≥ 500"};
    public readonly List<string> Delays=new List<string>();
    public double TotalMs,MaxMs;
    public long MaxPos;
    public int MaxLength;
    public string Range(long pos,int length){return "LBA "+pos/Disk.Sector+"–"+((pos+length)/Disk.Sector-1);}
    public void Measure(long pos,int length,double sec,int error,long index=-1,bool shared=false){
        if(index<0)index=Processed;
        bool jump=Plan.Transition(index);
        (jump?Jumps:Linear).Add(length,sec*1000,error!=0);
        if(!jump)(shared?Shared:Solo).Add(length,sec*1000,error!=0);
        int area=(int)(pos*16.0/Disk.Size);
        var r=Regions[area];
        if(error!=0){r.Errors++;return;}
        double ms=sec*1000;
        Timings(pos,length,ms,index,jump,shared);
        r.Bytes+=length;r.Reads++;r.Seconds+=sec;r.Max=Math.Max(r.Max,ms);
        Hist[ms<10?0:ms<25?1:ms<50?2:ms<150?3:ms<500?4:5]++;
        TotalMs+=ms;
        if(ms>MaxMs){MaxMs=ms;MaxPos=pos;MaxLength=length;}
        if(ms>=150){
            r.Delays++;
            if(Delays.Count<32)Delays.Add(Range(pos,length)+(jump?"    ·    переход    ·    ":"    ·    подряд    ·    ")+ms.ToString("0.0")+" мс");
        }
    }
    public string Coverage{get{return Fmt.Cover(Done,Disk.Size);}}
    Smart alertSample;
    bool linkGrew;
    bool Increased(Smart s,int id){
        long before,now;
        return s!=null&&s.Typical(id)&&Health.Typical(id)&&Health.Attr.TryGetValue(id,out before)&&s.Attr.TryGetValue(id,out now)&&now>before;
    }
    static bool Increased(string before,string now){
        ulong x,y;
        return UInt64.TryParse(before,out x)&&UInt64.TryParse(now,out y)&&y>x;
    }
    bool NewWarning(Smart s){
        return s.FlashCritical&&!Health.FlashCritical||s.MediaErrors>Math.Max(0,Health.MediaErrors)||(s.PastThreshold&&!Health.PastThreshold)||(s.Warning&&!Health.Warning)||(s.Worn&&!Health.Worn)||
            new[]{5,197,198}.Any(id=>s.Typical(id)&&s.Attr.ContainsKey(id)&&s.Attr[id]>0&&(!Health.Attr.ContainsKey(id)||Increased(s,id)))||
            Increased(Health.ReadErrors,s.ReadErrors)||Increased(Health.WriteErrors,s.WriteErrors)||
            (Health.ReadErrors==null&&s.ReadErrors!=null&&s.ReadErrors!="0")||(Health.WriteErrors==null&&s.BadWrites);
    }
    bool Critical(Smart s){
        return s!=null&&(s.FlashCritical||s.MediaErrors>0&&Health.MediaErrors>=0&&s.MediaErrors>Health.MediaErrors||s.Warning||s.Worn||s.Attr.Any(p=>s.Typical(p.Key)&&(p.Key==197||p.Key==198)&&p.Value>0)||
            Increased(s,5)||Increased(Health.ReadErrors,s.ReadErrors)||Increased(Health.WriteErrors,s.WriteErrors));
    }
    Smart[] EvidenceSamples {get{return new[]{Health,alertSample,Reading,After}.Where(s=>s!=null).Distinct().ToArray();}}
    public bool LinkErrors{get{return linkGrew||Increased(After,199);}}
    public bool Risk{get{return EvidenceSamples.Any(s=>s.Risk);}}
    public Smart Latest{get{return After!=null&&After.Available?After:Reading??Health;}}
    bool priorConflict;
    bool IdentityChanged(Smart sample){
        return sample!=null&&(Health.ToolSerial!=null&&sample.ToolSerial!=null&&Health.ToolSerial!=sample.ToolSerial||
            Health.ToolModel!=null&&sample.ToolModel!=null&&Health.ToolModel!=sample.ToolModel);
    }
    public bool SourceConflict{get{return priorConflict||EvidenceSamples.Any(s=>s.Conflict)||IdentityChanged(After);}}
    public string SmartResult{get{return DuplicateSmart!=null?"Возможен дубль":SourceConflict?"Расхождение":Risk||LinkErrors||CounterAlert||TrendWarning?"Есть сигналы":Latest.Status;}}
    public Grade Grade{
        get{
            if(Errors+RecheckErrors>0)return Grade.Danger;
            if(EvidenceSamples.Any(Critical))return DuplicateSmart!=null||SourceConflict||EvidenceSamples.Any(s=>s.PartialTool)?Grade.Check:Grade.Danger;
            if(Kind==TestMode.Auto&&(DuplicateSmart!=null||SourceConflict))return Grade.Check;
            if(Risk||LinkErrors||CounterAlert||Confirmed>0||LocalConcern||TrendWarning||ThermalSlowdown||
               ControlReads&&PeakTemp>=Config.TempLimit)return Grade.Check;
            if(!Complete||Fatal!=null||Processed!=Plan.Count||Done!=Plan.Bytes)return Grade.Incomplete;
            if(!SharedOnlyDelay&&(VerySlow>Jumps.Severe||Slow+VerySlow-Jumps.Slow>Math.Max(3,Linear.Requests/100)))return Grade.Check;
            if(Plan.Sparse||Plan.Partial)return Grade.Sample;
            return ReliableSmart?Grade.Good:Grade.Limited;
        }
    }
    public string State{
        get{
            switch(Grade){
                case Grade.Danger:return "Высокий риск";
                case Grade.Check:return "Нужна перепроверка";
                case Grade.Sample:return Plan.Partial?"Диапазон без ошибок":"Выборка без ошибок";
                case Grade.Good:return "Чтение в норме";
                case Grade.Limited:return "Чтение в норме · SMART ограничен";
                default:return "Недостаточно данных";
            }
        }
    }
    public string Finish{get{return Complete&&Fatal==null?"Завершён":Cancelled?"Остановлен":Fatal!=null?"Прерван":"Не завершён";}}
    public string Reason{
        get{
            var a=new List<string>();
            if(Errors>0)a.Add("Ошибок чтения блоков — "+Errors+".");
            if(RecheckErrors>0)a.Add("При повторном чтении появилась ошибка.");
            if(DuplicateSmart!=null)a.Add("Данные SMART требуют сверки — "+DuplicateSmart+".");
            if(SourceConflict)a.Add("Источники SMART расходятся. Сверьте накопитель отдельно.");
            if(Confirmed>0)a.Add("Повторные задержки — "+Confirmed+".");
            if(SharedOnlyDelay)a.Add("Задержки при совместном чтении в изоляции не повторились.");
            if(LocalConcern)a.Add("Обнаружены локальные отклонения времени чтения.");
            if(TrendWarning)a.Add(TrendSummary+".");
            if(ThermalSlowdown)a.Add(ThermalInfo+".");
            if(CounterAlert)a.Add("Рост счётчиков BB, BC или C4. Проверьте таблицу SMART.");
            string attribute;
            long prior;
            if(Health.Rotating&&Health.Names.TryGetValue(187,out attribute)&&attribute=="Reported_Uncorrect"&&
               Health.Attr.TryGetValue(187,out prior)&&prior>0){
                a.Add("До проверки ATA BB (Reported_Uncorrect) RAW "+prior+". Сверьте историю ошибок.");
            }
            if(ControlReads&&PeakTemp>=Config.TempLimit)a.Add("Достигнут заданный предел температуры.");
            var readings=EvidenceSamples;
            if(readings.Any(s=>s.Warning))a.Add("SMART сообщает о риске отказа.");
            if(readings.Any(s=>s.FlashCritical))a.Add("Предупреждение NVMe или резерв ниже порога.");
            if(readings.Any(s=>s.MediaErrors>0))a.Add("Ошибки носителя NVMe — "+readings.Max(s=>s.MediaErrors)+".");
            if(readings.Any(s=>s.PastThreshold))a.Add("В прошлом достигнут порог SMART. "+(readings.First(s=>s.PastThreshold).PastAttribute??""));
            if(readings.Any(s=>s.Worn))a.Add("Достигнут расчётный предел износа (≥100 %).");
            foreach(int id in new[]{197,198,5}){
                long max=readings.Where(s=>s.Typical(id)&&s.Attr.ContainsKey(id)).Select(s=>s.Attr[id]).DefaultIfEmpty().Max();
                if(max==0)continue;
                string meaning=id==197?"ожидают переназначения":id==198?"неисправимые ошибки":"переназначенные секторы";
                a.Add("ATA "+id.ToString("X2")+" ("+meaning+"), RAW "+(readings.Any(s=>Increased(s,id))?"вырос с "+Health.Attr[id]+" до ":"максимум ")+max+".");
            }
            foreach(bool write in new[]{false,true}){
                string initial=write?Health.WriteErrors:Health.ReadErrors;
                var values=readings.Select(s=>write?s.WriteErrors:s.ReadErrors).Where(v=>v!=null&&v!="0").ToArray();
                if(values.Length>0)a.Add("Неисправленные ошибки "+(write?"записи":"чтения")+" Windows. "+
                    (values.Any(v=>Increased(initial,v))?"Счётчик вырос с "+initial+" до "+values.First(v=>Increased(initial,v))+".":"Рост за время теста не установлен."));
            }
            if(LinkErrors)a.Add("Есть рост C7.");
            if(!Complete)a.Add("Проход не завершён.");
            if(VerySlow+Slow>0)a.Add("От 150 мс при переходах — "+Jumps.Slow+", подряд — "+Linear.Slow+".");
            if(Grade==Grade.Sample)a.Insert(0,"Вне проверки осталось "+Fmt.Size(Disk.Size-Done)+".");
            if(Grade==Grade.Good||Grade==Grade.Limited)a.Insert(0,"Весь диск прочитан без ошибок.");
            if(readings.Any(s=>s.SmartDisabled))a.Add("SMART выключен на накопителе. Прогноз и температура недоступны.");
            else if(!readings.Any(s=>s.Available))a.Add("SMART недоступен.");
            else if(!Latest.Ssd&&!Latest.Rotating)a.Add("Тип накопителя не подтверждён.");
            else if(!Latest.Prediction)a.Add("Прогноз отказа недоступен.");
            if(After!=null&&!After.Available&&Health.Available)a.Add("Повторный запрос SMART не дал данных.");
            return String.Join(" ",a);
        }
    }
    public string Comparison(){
        if(After==null)return "Повторный замер не проводился.";
        if(!Health.Available&&!After.Available)return "Данные недоступны в обоих замерах.";
        var b=new StringBuilder();
        b.AppendLine("Показатель                         До             После");
        Action<string,string,string> add=(label,x,y)=>b.AppendLine(label.PadRight(30)+x.PadLeft(8)+"     "+y.PadLeft(10));
        add("Температура, °C",Health.Val(194),After.Val(194));
        add("Наработка, ч",Health.Val(9),After.Val(9));
        add("Ошибки чтения Windows",Health.ReadErrors??"—",After.ReadErrors??"—");
        add("Ошибки записи Windows",Health.WriteErrors??"—",After.WriteErrors??"—");
        if(Health.Ssd||After.Ssd){
            add("Износ SSD",Health.WearText,After.WearText);
            if(Health.Nvme||After.Nvme)add("Ошибки носителя NVMe",Health.MediaErrors<0?"—":Health.MediaErrors.ToString(),After.MediaErrors<0?"—":After.MediaErrors.ToString());
        }else add("Износ Windows, %",Health.Wear??"—",After.Wear??"—");
        foreach(int id in new[]{5,12,187,188,192,193,196,197,198,199})if(Health.Attr.ContainsKey(id)||After.Attr.ContainsKey(id))
            add("ATA "+id.ToString("X2"),Health.Val(id),After.Val(id));
        return b.ToString();
    }
}
