using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

static class AutoTests {
    const long M=Plan.Block;
    static Disk Demo(long n){return new Disk{Model="Fixture HDD",Serial="DEMO01",Sector=512,Size=n,Number=8};}
    static void Expect(bool ok,string msg){if(!ok)throw new Exception("Auto: "+msg);}
    sealed class Source:ISource {
        public int Queries,Calls;
        public long Fault=-1;
        public Func<int,Smart> GetSmart;
        public Action<int> OnRead;
        public HashSet<long> Visited=new HashSet<long>();
        public Smart Query(){
            Queries++;
            if(GetSmart!=null)return GetSmart(Queries);
            var s=EvidenceTests.SmartOk();s.Temp="28";return s;
        }
        public void Read(long pos,int length){
            Calls++;
            Visited.Add(pos);
            if(OnRead!=null)OnRead(Calls);
            if(pos==Fault)throw new Win32Exception(23);
        }
        public void Dispose(){}
    }
    static Run Scan(Disk disk,Source reader,Func<long,double> ms=null){
        var run=new Run(disk,TestMode.Auto){MockReadMs=ms??(x=>8)};
        run.Launch(()=>reader,()=>{throw new Exception("unexpected prompt");}).Wait();
        Expect(run.SaveError==null&&run.SavedPath!=null&&File.ReadAllText(run.SavedPath)==run.Report(),"saved report "+run.SaveError);
        Expect(run.Processed==reader.Visited.Count&&run.Processed+run.RetryCount==reader.Calls,"no overlaps");
        return run;
    }
    static void Plans(){
        foreach(int sector in new[]{512,4096})foreach(long n in new[]{(long)sector,4096*M,4096*M+sector,16384*M+sector,1000000000000L,40000000000000L}){
            var sample=new Plan(n,sector,TestMode.Auto,null,71);
            var again=new Plan(n,sector,TestMode.Auto,null,71);
            var changed=new Plan(n,sector,TestMode.Auto,null,72);
            Expect(sample.Sparse==(n>4096*M)&&sample.Count<=16384,"bounded");
            bool shifted=false;
            long total=0;
            for(long i=0;i<sample.Count;i++){
                long at=sample.At(i);
                Expect(at==again.At(i)&&at%sector==0&&sample.Length(i)%sector==0,"seed and alignment");
                if(at!=changed.At(i))shifted=true;
                if(i>0)Expect(at>=sample.At(i-1)+sample.Length(i-1),"monotone");
                total+=sample.Length(i);
            }
            Expect(total==sample.Bytes&&sample.Sparse==shifted&&sample.At(0)==0&&
                sample.At(sample.Count-1)+sample.Length(sample.Count-1)==n,"tail, rotation");
            if(!sample.Sparse)continue;
            var near=sample.Expand(new long[]{0,M,M,2*M,n-sector,sample.At(sample.Count/2)});
            var whole=near.Expand(null);
            Expect(near.Bytes>sample.Bytes&&whole.Bytes==n&&!whole.Sparse,"gap fill");
            var seen=new HashSet<long>();total=0;
            for(long i=0;i<(n<100000*M?whole.Count:near.Count);i++){
                long at=whole.At(i);
                Expect(seen.Add(at)&&at>=0&&at<n,"unique address");
                if(i<sample.Count)Expect(at==sample.At(i),"stable indices");
                if(i>0)Expect(whole.Transition(i)==(whole.At(i-1)+whole.Length(i-1)!=at),"physical jumps");
                total+=whole.Length(i);
            }
            Expect(total==(n<100000*M?n:near.Bytes),"exact bytes");
        }
        var p=new Plan(128L*1024*M,512,TestMode.Auto);
        var e=p.Expand(new[]{M,2*M});
        Expect(!e.Transition(p.Count+30)&&e.At(p.Count+30)==34*M,"adjacent fragments");
    }
    public static void RunAll(){
        Plans();
        var d=Demo(8192*M+512);
        var source=new Source();
        var clean=Scan(d,source);
        Expect(clean.Category=="C"&&clean.Plan.Sparse&&clean.Score==100&&clean.EvidenceLevel=="Низкая"&&
            clean.Progress==1&&source.Queries==2&&clean.Samples==2&&LabelCard.Parse(clean.Report()).Test=="Авто","clean sample, cache, label");
        var small=Scan(Demo(32*M),new Source());
        Expect(small.Category=="A"&&small.EvidenceLevel=="Высокая"&&small.Done==32*M,"small full");
        var slow=Scan(d,new Source(),p=>p==M?80:8);
        Expect(slow.Plan.Sparse&&slow.Processed>clean.Processed&&slow.RetryCount==2&&slow.Category=="C"&&slow.AutoReport.Contains("Центры LBA"),"neighbours");
        var severe=Scan(d,new Source(),p=>p==M?550:8);
        Expect(!severe.Plan.Sparse&&severe.Done==d.Size&&severe.Category=="D"&&severe.Solo.Severe==1&&
            severe.Cells.Sum(x=>x.Bytes)==d.Size&&severe.Progress==1&&severe.AutoReport.Contains("остаток диска"),"severe full");
        var next=Scan(d,new Source(),p=>p==M?80:p==5*M?170:8);
        Expect(next.Complete&&next.Done==d.Size,"new slow neighbour");
        var badNeighbor=Scan(d,new Source{Fault=6*M},p=>p==M?80:8);
        Expect(badNeighbor.Errors==1&&badNeighbor.Grade==Grade.Danger&&!badNeighbor.Complete&&badNeighbor.RetryCount==0,"neighbour error");
        var silent=Scan(d,new Source{GetSmart=i=>new Smart()});
        var disabled=Scan(d,new Source{GetSmart=i=>new Smart{SmartDisabled=true,Rotating=true,ToolSerial="DISK2"}});
        Expect(disabled.Complete&&disabled.Grade==Grade.Sample&&disabled.Done==clean.Done&&disabled.AutoReport.Contains("SMART выключен"),"no automatic full scan with SMART switched off");
        Expect(silent.Done==d.Size&&silent.Category=="B"&&silent.EvidenceLevel=="Ограниченная"&&
            silent.CellInfo(511).Contains("Границы ячейки LBA"),"missing SMART, map");
        var failed=Scan(d,new Source{Fault=M});
        Expect(failed.Processed==2&&failed.Errors==1&&failed.Grade==Grade.Danger&&failed.Score==null&&failed.Fatal!=null,"stop on first error");
        var warn=Scan(d,new Source{GetSmart=i=>new Smart{Prediction=true,Warning=true}});
        Expect(warn.Processed==0&&warn.Grade==Grade.Danger&&warn.Fatal!=null,"preflight");
        var changed=Scan(d,new Source{GetSmart=i=>{var s=EvidenceTests.SmartOk();s.ToolSerial="SERIAL"+i;return s;}},p=>p==M?80:8);
        Expect(changed.SourceConflict&&changed.Grade==Grade.Check&&changed.Fatal!=null&&changed.RetryCount==0,"device change");
        var heat=Scan(d,new Source{GetSmart=i=>new Smart{Temp=i==1?"26":"57"}});
        Expect(!heat.Complete&&heat.PeakTemp==57&&heat.Processed==clean.Processed,"temperature between stages");
        var risk=Scan(d,new Source{GetSmart=i=>{var s=EvidenceTests.SmartOk();if(i>1)s.Attr[197]=2;return s;}});
        Expect(!risk.Complete&&risk.Grade==Grade.Danger&&risk.Processed==clean.Processed,"new C5");
        var cancel=new Run(d,TestMode.Auto);
        cancel.Execute(new Source{OnRead=i=>{if(i==clean.Processed)cancel.Stop();}});
        Expect(cancel.Cancelled&&!cancel.Complete&&cancel.Plan.Sparse&&cancel.Score==null,"cancel on stage boundary");
        var big=Demo(1000000000000L);
        var fast=new Run(big,true);fast.Execute(new Check());
        var longer=new Run(big,TestMode.Extended){MockReadMs=p=>p==M?155:8};longer.Execute(new Check());
        Expect(longer.Stability!=fast.Stability&&Archive.Sorted(new[]{fast.Report(),longer.Report()},1)[0]==longer.Report(),"sample coverage before stability");
        Pair();
        Media();
        Console.WriteLine("Auto sampling, gap fill, LBA range, alerts, cancellation, sorting, SSD heat and counters OK");
    }
    static void Pair(){
        // Force a real overlap on the second block, then use tagged timings for
        // reproducibility. Both repeats must run under the dock's exclusive gate.
        using(var sync=new Barrier(2)){
            var dock=new Dock{Balanced=false};
            var a=new Run(Demo(8192*M),TestMode.Auto){Paired=true,MockReadMs=x=>x==M?550:6};
            var b=new Run(Demo(8192*M),TestMode.Auto){Paired=true,MockReadMs=x=>6};
            b.Disk.Number=9;
            dock.Attach(0,a);dock.Attach(1,b);
            Action<int> wait=i=>{if(i==2&&!sync.SignalAndWait(5000))throw new Exception("Auto pair timeout");};
            var left=new Source{OnRead=wait};var right=new Source{OnRead=wait};
            var tasks=new[]{a.Launch(()=>left,()=>true),b.Launch(()=>right,()=>true)};
            Expect(Task.WaitAll(tasks,15000)&&a.SharedOnlyDelay&&a.Category=="C"&&b.Category=="C"&&
                a.Processed>b.Processed&&a.RetryCount==2&&a.Shared.Severe==1&&left.Queries==4&&right.Queries==2,
                "shared latency, isolated retries, final SMART and independent stages");
        }
    }
    static void Media(){
        var d=Demo(128*M);
        var s=EvidenceTests.SmartOk();s.Rotating=false;
        var unknown=new Run(d,false){Health=s,After=s};unknown.Execute(new Check());
        Expect(unknown.Grade==Grade.Limited&&unknown.MediaAssessment.Contains("не подтверждён"),"unknown type");
        var nv=new Smart();
        string text="{\"smartctl\":{\"exit_status\":0},\"model_name\":\"Fixture HDD\",\"user_capacity\":{\"bytes\":"+d.Size+
            "},\"nvme_smart_health_information_log\":{\"data_units_written\":12345,\"percentage_used\":15}}";
        Expect(SmartTool.Merge(d,nv,text,"auto")&&nv.WrittenBytes==12345L*512000,"NVMe host writes");
        var at=new Smart();
        string sata=text.Substring(0,text.IndexOf("\"nvme_"))+
            "\"rotation_rate\":0,\"ata_smart_attributes\":{\"table\":[{\"id\":241,\"name\":\"Host_Writes_32MiB\",\"raw\":{\"value\":32}}]}}";
        Expect(SmartTool.Merge(d,at,sata,"sat")&&at.WrittenBytes==1024*M,"SATA explicit units");
        var other=new Smart();
        Expect(SmartTool.Merge(d,other,sata.Replace("Host_Writes_32MiB","Total_LBAs_Written"),"sat")&&other.WrittenBytes<0,"ambiguous unit");
        foreach(bool paired in new[]{false,true}){
            var r=new Run(d,TestMode.Full){Paired=paired,Health=new Smart{Ssd=true,Temp="30"}};
            r.Observe(r.Health);
            for(int i=0;i<128;i++){
                r.Measure(i*M,(int)M,i<64?.004:.01,0,i);
                if(i==63||i==127)r.Observe(new Smart{Ssd=true,Temp=i==63?"36":"47"});
            }
            Expect(r.ThermalSlowdown==!paired&&(paired||r.Grade==Grade.Check),"thermal correlation gated by conditions");
        }
    }

    // Count exact intersections over every placement of a contiguous fault of
    // fixed width. Speed and seek penalty are explicit model inputs, not hardware results.
    public static void Benchmark(){
        const long size=1000000000000L;
        foreach(var mode in new[]{TestMode.Quick,TestMode.Auto,TestMode.Extended,TestMode.Full}){
            var plan=new Plan(size,512,mode,null,71);
            long jumps=0,previousEnd=0,missed=0;
            for(long i=0;i<plan.Count;i++){
                long start=plan.BlockIndex(i);
                if(plan.Transition(i))jumps++;
                missed+=Math.Max(0,start-previousEnd-63);
                previousEnd=start+1;
            }
            long placements=plan.BlockCount-63;
            Console.WriteLine("{0}: clean model {1:F1}s at 100 MB/s + 12 ms/jump, single-block hits {2}/{3}, 64 MiB cluster hits {4}/{5}",
                mode,plan.Bytes/1e8+jumps*.012,plan.Count,plan.BlockCount,placements-missed,placements);
        }
        // Independent, labelled full-read fixtures. A transport warning or
        // a request for a recheck is not equivalent to rejecting the drive.
        int falseRejects=0,misses=0,positives=0,negatives=0;
        for(int i=0;i<64;i++){
            var d=Demo((128+i)*M+(i/4%2)*512L);
            bool failure=i%4>=2;
            var r=new Run(d,TestMode.Auto){Health=EvidenceTests.SmartOk()};
            int baseMs=(i%4==1?35:8)+i/4;
            r.MockReadMs=x=>baseMs+x/M%7;
            r.Execute(new Source{Fault=i%4==2?i*M:-1});
            if(r.Complete){
                r.After=EvidenceTests.SmartOk();
                if(i%4==1)r.After.Attr[199]=1+i/4;
                if(i%4==3)r.After.Attr[197]=1+i/4;
            }
            if(failure){positives++;if(r.Grade!=Grade.Danger)misses++;}
            else{negatives++;if(r.Grade==Grade.Danger)falseRejects++;}
        }
        Console.WriteLine("Full synthetic cases: false high-risk flags {0}/{1}, missed read failures or C5 {2}/{3}",falseRejects,negatives,misses,positives);
        Expect(misses==0&&falseRejects==0,"labelled fixtures");
    }
}
