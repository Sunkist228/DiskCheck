using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;

static class EvidenceTests {
    public static Smart SmartOk(){
        var s=new Smart{Rotating=true,Prediction=true,ReadErrors="0",WriteErrors="0"};
        foreach(int i in new[]{5,197,198,199})s.Attr[i]=0;return s;
    }
    static void Expect(bool value,string label){if(!value)throw new Exception("Evidence: "+label);}
    sealed class SharedSource:ISource {
        public Barrier Start;
        public bool Wait,Delay,Fault;
        public Dock Station;
        public int ExclusiveReads;
        public int Calls;
        public Smart Query(){
            var s=SmartOk();s.Hours="4321";s.Extra["Запуски и остановки"]="1234";s.Extra["Циклы парковки головок"]="8901";return s;
        }
        public void Read(long pos,int length){
            Calls++;
            if(Station!=null&&Station.Gate.IsWriteLockHeld)ExclusiveReads++;
            if(Wait&&Calls==1&&!Start.SignalAndWait(5000))throw new Exception("No simultaneous reads");
            if(Delay&&Calls==1)Thread.Sleep(190);
            if(Fault&&Calls==1)throw new Win32Exception(23);
        }
        public void Dispose(){}
    }
    static void SmartChecks(){
        var d=new Disk{Model="ST320LT0 20-9YG142",Size=320072933376L,Number=4};
        string json=@"{""smartctl"":{""exit_status"":0},""rotation_rate"":5400,""model_name"":""ST320LT020-9YG142"",""serial_number"":""DEMO10022"",""user_capacity"":{""bytes"":320072933376},""smart_status"":{""passed"":true},""power_on_time"":{""hours"":3200},""temperature"":{""current"":28},""ata_smart_attributes"":{""table"":[{""id"":5,""value"":100,""worst"":100,""raw"":{""value"":0}},{""id"":197,""raw"":{""value"":0}},{""id"":198,""raw"":{""value"":0}}]}}";
        Smart s=new Smart();
        Expect(SmartTool.Merge(d,s,json,"sat")&&s.FullEvidence&&s.Hours=="3200"&&s.Temp=="28"&&!s.Risk,"ATA parse");
        var bad=new Smart();
        Expect(!SmartTool.Merge(d,bad,json.Replace("320072933376","500000000000"),"sat")&&bad.Conflict&&!bad.Available,"wrong capacity");
        Expect(!SmartTool.Merge(d,new Smart(),json.Replace("ST320LT020","ABC"),"sat"),"wrong model");
        Expect(!SmartTool.Merge(d,new Smart(),json.Replace("status\":0","status\":2"),"sat"),"unavailable");
        var alert=new Smart();
        Expect(SmartTool.Merge(d,alert,json.Replace("true","false"),"sat")&&alert.Warning,"warning retained");
        var before=new Smart();
        Expect(SmartTool.Merge(d,before,json.Replace("status\":0","status\":32"),"sat")&&before.Risk&&before.PastThreshold,"historic threshold");
        var now=new Smart();
        Expect(SmartTool.Merge(d,now,json.Replace("status\":0","status\":16"),"sat")&&now.Warning,"threshold");
        var collision=SmartOk();collision.ToolSerial=s.ToolSerial;
        Expect(Dock.Duplicate(s,collision)!=null,"same serial");
        Expect(Dock.Duplicate(SmartOk(),SmartOk())==null,"no zero false positive");
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"vendor","smartmontools","bin","smartctl.exe");
        if(File.Exists(path))Expect(SmartTool.Execute(path,"-j -V").Contains("smartctl"),"bundled smartctl version only");
    }
    public static void RunAll(){
        SmartChecks();
        foreach(long size in new[]{120034123776L,320072933376L,500107862016L,2000398934016L,4294967808L,16000000000000L}){
            var p=new Plan(size,512,TestMode.Extended);long total=0,last=0;
            Expect(p.Bytes>=.15m*size&&p.Bytes<=.20m*size,"coverage "+size);
            for(long i=0;i<p.Count;i++){
                long pos=p.At(i);int length=p.Length(i);
                if(pos<last||p.Transition(i)!=(i==0||pos!=last))throw new Exception("overlap or position");
                total+=length;last=pos+length;
            }
            Expect(total==p.Bytes&&last==size,"tail");
        }
        var disk=new Disk{Model="demo",Number=1,Path="1",Size=8589934592L,Sector=512};
        var sample=new Run(disk,TestMode.Extended);
        sample.Execute(new SharedSource{Delay=true});
        Expect(sample.Grade==Grade.Sample&&sample.Category=="C"&&sample.Jumps.Slow==1&&sample.Linear.Slow==0&&sample.RetryCount==2&&sample.Confirmed==0,"jump and retry");
        Expect(sample.Stability=="100 %"&&sample.Linear.Requests+sample.Jumps.Requests==sample.Processed&&sample.Coverage!="100","stats");
        var fault=new Run(disk,TestMode.Extended);
        fault.Execute(new SharedSource{Fault=true});
        Expect(fault.Category=="Брак"&&fault.Jumps.Errors==1&&fault.RetryCount==0,"jump failure");
        var m=new Run(disk,TestMode.Extended);
        m.Measure(0,m.Plan.Unit,.7,0,0);m.VerySlow=1;m.Complete=true;m.Processed=m.Plan.Count;m.Done=m.Plan.Bytes;
        Expect(m.Grade==Grade.Sample,"jump alone does not reject");
        m.Measure(m.Plan.Unit,m.Plan.Unit,.8,0,1);m.VerySlow++;
        Expect(m.Grade==Grade.Check&&m.Category=="D","linear severe");
        var dock=new Dock();var mini=new Disk{Model="Demo",Size=16777216,Number=2,Sector=512,Path="2"};
        var x=new Run(mini,false){Paired=true};var y=new Run(mini,false){Paired=true};
        dock.Attach(0,x);dock.Attach(1,y);
        using(var gate=new Barrier(2)){
            var one=new SharedSource{Wait=true,Start=gate};var two=new SharedSource{Wait=true,Start=gate};
            var tx=x.Launch(()=>one,()=>true);var ty=y.Launch(()=>two,()=>true);
            Expect(Task.WaitAll(new[]{tx,ty},15000),"concurrent timeout");
        }
        foreach(var run in new[]{x,y}){
            Expect(run.Complete&&run.DuplicateSmart!=null&&run.Category=="B"&&run.Shared.Requests>0,"duplicates and actual overlap "+run.Fatal);
            Expect(run.Shared.Requests+run.Solo.Requests==run.Processed&&run.Report().Contains("совпали часы"),"report shared");
        }
        var saved=File.ReadAllText(x.SavedPath);
        using(var barrier=new Barrier(2)){
            var one=new SharedSource{Wait=true,Start=barrier,Station=dock,Delay=true};
            var two=new SharedSource{Wait=true,Start=barrier,Station=dock,Delay=true};
            var left=new Run(mini,false){Paired=true};var right=new Run(disk,TestMode.Extended){Paired=true};
            dock.Attach(0,left);dock.Attach(1,right);
            var pair=new[]{left.Launch(()=>one,()=>true),right.Launch(()=>two,()=>true)};
            Expect(Task.WaitAll(pair,15000)&&left.Complete&&right.Complete,"overlap and exclusive checks");
            Expect(one.ExclusiveReads>=2&&two.ExclusiveReads>=2&&one.ExclusiveReads==left.RetryCount&&two.ExclusiveReads==right.RetryCount,"only repeats are exclusive");
            Expect(left.Shared.Requests>=1&&right.Jumps.Slow>=1&&right.Category=="C","first requests concurrent");
        }
        Expect(saved.Contains("совпали часы")&&File.ReadAllText(y.SavedPath).Contains("совпали часы"),"persistent warning");
        var next=new Run(mini,false){Paired=true};
        dock.Attach(0,next);next.Launch(()=>new SharedSource(),()=>true).Wait();
        Expect(next.Category=="A"&&next.DuplicateSmart==null&&saved==File.ReadAllText(x.SavedPath),"slot reuse");
        x.After.Warning=true;Expect(x.Category=="D","disputed SMART");
        x.Errors=1;Expect(x.Category=="Брак","read error overrides");
        var good=new Run(mini,false);good.Health=SmartOk();good.After=SmartOk();good.Execute(new Check());
        Expect(good.Category=="A"&&LabelCard.Parse(good.Report()).Category=="A","label and grade");
        var modern=good.Report();
        var legacy=modern.Replace("Категория    A","").Replace("DiskCheck "+Package.Current,"DiskCheck 1.6.1");
        Expect(Archive.Rank(legacy)==-1&&Archive.Sorted(new[]{legacy,modern},1)[0]==modern,"isolate old ratings");
        good.Linear.Add(1048576,160,false);
        Expect(Archive.Sorted(new[]{good.Report(),modern},1)[0]==modern,"break ties by stability");
        Console.WriteLine("15% coverage, transition isolation, two re-reads, smartctl identity, duplicate SMART, concurrent reads and all classes OK");
    }
}
