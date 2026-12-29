using System;
using System.Linq;
using System.Threading;
using System.Diagnostics;

// One session per two-column window. All I/O locks are released before pausing or showing a dialog.
sealed partial class Dock {
    readonly Run[] slots=new Run[2];
    readonly bool[] ready=new bool[2];
    public readonly object Probe=new object();
    public readonly ReaderWriterLockSlim Gate=new ReaderWriterLockSlim();
    public void Attach(int slot,Run t){
        lock(slots){slots[slot]=t;ready[slot]=false;t.Dock=this;t.Slot=slot;t.BalanceEnabled=Balanced;t.Automatic=Automatic;lead=0;reading[slot]=false;auto.Reset();}
    }
    public void Detach(Run t){
        lock(slots){
            if(slots[t.Slot]==t){slots[t.Slot]=null;ready[t.Slot]=false;reading[t.Slot]=false;lead=0;}
            Monitor.PulseAll(slots);
        }
    }
    public void Compare(Run t,Smart sample,bool initial){
        if(sample==null)return;
        lock(slots){
            int other=1-t.Slot;
            if(initial){
                ready[t.Slot]=true;Monitor.PulseAll(slots);
                var timer=Stopwatch.StartNew();
                while(slots[other]!=null&&!ready[other]&&!t.Cancelled&&timer.ElapsedMilliseconds<20000)
                    Monitor.Wait(slots,100);
            }
            var b=slots[other];
            if(b==null||!ready[other])return;
            Smart otherSample=b.Latest;
            string why=Duplicate(sample,otherSample);
            if(why==null)why=Duplicate(t.Health,b.Health);
            if(why!=null){t.DuplicateSmart=why;b.DuplicateSmart=why;}
        }
    }
    static bool EqualCount(string a,string b){
        long x,y;return Int64.TryParse(a,out x)&&Int64.TryParse(b,out y)&&x>0&&x==y;
    }
    static string Counter(Smart s,string key){string x;return s.Extra.TryGetValue(key,out x)?x:null;}
    public static string Duplicate(Smart a,Smart b){
        if(!String.IsNullOrEmpty(a.ToolSerial)&&String.Equals(a.ToolSerial,b.ToolSerial,StringComparison.OrdinalIgnoreCase))
            return "совпадает серийный номер smartctl";
        if(EqualCount(a.WindowsHours??a.Hours,b.WindowsHours??b.Hours)&&
           EqualCount(Counter(a,"Запуски и остановки"),Counter(b,"Запуски и остановки"))&&
           EqualCount(Counter(a,"Циклы парковки головок"),Counter(b,"Циклы парковки головок")))
            return "совпали часы, запуски и парковки Windows";
        if(new[]{9,12,193}.All(i=>a.Attr.ContainsKey(i)&&b.Attr.ContainsKey(i)&&a.Attr[i]>0&&a.Attr[i]==b.Attr[i]))
            return "совпадают ATA 09, 0C и C1";
        return null;
    }
    // A generation counter records overlapping reads even when the neighbour finishes first.
    readonly object activity=new object();
    int generation,active;
    public int Enter(){
        Gate.EnterReadLock();
        lock(activity){
            if(++active>1)generation++;
            return active>1?generation-1:generation;
        }
    }
    public bool Leave(int mark){
        bool overlap;
        lock(activity){overlap=mark!=generation;active--;}
        Gate.ExitReadLock();
        return overlap;
    }
}
sealed class ReadStats {
    public long Requests,Errors,Slow,Severe,Bytes;
    public double Sum,Max;
    readonly long[] bins=new long[10002];
    public void Add(int length,double ms,bool failed){
        Requests++;
        if(failed){Errors++;return;}
        Bytes+=length;Sum+=ms;Max=Math.Max(Max,ms);
        if(ms>=150)Slow++;
        if(ms>=500)Severe++;
        bins[ms>1000?10001:(int)Math.Ceiling(ms*10)]++;
    }
    public double P(int pct){
        long n=((Requests-Errors)*pct+99)/100;
        if(n==0)return 0;
        for(int i=0;i<bins.Length;i++)if((n-=bins[i])<=0)return i/10.0;
        return 0;
    }
    public string Millis(int pct){
        double v=P(pct);return v<=0?"—":v>1000?">1000":v.ToString("0.0");
    }
    public string Stable{get{return Requests==0?"—":Fmt.Cover(Requests-Errors-Slow,Requests)+" %";}}
    public string Row(string label){
        return label.PadRight(24)+Requests.ToString().PadLeft(10)+Errors.ToString().PadLeft(8)+Slow.ToString().PadLeft(9)+
            Severe.ToString().PadLeft(9)+Millis(50).PadLeft(9)+Millis(99).PadLeft(9)+(Sum>0?(Bytes/1000.0/Sum).ToString("0.0"):"—").PadLeft(9);
    }
}
sealed partial class Run {
    public Dock Dock;
    public int Slot;
    public volatile string DuplicateSmart;
    public readonly ReadStats Linear=new ReadStats(),Jumps=new ReadStats(),Shared=new ReadStats(),Solo=new ReadStats();
    public bool ControlReads{get{return Kind!=TestMode.Quick;}}
    public string Stability{get{return Linear.Stable;}}
    public string Category{get{
        switch(Grade){
            case Grade.Good:return "A";
            case Grade.Limited:return "B";
            case Grade.Sample:return Plan.Partial?"—":"C";
            case Grade.Check:return "D";
            case Grade.Danger:return "Брак";
            default:return "—";
        }
    }}
    public string VerdictTitle{get{return Category=="—"?State:Category+" · "+State;}}
    public string CountersText(){
        string text="Стабильность    "+Stability+"    /    успешные последовательные запросы быстрее 150 мс из всех последовательных запросов.\r\n"+
            "Чтение                     Запросы  Ошибки   ≥150 мс  ≥500 мс      P50      P99     МБ/с\r\n"+
            Jumps.Row("Начало участков")+"\r\n"+Linear.Row("Последовательно")+"\r\n";
        if(Paired)text+=Shared.Row("  С соседним чтением")+"\r\n"+Solo.Row("  Без соседа")+"\r\n";
        return text+"P50 и P99 в мс. Раздельная статистика учитывает пересечение запросов DiskCheck, без учёта других программ. Первые блоки выборки включают переход и чтение.";
    }
}
