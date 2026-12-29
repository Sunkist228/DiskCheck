using System;
using System.Linq;

sealed partial class Smart {
    public long WrittenBytes=-1;
    public string WriteUnit;
    internal void SetWrites(long units,long unitSize,string label){
        if(units<=0||units>Int64.MaxValue/unitSize)return;
        WrittenBytes=units*unitSize;
        WriteUnit=label;
    }
    public string WritesText{get{return WrittenBytes<0?"нет данных":Fmt.Size(WrittenBytes)+" ("+WriteUnit+")";}}
}

sealed partial class Run {
    bool ReliableSmart {get{
        return DuplicateSmart==null&&!SourceConflict&&Health.FullEvidence&&After!=null&&After.FullEvidence&&
            Health.Ssd==After.Ssd&&Health.Nvme==After.Nvme;
    }}
    public string EvidenceLevel {get{
        if(!Complete||Fatal!=null||Plan.Partial||Plan.Sparse||Done!=Disk.Size||Errors+RecheckErrors!=0)return "Низкая";
        if(!ReliableSmart||Lost>0||SharedOnlyDelay||!ControlReads||TempSamples==0||!Config.Repeat)return "Ограниченная";
        return "Высокая";
    }}
    public string ConnectionSummary {get{
        if(TrendLinkWarning)return "Рост ATA C7 между проверками · проверьте соединение и кабель";
        if(LinkErrors)return "Рост ATA C7 · проверьте соединение и кабель";
        if(DuplicateSmart!=null||SourceConflict)return "Недостоверная привязка SMART · проверьте диски по одному";
        if(Errors+RecheckErrors>0)return "Ошибка чтения · причина не установлена, проверьте подключение";
        if(SharedOnlyDelay)return "Задержки только при одновременном чтении · одиночные повторы в норме";
        if(Shared.Requests>0)return "Совместно / отдельно · P99 "+Shared.Millis(99)+" / "+Solo.Millis(99)+" мс";
        return Disk.Connection+" · "+(Processed==0?"нет замеров":Paired?"без пересечения запросов":"одиночная проверка");
    }}
    public string MediaAssessment {get{
        var s=Latest;
        if(!s.Ssd&&!s.Rotating)return "Тип не подтверждён · показатели ресурса требуют уточнения";
        if(!s.Ssd){
            int covered=Regions.Count(r=>r.Reads+r.Errors>0);
            int slow=Regions.Count(r=>r.Delays>0);
            return "HDD · затронуто зон "+covered+" из 16 · с задержками ≥150 мс "+slow+" · ATA 05 / C5 / C6   "+
                s.Val(5)+" / "+s.Val(197)+" / "+s.Val(198);
        }
        return s.Kind+" · износ "+s.WearText+(s.Nvme?" · резерв "+(s.Spare<0?"—":s.Spare+" %")+" · ошибки "+(s.MediaErrors<0?"—":s.MediaErrors.ToString()):"")+
            " · записано "+(s.WrittenBytes<0?"нет данных":Fmt.Size(s.WrittenBytes));
    }}

    // Compare non-overlapping intervals between sensor polls. Only uninterrupted
    // solo SSD passes are eligible. Correlation is a reason to check cooling.
    long lastBytes;
    double lastMs,baselineRate;
    int baselineTemp;
    public bool ThermalSlowdown {get;private set;}
    public string ThermalInfo {get;private set;}
    void ObserveThermal(Smart snap,int temperature){
        if(Paired||!Health.Ssd||!snap.Ssd||Plan.Sparse||Plan.AddressMap||SourceConflict||DuplicateSmart!=null)return;
        long bytes=Solo.Bytes-lastBytes;
        double ms=Solo.Sum-lastMs;
        if(bytes<64L*Plan.Block||ms<=0)return;
        lastBytes=Solo.Bytes;lastMs=Solo.Sum;
        double rate=bytes/1000.0/ms;
        if(baselineRate==0){
            baselineRate=rate;baselineTemp=temperature;
        }else if(temperature>=baselineTemp+5&&rate<=baselineRate*.7){
            ThermalSlowdown=true;
            ThermalInfo="При росте температуры с "+baselineTemp+" до "+temperature+" °C скорость снизилась с "+
                baselineRate.ToString("0.#")+" до "+rate.ToString("0.#")+" МБ/с. Причина требует проверки";
        }
    }
}
