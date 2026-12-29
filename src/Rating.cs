using System;
using System.Linq;
using System.Text.RegularExpressions;

sealed partial class Run {
    public long RecheckFailedBytes;
    // A failed revisit invalidates just that original block. Revisit stops on the first failure.
    public long CleanBytes {get{return Math.Max(0,Done-RecheckFailedBytes);}}
    public decimal? Score {
        get{
            if(!Complete||Fatal!=null||Processed!=Plan.Count||Plan.Partial)return null;
            return 100m*CleanBytes/Plan.Bytes;
        }
    }
    public string Percent {get{return Score.HasValue?Fmt.Cover(CleanBytes,Plan.Bytes)+" %":"—";}}
    public string Scope {get{return Plan.Partial?"Диапазон LBA":Plan.Sparse?"Выборка":"Весь диск";}}
    public string Evidence {get{
        string smart=DuplicateSmart!=null?"возможен дубль":SourceConflict?"расхождение":Latest.SmartDisabled?"выключен":Health.FullEvidence&&After!=null&&After.FullEvidence?(Health.Ssd?"показатели SSD и прогноз":"05, C5, C6 и прогноз"):
            Health.Available||Latest.Available?"частичные данные":"нет данных";
        return Scope+"    /    прочитано "+Coverage+" % диска    /    SMART · "+smart;
    }}
    public string Breakdown {
        get{
            if(!Score.HasValue)return Plan.Partial?"Отдельный диапазон не получает процент для всего диска.":"Проход не завершён. Процент не рассчитан.";
            return "Без ошибок    "+CleanBytes+" из "+Plan.Bytes+" байт"+(Plan.Sparse?" выборки":" диска")+
                ". Объём блоков со сбоями    "+(Plan.Bytes-CleanBytes)+" байт.";
        }
    }
    public string KeyFinding {get{
        var all=EvidenceSamples;
        if(Errors>0)return "Ошибок чтения · "+Errors;
        if(RecheckErrors>0)return "Ошибка при повторе";
        if(DuplicateSmart!=null)return "Возможен дубль SMART";
        if(SourceConflict)return "Расхождение SMART";
        if(all.Any(s=>s.FlashCritical))return "Предупреждение NVMe";
        if(all.Any(s=>s.MediaErrors>0))return "Ошибки носителя NVMe";
        if(all.Any(s=>s.Warning))return "Прогноз отказа";
        if(all.Any(s=>s.PastThreshold))return (all.First(s=>s.PastThreshold).PastAttribute??"").StartsWith("ATA BE · Airflow_Temperature")?"Нагрев в прошлом · BE":"Был достигнут порог SMART";
        if(all.Any(s=>s.Worn))return "Износ от 100 %";
        foreach(int id in new[]{197,198,5}){
            if(all.Any(s=>Increased(s,id))){
                string caption="Рост ATA "+id.ToString("X2");
                long max=all.Where(s=>s.Attr.ContainsKey(id)).Max(s=>s.Attr[id]);
                return max>99999?caption:caption+" · "+Health.Attr[id]+" → "+max;
            }
            if(id!=5&&all.Any(s=>s.Typical(id)&&s.Attr.ContainsKey(id)&&s.Attr[id]>0))return "ATA "+id.ToString("X2")+" выше нуля";
        }
        if(all.Any(s=>Increased(Health.ReadErrors,s.ReadErrors)||Increased(Health.WriteErrors,s.WriteErrors)))return "Рост ошибок Windows";
        if(ControlReads&&PeakTemp>=Config.TempLimit)return "Нагрев до "+PeakTemp+" °C";
        if(LinkErrors)return "Рост C7 · соединение";
        if(CounterAlert)return "Рост счётчиков SMART";
        if(Risk)return all.Any(s=>s.Typical(5)&&s.Attr.ContainsKey(5)&&s.Attr[5]>0)?"ATA 05 выше нуля":"Ошибки Windows";
        if(TrendWarning)return "Рост ошибок с прошлого теста";
        if(ThermalSlowdown)return "Снижение скорости при нагреве";
        if(Confirmed>0)return "Повторные задержки";
        if(LocalConcern)return "Скопление задержек";
        if(Grade==Grade.Check)return "Задержки чтения";
        if(!Complete||Fatal!=null)return Finish;
        if(SharedOnlyDelay)return "Задержки только при нагрузке";
        if(Plan.Sparse||Plan.Partial)return "Прочитано "+Coverage+" %";
        if(!Latest.Rotating&&!Latest.Ssd)return "Тип не подтверждён";
        return Grade==Grade.Good?"Весь диск и прогноз SMART":"SMART ограничен";
    }}
    public string SortGroup {get{
        switch(Grade){
            case Grade.Danger:return "Высокий риск";
            case Grade.Check:return "Перепроверка";
            case Grade.Sample:return Plan.Partial?"Вне рейтинга":"Выборка";
            case Grade.Limited:return "Полный проход, SMART ограничен";
            case Grade.Good:return "Полный проход";
            default:return "Вне рейтинга";
        }
    }}
}
static class Archive {
    public const string Prefix="Без ошибок в тесте    ";
    public const string GroupPrefix="Группа отбора    ";
    static readonly string[] groups={"Высокий риск","Перепроверка","Выборка","Полный проход, SMART ограничен","Полный проход"};
    public static int Rank(string report){
        if(Field(report,"Категория")=="")return -1;
        Match m=Regex.Match(report,"(?m)^"+GroupPrefix+@"([^\r\n]+)");
        return m.Success?Array.IndexOf(groups,m.Groups[1].Value):-1;
    }
    // Sort exact byte ratios, independent of display rounding and regional settings.
    public static decimal Rating(string report){
        Match m=Regex.Match(report,@"(?m)^Без ошибок    (\d+) из (\d+) байт");
        long ok,total;
        return m.Success&&Int64.TryParse(m.Groups[1].Value,out ok)&&Int64.TryParse(m.Groups[2].Value,out total)&&total>0&&ok<=total?100m*ok/total:-1m;
    }
    public static string Display(string report){
        Match m=Regex.Match(report,"(?m)^"+Prefix+@"([<>\d.,]+ %)");
        return m.Success?m.Groups[1].Value:"—";
    }
    public static string Field(string report,string name){
        var m=Regex.Match(report,"(?m)^"+name+@"    ([^\r\n]+)");
        return m.Success?m.Groups[1].Value.Trim():"";
    }
    static decimal Quality(string report){
        Match m=Regex.Match(report,@"(?m)^В срок    (\d+) из (\d+)");
        long x,y;
        return m.Success&&Int64.TryParse(m.Groups[1].Value,out x)&&Int64.TryParse(m.Groups[2].Value,out y)&&y>0&&x<=y?100m*x/y:-1;
    }
    public static string[] Sorted(string[] reports,int order){
        if(order==0)return reports;
        int direction=order==1?-1:1;
        return reports.Select(s=>new{body=s,rank=Rank(s),ratio=Rating(s),quality=Quality(s),coverage=Coverage(s)})
            .OrderBy(x=>x.rank<0).ThenBy(x=>x.rank*direction)
            .ThenBy(x=>x.ratio<0).ThenBy(x=>x.ratio*direction)
            .ThenBy(x=>x.rank==2&&x.coverage<0).ThenBy(x=>x.rank==2?x.coverage*direction:0)
            .ThenBy(x=>x.quality<0).ThenBy(x=>x.quality*direction).Select(x=>x.body).ToArray();
    }
    static decimal Coverage(string report){
        var m=Regex.Match(report,@"(?m)^Прочитано +[^\r\n]+? % диска +/ +(\d+) из (\d+) байт");
        long done,size;
        return m.Success&&Int64.TryParse(m.Groups[1].Value,out done)&&Int64.TryParse(m.Groups[2].Value,out size)&&size>0&&done<=size?(decimal)done/size:-1;
    }
}
