using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System.Text;
using System.Threading;

sealed class DeepOptions {
    public readonly int Unit,TempLimit;
    public readonly bool Repeat;
    public readonly long Begin;
    public readonly long? End;
    public DeepOptions(int unit=262144,int tempLimit=55,bool repeat=true,long begin=0,long? end=null){
        if(unit!=65536&&unit!=262144&&unit!=1048576)throw new ArgumentException("Недопустимый размер блока.");
        if(tempLimit<40||tempLimit>70)throw new ArgumentException("Недопустимый порог температуры.");
        Unit=unit;TempLimit=tempLimit;Repeat=repeat;Begin=begin;End=end;
    }
}
sealed partial class Run {
    sealed class Sample {
        public long Offset,Index;
        public bool Jump,Shared;
        public int Length;
        public double First,LocalLimit;
        public double[] Again=new double[2];
        public int Code;
        public bool Confirmed;
    }
    readonly List<Sample> candidates=new List<Sample>(65);
    readonly List<Sample> transitions=new List<Sample>(65);
    readonly long[] ticks=new long[10002];
    readonly Stopwatch poll=Stopwatch.StartNew();
    public readonly DeepOptions Config;
    public bool Deep {get{return Kind==TestMode.Deep;}}
    public double MainSeconds;
    public volatile Smart Reading;
    public volatile bool Rechecking;
    public volatile int Confirmed,RecheckErrors,RetryCount,RetryGoal,PeakTemp;
    public int Samples,Lost,TempSamples;
    public long Over50;
    double threshold;
    string skip;
    bool newCounter;
    public bool CounterAlert{get{return newCounter||Growth(After);}}
    public string Stage {get{return "Повторное чтение   "+RetryCount+" / "+RetryGoal;}}
    bool Growth(Smart s){
        if(s==null)return false;
        foreach(int id in new[]{187,188,196})
            if(s.Typical(id)&&Health.Typical(id)&&s.Attr.ContainsKey(id)&&Health.Attr.ContainsKey(id)&&s.Attr[id]>Health.Attr[id])return true;
        return false;
    }
    public bool Observe(Smart snapshot,bool enforce=true){
        Samples++;
        if(snapshot!=null&&(snapshot.Conflict||IdentityChanged(snapshot)))priorConflict=true;
        if(snapshot==null||!snapshot.Available){Lost++;return true;}
        Reading=snapshot;
        linkGrew|=Increased(snapshot,199);
        if(snapshot.Risk&&(alertSample==null||Critical(snapshot)))alertSample=snapshot;
        int temp;
        if(Int32.TryParse(snapshot.Val(194),out temp)&&temp>0&&temp<=125){
            TempSamples++;PeakTemp=Math.Max(PeakTemp,temp);
            ObserveThermal(snapshot,temp);
            if(enforce&&temp>=Config.TempLimit){
                Fatal="Остановка по температуре. Измерено "+temp+" °C, выбран предел "+Config.TempLimit+" °C. Дайте диску остыть.";return false;
            }
        }
        newCounter|=Growth(snapshot);
        if(enforce&&snapshot!=Health&&NewWarning(snapshot)){
            Fatal="Во время чтения появилось предупреждение SMART. Проверка прекращена.";return false;
        }
        return true;
    }
    bool ContinueReading(IReader reader){
        if(Paused){
            Clock.Stop();
            while(Paused&&!Cancelled)Thread.Sleep(60);
            Clock.Start();
        }
        if(Cancelled)return false;
        if(Kind==TestMode.Auto&&DuplicateSmart!=null)return AutoSafe();
        if(ControlReads&&poll.ElapsedMilliseconds>=120000&&reader is ISource){
            if(!PollSmart((ISource)reader))return false;
            if(Paused)return ContinueReading(reader);
        }
        return !Cancelled;
    }
    void Timings(long pos,int len,double ms,long block,bool jump,bool shared){
        int bin=ms>1000?10001:(int)Math.Ceiling(ms*10);
        ticks[bin]++;
        double limit=LocalTiming(pos,len,ms,jump,shared);
        if(ms<50)return;
        Over50++;
        if(!ControlReads||!Config.Repeat)return;
        var candidates=jump?transitions:this.candidates;
        // Keep requests >=150 ms first, then local anomalies, then other slow requests.
        // An ordinary request that may miss the final threshold cannot displace an anomaly.
        double priority=Priority(ms,limit);
        if(candidates.Count==64&&priority<=Priority(candidates[63].First,candidates[63].LocalLimit))return;
        int index=0;
        while(index<candidates.Count&&priority<=Priority(candidates[index].First,candidates[index].LocalLimit))index++;
        candidates.Insert(index,new Sample{Offset=pos,Length=len,First=ms,Index=block,Jump=jump,Shared=shared,LocalLimit=limit});
        if(candidates.Count>64)candidates.RemoveAt(64);
    }
    // Nearest rank, timing bins round up to 0.1 ms. The final bucket is open-ended.
    public double Quantile(int percent){return QuantilePerMille(percent*10);}
    double QuantilePerMille(int perMille){
        long n=(Hist.Sum()*perMille+999)/1000;
        if(n==0)return 0;
        for(int i=0;i<ticks.Length;i++){
            n-=ticks[i];if(n<=0)return i/10.0;
        }
        return 0;
    }
    static string FormatMs(double v){return v<=0?"—":v>1000?">1000":v.ToString("0.0");}
    public string Percentile(int percent){return FormatMs(Quantile(percent));}
    public string P999{get{return FormatMs(QuantilePerMille(999));}}
    internal bool Revisit(IReader reader){
        threshold=RetryThreshold();
        if(!Config.Repeat)skip="Отключено в настройках.";
        else if(Errors!=0||EvidenceSamples.Any(s=>s.Risk&&!s.OnlyPastHeat))skip="Пропущено из-за ошибок или предупреждения SMART.";
        else if(Cancelled)return false;
        if(skip!=null)return true;
        lock(this){
            candidates.RemoveAll(x=>x.First<threshold&&x.LocalLimit==0);
            // Linear outliers take precedence. Jump candidates cannot occupy the entire shortlist.
            candidates.AddRange(transitions.Where(x=>x.First>=150).Take(64-candidates.Count));
        }
        if(candidates.Count==0){skip="Запросов выше порога нет.";return true;}
        RetryGoal=candidates.Count*2;
        Rechecking=true;
        foreach(var s in candidates){
            if(!ContinueReading(reader))return false;
            if(Dock!=null)Dock.Gate.EnterWriteLock();
            try{
                // Read the same address twice. The first access may involve positioning.
                for(int pass=0;pass<2;pass++){
                    if(Cancelled)return false;
                    long start=Stopwatch.GetTimestamp();
                    try{reader.Read(s.Offset,s.Length);}
                    catch(Win32Exception ex){
                        s.Code=ex.NativeErrorCode;
                        if(s.Code!=23&&s.Code!=1117&&s.Code!=27&&s.Code!=30){
                            Fatal="Прервано повторное чтение "+Range(s.Offset,s.Length)+" · "+ex.Message+" ("+s.Code+")";return false;
                        }
                        RecheckFailedBytes=s.Length;RecheckErrors++;RetryCount++;
                        Flag(s.Index,true);
                        skip="После первой ошибки повторные чтения прекращены.";
                        return true;
                    }
                    double ms=Math.Max(.001,(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);
                    s.Again[pass]=ms;RetryCount++;
                    if(pass==1&&ms>=RepeatLimit(s)){
                        s.Confirmed=true;Confirmed++;Flag(s.Index,false);
                        if(s.LocalLimit>0)localConfirmed=true;
                    }
                }
            }finally{if(Dock!=null)Dock.Gate.ExitWriteLock();}
        }
        VerifySharedDelays();
        return true;
    }
    void Flag(long i,bool error){
        int cell=MapCell(i,Map.Length);
        int end=MapEnd(i,Map.Length);
        lock(this)for(int j=cell;j<end;j++){
            if(error)Map[j]=4;else Persistent[j]=true;
        }
    }
    public string Telemetry(){
        var b=new StringBuilder();
        var rates=Speed.Where(v=>v>0).ToArray();
        if(rates.Length>0){
            b.AppendLine("Скорость по группам запросов, МБ/с");
            b.AppendLine("Мин. "+rates.Min().ToString("0.0")+"    /    макс. "+rates.Max().ToString("0.0")+"    /    первая "+rates.First().ToString("0.0")+"    /    последняя "+rates.Last().ToString("0.0"));
        }
        if(Hist.Sum()>0){
            b.AppendLine("P50    "+Percentile(50)+" мс    /    P95    "+Percentile(95)+" мс    /    P99    "+Percentile(99)+" мс    /    P99,9    "+P999+" мс");
            b.AppendLine("P95 — время, в которое укладывается 95 % успешных запросов. Шаг 0,1 мс.");
            b.AppendLine("Блоков от 50 мс    "+Over50+"    /    от 150 мс    "+(Slow+VerySlow)+"    /    от 500 мс    "+VerySlow);
        }
        b.AppendLine(CountersText());
        b.AppendLine(LatencyDetails());
        if(!ControlReads)return b.ToString();
        b.AppendLine("\r\nКОНТРОЛЬ ЧТЕНИЯ   /   "+(Plan.Sparse?"только выбранные участки":RangeLabel));
        b.AppendLine("Предел температуры    "+Config.TempLimit+" °C    /    максимум замеров    "+(PeakTemp>0?PeakTemp+" °C":"нет данных"));
        b.AppendLine("Запросов SMART    "+Samples+"    /    без данных    "+Lost+"    /    замеров температуры    "+TempSamples);
        if(TempSamples==0)b.AppendLine("Температура недоступна, остановка по нагреву невозможна.");
        if(Lost>0)b.AppendLine("Пропуски SMART ограничивают контроль состояния во время теста.");
        if(MainSeconds>0)b.AppendLine("Основной проход    "+Fmt.Time(MainSeconds)+"    /    повторы    "+Fmt.Time(Math.Max(0,Seconds-MainSeconds)));
        b.AppendLine("Блок проверки    "+Plan.Unit/1024+" КиБ. Повторы не увеличивают охват.");
        if(threshold>0&&Config.Repeat)b.AppendLine("Порог отбора задержек    "+threshold.ToString("0.0")+" мс или меньший локальный порог. Максимум 64 блока, два чтения подряд. Линейные блоки в приоритете, переходы от 150 мс.");
        if(skip!=null)b.AppendLine(skip);
        if(RetryGoal>0){
            b.AppendLine("Перепроверено блоков    "+candidates.Count(s=>s.Again[0]>0||s.Code!=0)+" из "+candidates.Count);
            b.AppendLine("Задержка повторилась    "+Confirmed+"    /    ошибок повтора    "+RecheckErrors);
            b.AppendLine("Адрес LBA".PadRight(34)+"Первый, мс   Повтор 1   Повтор 2   Вывод");
            foreach(var s in candidates){
                string status=s.Code!=0?"код "+s.Code:s.Confirmed?"повторилась":s.Again[1]>0?"не повторилась":"нет итога";
                b.AppendLine(Range(s.Offset,s.Length).PadRight(34)+s.First.ToString("0.0").PadLeft(10)+String.Concat(s.Again.Select(ms=>(ms>0?ms.ToString("0.0"):"—").PadLeft(11)))+"   "+status+(s.Jump?" (переход)":"")+(s.Shared?" (с соседом)":"")+(s.LocalLimit>0?" (локальный порог "+s.LocalLimit.ToString("0.0")+" мс)":""));
            }
            b.AppendLine("Подтверждение по второму повтору."+(Paired?" Во время обоих повторов соседняя проверка DiskCheck ждёт между запросами.":""));
            b.AppendLine("Кэш устройства и перемещение головок влияют на повторы. Задержка сама по себе не доказывает дефект.");
        }
        return b.ToString();
    }
    public string RangeLabel {get{return "LBA "+Plan.Offset/Disk.Sector+"–"+(Plan.Limit/Disk.Sector-1);}}
}
