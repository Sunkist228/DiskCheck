using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.ComponentModel;

static class DeepTests {
    sealed class Sim : ISource {
        public int Reads,Queries,Fail,Delay=0,Temp=30;
        public long Next;
        public void Read(long pos,int len) {
            Reads++;Next=pos+len;
            if(Reads==Fail)throw new Win32Exception(23);
            if(Delay>0&&(Reads==1||Reads>4))Thread.Sleep(Delay);
        }
        public void Dispose(){}
        public Smart Query(){Queries++;return new Smart{Temp=Temp.ToString(),ReadErrors="0"};}
    }
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
    public static void RunAll(){
        const int M=1048576;
        foreach(int unit in new[]{65536,262144,M})foreach(int sector in new[]{512,4096}){
            Disk d=new Disk{Size=12*M+sector,Sector=sector};
            var p=new Plan(d.Size,sector,TestMode.Deep,new DeepOptions(unit,55,true,3,259));
            long pos=3*sector;
            for(long i=0;i<p.Count;i++){Check(p.At(i)==pos&&p.Length(i)%sector==0&&p.Length(i)<=unit,"alignment");pos+=p.Length(i);}
            Check(pos==260*sector&&p.Bytes==257*sector,"inclusive bounds");
            var r=new Run(d,TestMode.Deep,new DeepOptions(unit,55,true,3,259));r.Execute(new Sim());
            Check(r.Complete&&r.Score==null&&r.State.Contains("Диапазон")&&r.Report().Contains("LBA 3–259"),"range grade");
            var full=new Run(d,TestMode.Deep,new DeepOptions(unit,60,true));
            var reader=new Sim();full.Execute(reader);
            Check(full.Done==d.Size&&reader.Next==d.Size&&full.Complete,"deep full tail");
        }
        var disk=new Disk{Model="Test",Size=M,Sector=512};
        foreach(long[] pair in new[]{new long[]{-1,4},new long[]{100,99},new long[]{0,2048}}){
            bool rejected=false;try{new Run(disk,TestMode.Deep,new DeepOptions(262144,55,true,pair[0],pair[1]));}catch(ArgumentException){rejected=true;}
            Check(rejected,"range validation");
        }
        var norm=new Run(disk,TestMode.Deep);
        for(int i=1;i<=100;i++)norm.Measure(0,512,i/1000.0,0);
        Check(norm.Quantile(50)==50&&norm.Quantile(95)==95&&norm.Quantile(99)==99,"percentiles");
        var repeated=new Run(disk,TestMode.Deep);
        var slow=new Sim{Delay=80};repeated.Launch(()=>slow,()=>true).Wait();
        Check(slow.Reads==6&&repeated.Confirmed==1&&repeated.Grade==Grade.Check&&repeated.Done==M&&repeated.Processed==4&&repeated.Hist.Sum()==4,"slow repeat");
        Check(repeated.Report().Contains("P99")&&repeated.Report().Contains("Перепроверено")&&File.ReadAllText(repeated.SavedPath)==repeated.Report(),"deep report");
        var rows=File.ReadAllLines(repeated.CsvPath);
        Check(rows.Length==5&&rows[1].EndsWith(";1;0")&&rows[4].Split(';')[2]=="2047","CSV repeated blocks");
        var uneven=new Run(new Disk{Size=513*262144+512,Sector=512},TestMode.Deep);
        uneven.Launch(()=>new Sim(),()=>true).Wait();
        rows=File.ReadAllLines(uneven.CsvPath);
        Check(rows.Length==513&&rows.Skip(1).Sum(x=>Int64.Parse(x.Split(';')[5]))==uneven.Disk.Size,"CSV coverage");
        for(int i=2;i<rows.Length;i++)Check(Int64.Parse(rows[i-1].Split(';')[2])+1==Int64.Parse(rows[i].Split(';')[1]),"contiguous cells");
        var fault=new Run(disk,TestMode.Deep);var bad=new Sim{Delay=80,Fail=5};
        fault.Execute(bad);Check(fault.RecheckErrors==1&&fault.Grade==Grade.Danger&&fault.Score==75&&fault.RecheckFailedBytes==262144,"repeat error");
        var once=new Run(disk,TestMode.Deep);var hard=new Sim{Fail=2,Delay=80};
        once.Execute(hard);Check(hard.Reads==4&&once.Errors==1,"no retry on failure");
        var temp=new Run(disk,TestMode.Deep);var hot=new Sim{Temp=58};
        temp.Launch(()=>hot,()=>true).Wait();
        Check(hot.Reads==0&&temp.Fatal!=null&&temp.Score==null,"prevent hot start");
        var two=new Run(disk,TestMode.Deep);two.Health=new Smart{Temp="27",ReadErrors="0"};two.Observe(two.Health);
        Check(!two.Observe(new Smart{Temp="57",ReadErrors="0"})&&two.PeakTemp==57,"live thermal cut");
        var wear=new Smart{Wear="100"};Check(wear.Risk,"wear warning");
        Console.WriteLine("Deep scan, LBA range, tail, percentiles, repeated reads, error isolation, temperature and wear OK");
    }
}
