using System;
using System.Diagnostics;
using System.Threading;

// Measure only shared periods. A new disk or a pause starts a fresh comparison.
sealed class AutoBalance {
    long since=-1,until,left,right;
    public bool Active{get{return until!=0;}}
    public void Reset(){since=-1;until=left=right=0;}
    public bool Observe(int slot,int bytes,long now){
        if(Active&&now<until)return true;
        if(Active)Reset();
        if(since<0)since=now;
        if(slot==0)left+=bytes;else right+=bytes;
        if(now-since>=4*Stopwatch.Frequency){
            long total=left+right;
            if(total>=8L*Plan.Block&&Math.Max(left,right)*5>=total*3)until=now+20L*Stopwatch.Frequency;
            since=now;left=right=0;
        }
        return Active;
    }
}
sealed partial class Dock {
    public volatile bool Balanced=true;
    public volatile bool Automatic=true;
    readonly AutoBalance auto=new AutoBalance();
    readonly bool[] reading=new bool[2];
    long lead;
    int turn,batch;
    internal int Burst=8*Plan.Block;
    // On the shared dual-port High-Speed bridge, even the first unrestricted
    // window introduces hundreds of milliseconds of queueing on one port.
    internal static bool BatchImmediately(Disk a,Disk b){
        return !String.IsNullOrEmpty(a.BridgeId)&&a.BridgeId==b.BridgeId&&a.UsbModel=="152D:2352"&&
            b.UsbModel==a.UsbModel&&a.Link=="USB 2.0 High-Speed"&&b.Link==a.Link;
    }
    long lastIssue;
    public void BeginRead(Run run){
        lock(slots){
            auto.Reset();reading[run.Slot]=true;lead=0;turn=1-run.Slot;batch=0;lastIssue=Stopwatch.GetTimestamp();Monitor.PulseAll(slots);
        }
    }
    public void EndRead(Run run){
        lock(slots){
            auto.Reset();reading[run.Slot]=false;lead=0;Monitor.PulseAll(slots);
        }
    }
    // Balance bytes issued since the last change of active readers. Never wait for a stalled drive indefinitely.
    public void Pace(Run run,int bytes){
        lock(slots){
            int i=run.Slot,j=1-i,sign=i==0?1:-1;
            var other=slots[j];
            if(!Balanced||other==null||!reading[j]||other.Cancelled||other.Paused||other.Rechecking||other.Complete){
                auto.Reset();lead=0;turn=i;batch=0;return;
            }
            long start=Stopwatch.GetTimestamp();
            bool immediate=Automatic&&BatchImmediately(run.Disk,other.Disk);
            if(immediate)run.ImmediateBalance=true;
            if(Automatic&&!immediate){
                bool before=auto.Active;
                if(!auto.Observe(i,bytes,start)){
                    if(before)Monitor.PulseAll(slots);
                    return;
                }
                if(!before){turn=j;batch=0;lastIssue=start;lead=0;}
            }
            run.BalanceApplied=true;
            bool waited=false;
            if((run.Health.PortVerified&&other.Health.PortVerified||run.Disk.UsbModel=="152D:2352"&&run.Disk.BridgeId!=null)&&run.Disk.BridgeId==other.Disk.BridgeId){
                run.Batched=true;
                // Exchange ownership only after the previous ReadFile has completed.
                if(turn==i&&batch>=Burst){turn=j;batch=0;Monitor.PulseAll(slots);}
                while(turn!=i&&Balanced&&(!Automatic||immediate||auto.Active)){
                    if(run.Cancelled||run.Paused||slots[j]!=other||!reading[j]||other.Paused||other.Cancelled||other.Rechecking||other.Complete)break;
                    if(Stopwatch.GetTimestamp()-lastIssue>Stopwatch.Frequency*6/10){turn=i;batch=0;break;}
                    waited=true;Monitor.Wait(slots,20);
                }
                if(waited)run.BalanceSeconds+=(Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency;
                batch+=bytes;lastIssue=Stopwatch.GetTimestamp();return;
            }
            while(sign*lead+bytes>Plan.Block&&(!Automatic||auto.Active)){
                if(run.Cancelled||run.Paused||!Balanced||slots[j]!=other||!reading[j]||other.Paused||other.Cancelled||other.Rechecking||other.Complete){
                    lead=0;break;
                }
                int left=65-(int)((Stopwatch.GetTimestamp()-start)*1000/Stopwatch.Frequency);
                if(left<=0){lead=0;break;}
                waited=true;Monitor.Wait(slots,Math.Min(15,left));
            }
            if(waited)run.BalanceSeconds+=(Stopwatch.GetTimestamp()-start)/(double)Stopwatch.Frequency;
            lead+=sign*bytes;Monitor.PulseAll(slots);
        }
    }
}
sealed partial class Run {
    public double BalanceSeconds;
    public bool BalanceEnabled,Batched,Automatic,BalanceApplied,ImmediateBalance;
    public string BalanceText{get{
        if(!BalanceEnabled)return "выключен";
        if(ImmediateBalance)return "авто, сразу по очереди на общем USB 2.0";
        if(!Automatic)return "включён";
        return BalanceApplied?"авто, выравнивание применялось":"авто, без ограничений";
    }}
    public string IdentitySerial {get{
        return DuplicateSmart==null&&!SourceConflict&&!String.IsNullOrEmpty(Health.ToolSerial)?Health.ToolSerial:Disk.Serial;
    }}
}
// Snapshot both byte counters on the same UI timer. Cumulative rates remain available in the reports.
sealed class PairRate {
    readonly Run[] last=new Run[2];
    readonly long[] bytes=new long[2];
    public readonly double[] Speed=new double[2];
    readonly Stopwatch clock=new Stopwatch();
    public void Tick(Run[] pair){
        bool reset=last[0]!=pair[0]||last[1]!=pair[1];
        double seconds=clock.Elapsed.TotalSeconds;
        if(!reset&&seconds<2)return;
        for(int i=0;i<2;i++){
            var r=pair[i];long now=r==null?0:Interlocked.Read(ref r.Done);
            Speed[i]=reset||r==null||r.Finished||r.Paused||r.Rechecking||seconds<=0?0:Math.Max(0,now-bytes[i])/1e6/seconds;
            bytes[i]=now;last[i]=r;
        }
        clock.Restart();
    }
    public string Caption{
        get{
            double sum=Speed[0]+Speed[1];if(sum<=0)return "Ожидание чтения";
            int share=(int)Math.Round(100*Speed[0]/sum);
            return "Всего "+sum.ToString("0.0")+" МБ/с     ·     слева "+share+" %     /     справа "+(100-share)+" %";
        }
    }
}
