using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;

static class LatencyTests {
    const int M=1048576;
    static void Expect(bool ok,string message){
        if(!ok)throw new Exception("Latency: "+message);
    }
    static Run Start(int count,bool pair=false,bool repeat=true){
        var r=new Run(new Disk{Size=count*(long)M,Sector=512},TestMode.Full,new DeepOptions(M,55,repeat));
        if(pair){r.Paired=true;new Dock().Attach(0,r);}
        return r;
    }
    static void Add(Run r,int ms,bool shared=false){
        long i=r.Processed;
        r.Measure(r.Plan.At(i),M,ms/1000.0,0,i,shared);
        r.Processed++;r.Done+=M;
        if(ms>=500)r.VerySlow++;else if(ms>=150)r.Slow++;
    }
    sealed class RepeatReader:IReader {
        public Dock Dock;
        public bool Fail,Delay;
        public int Reads;
        public void Read(long position,int length){
            Expect(Dock==null||Dock.Gate.IsWriteLockHeld,"repeats must exclude adjacent reader");
            Reads++;
            if(Fail)throw new Win32Exception(23);
            if(Delay&&Reads==2)Thread.Sleep(85);
        }
    }
    static void Finish(Run r,bool fail=false,bool delay=false){
        var reader=new RepeatReader{Dock=r.Dock,Fail=fail,Delay=delay};
        Expect(r.Revisit(reader)&&reader.Reads==r.RetryCount,"retry counts");
        Expect(!r.SharedOnlyDelay,"no exemption before completion");
        r.Rechecking=false;r.Complete=true;
    }
    public static void RunAll(){
        var p=Start(1001);
        Expect(p.P999=="—","empty percentile");
        for(int i=0;i<998;i++)Add(p,2);
        Add(p,12);Add(p,2500);
        Expect(p.P999==12.0.ToString("0.0")&&p.Quantile(99)==2,"nearest rank of 999 / 1000");
        Add(p,2000);
        Expect(p.P999==">1000"&&p.Telemetry().Contains("P99,9    >1000"),"open bucket");

        var local=Start(172);
        for(int i=0;i<172;i++)Add(local,i<100?35:i==164||i==167||i==171?65:5);
        Expect(local.LocalConcern&&local.Telemetry().Contains("Скопление    LBA 335872–352255"),"three anomalies spanning 8 MiB");
        Expect(local.SuspectOffsets().SequenceEqual(new long[]{164L*M,167L*M,171L*M}),"local threshold below global one");
        Finish(local);
        Expect(local.RetryCount==6&&local.LocalConcern&&local.Grade==Grade.Check,"isolated clusters retained");
        var scattered=Start(29);
        for(int i=0;i<29;i++)Add(scattered,i==20||i==23||i==28?80:5);
        Expect(!scattered.LocalConcern,"three events spanning 9 MiB");
        var different=Start(20,true);
        for(int i=0;i<20;i++)Add(different,i>=16?80:5,i>=16);
        Expect(!different.LocalConcern&&different.Telemetry().Contains("недостаточно последовательных"),"never mix load conditions for baseline");
        var stable=Start(24);
        for(int i=0;i<24;i++)Add(stable,i>=20?70:20);
        Expect(!stable.LocalConcern&&!stable.SuspectOffsets().Any(),"below four times local median");

        var shared=Start(24,true);
        for(int i=0;i<24;i++)Add(shared,i==20?600:i>20?80:5,true);
        Expect(shared.LocalConcern&&!shared.SharedOnlyDelay,"shared before repeats");
        Finish(shared);
        Expect(shared.SharedOnlyDelay&&!shared.LocalConcern&&shared.RetryCount==8&&shared.Grade==Grade.Limited&&
            shared.LatencySummary.Contains("совместном")&&shared.Telemetry().Contains("изолированных"),"all significant addresses isolated");
        var mixed=Start(2,true);Add(mixed,550,true);Add(mixed,160);
        Finish(mixed);
        Expect(!mixed.SharedOnlyDelay&&mixed.Grade==Grade.Check,"a solo delay cannot be waived");
        var unverified=Start(1,true,false);Add(unverified,600,true);Finish(unverified);
        Expect(!unverified.SharedOnlyDelay&&unverified.RetryCount==0,"disabled retries");
        var cutoff=Start(65,true);
        for(int i=0;i<65;i++)Add(cutoff,500+i,true);
        var offsets=cutoff.SuspectOffsets().ToArray();
        Expect(offsets.Length==16&&offsets.First()==64*M&&offsets.Last()==49*M,"highest-priority offsets");
        Finish(cutoff);
        Expect(!cutoff.SharedOnlyDelay&&cutoff.RetryCount==128,"unverified significant address");
        var failed=Start(1,true);Add(failed,600,true);Finish(failed,true);
        Expect(!failed.SharedOnlyDelay&&failed.RecheckErrors==1&&!failed.SuspectOffsets().Any()&&failed.Grade==Grade.Danger,"failed repeat");
        var confirmed=Start(17,true);
        for(int i=0;i<17;i++)Add(confirmed,i==16?70:4,true);
        Finish(confirmed,false,true);
        Expect(confirmed.LocalConcern&&confirmed.Confirmed==1&&!confirmed.SharedOnlyDelay,"confirmed local anomaly");
        var sparse=new Run(new Disk{Size=8192L*M,Sector=512},TestMode.Extended);
        Add(sparse,600);Add(sparse,190);
        Expect(sparse.SuspectOffsets().SequenceEqual(new long[]{M}),"skip jumps");
        Console.WriteLine("Local latency, P99.9, LBA clusters, isolated retries and suspect offsets OK");
    }
}
