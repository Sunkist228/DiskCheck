using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

// Immutable stages. Index is the order of the read, Start/End are physical
// block numbers [Start,End). Only store intervals, even on multi-TB disks.
sealed partial class Plan {
    struct Extent {
        public readonly long Start,End,Index;
        public Extent(long start,long end,long index){Start=start;End=end;Index=index;}
    }
    readonly Extent[] ranges;
    public bool AddressMap {get{return ranges!=null;}}
    public long BlockCount {get{return blocks;}}
    static Extent[] SampleRanges(long n,int zones,long group,int seed){
        var rng=new Random(seed);
        var parts=new Extent[zones];
        for(int i=0;i<zones;i++){
            long lo=n*i/zones,hi=n*(i+1)/zones-group;
            long start=i==0?0:i==zones-1?hi:lo+(long)(rng.NextDouble()*(hi-lo+1));
            parts[i]=new Extent(start,start+group,i*group);
        }
        return parts;
    }
    int RangeIndex(long i){
        int lo=0,hi=ranges.Length;
        while(hi-lo>1){
            int mid=(lo+hi)/2;
            if(ranges[mid].Index<=i)lo=mid;else hi=mid;
        }
        return lo;
    }
    Plan(Plan old,List<Extent> parts,long count){
        Size=Limit=old.Size;Unit=old.Unit;blocks=old.blocks;
        Count=count;Zones=parts.Count;ranges=parts.ToArray();
        // The last physical block, possibly short, is always in the first stage.
        Bytes=Size-(blocks-count)*Unit;
        Sparse=count<blocks;
    }
    // Intersect requested intervals with gaps between the previous reads.
    // A null list means fill *all* gaps. Preserve the old indices for retries.
    internal Plan Expand(long[] offsets){
        if(!AddressMap||!Sparse)return this;
        var parts=ranges.ToList();
        var wanted=offsets==null?new[]{new Extent(0,blocks,0)}:
            offsets.Select(p=>p/Unit).OrderBy(b=>b)
                .Select(b=>new Extent(Math.Max(0,b-32),Math.Min(blocks,b+33),0)).ToArray();
        long cursor=0,count=Count;
        foreach(var old in ranges.OrderBy(r=>r.Start).Concat(new[]{new Extent(blocks,blocks,0)})){
            foreach(var w in wanted){
                if(w.Start>=old.Start)break;
                long from=Math.Max(cursor,w.Start),to=Math.Min(old.Start,w.End);
                if(from>=to)continue;
                parts.Add(new Extent(from,to,count));count+=to-from;cursor=to;
            }
            cursor=old.End;
        }
        return Count==count?this:new Plan(this,parts,count);
    }
}

sealed partial class Run {
    long stageStart;
    double stageTime;
    public string AutoStage {get;private set;}
    int SampleSeed {get{return Convert.ToInt32(ReportId.Substring(0,7),16);}}
    StringBuilder autoLog;
    bool neighbors;
    long slowBefore;
    long pollAt=-1;
    Smart polled;
    internal int MapCell(long i,int cells){
        return (int)(Plan.AddressMap?Plan.BlockIndex(i)*cells/Plan.BlockCount:i*cells/Plan.Count);
    }
    int MapEnd(long i,int cells){
        if(Plan.AddressMap)return MapCell(i,cells)+1;
        return Math.Max(MapCell(i,cells)+1,(int)((i+1)*cells/Plan.Count));
    }
    public string AutoReport {get{return autoLog==null?"":autoLog.ToString();}}
    void StartAuto(){
        AutoStage=Plan.Sparse?"выборка":"весь диск";
        autoLog=new StringBuilder("АВТОМАТИЧЕСКАЯ ПРОВЕРКА\r\n");
        if(Plan.Sparse){
            autoLog.AppendLine("Стартовая выборка    "+Plan.Zones+" зон по "+Plan.Count/Plan.Zones+
                " блоков    /    "+Fmt.Size(Plan.Bytes)+"    /    код выборки v1 · "+SampleSeed);
            autoLog.AppendLine("Карта по адресам LBA. Цвет отражает измеренные блоки внутри ячейки. Повторные запросы не увеличивают охват.");
        }else autoLog.AppendLine("Накопитель до 4 ГиБ. Сразу выбран полный проход.");
    }
    bool AutoSafe(){
        if(SourceConflict||DuplicateSmart!=null){
            Fatal="Автотест остановлен. Сверьте идентификаторы диска и SMART при отдельном подключении.";
            return false;
        }
        if(EvidenceSamples.Any(s=>s.Risk&&!s.OnlyPastHeat)||LinkErrors||CounterAlert){
            Fatal="Автотест остановлен из-за предупреждения SMART. "+KeyFinding+".";
            return false;
        }
        return true;
    }
    bool PollSmart(ISource source){
        Clock.Stop();Smart snap=null;
        try{snap=QuerySource(source);}catch(Exception){}
        finally{poll.Restart();Clock.Start();}
        pollAt=Processed;polled=snap;
        if(Dock!=null)Dock.Compare(this,snap,false);
        return Observe(snap)&&(Kind!=TestMode.Auto||AutoSafe());
    }
    bool AdvanceAuto(IReader reader){
        if(!ContinueReading(reader)||!AutoSafe())return false;
        var source=reader as ISource;
        if(source!=null&&pollAt!=Processed&&!PollSmart(source))return false;
        if(Cancelled)return false;
        if(Health.SmartDisabled||polled!=null&&polled.SmartDisabled){
            autoLog.AppendLine("SMART выключен. Автоматическое расширение без контроля температуры пропущено.");
            return false;
        }
        if(!neighbors){
            long[] offsets=SuspectOffsets().ToArray();
            if(offsets.Length!=0){
                Plan expanded=Plan.Expand(offsets);
                if(expanded!=Plan){
                    slowBefore=Solo.Slow;
                    neighbors=true;
                    autoLog.AppendLine("До 32 МиБ с каждой стороны от медленных блоков. Центры LBA    "+
                        String.Join(", ",offsets.Select(x=>(x/Disk.Sector).ToString())));
                    return NextStage(expanded,"соседние блоки");
                }
            }
        }
        string why=null;
        if(!Health.FullEvidence||Reading==null||!Reading.FullEvidence||Lost>0)
            why="неполные данные SMART";
        else if(Solo.Severe>0||LocalConcern||neighbors&&Solo.Slow>slowBefore)
            why="выраженная задержка или группа медленных блоков";
        if(why==null){
            autoLog.AppendLine("Расширение завершено. Для допуска нужен полный проход.");
            return false;
        }
        autoLog.AppendLine("Переход к полному чтению. Причина — "+why+".");
        return NextStage(Plan.Expand(null),"остаток диска");
    }
    bool NextStage(Plan next,string title){
        lock(this){
            autoLog.AppendLine("Этап «"+title+"»    +"+(next.Bytes-Plan.Bytes)+" байт    /    ранее прочитанные блоки пропущены.");
            stageTime=Seconds;stageStart=Processed;AutoStage=title;Plan=next;
        }
        return true;
    }
}
