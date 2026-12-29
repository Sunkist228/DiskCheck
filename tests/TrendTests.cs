using System;
using System.IO;

static class TrendTests {
    static void Check(bool ok,string name){
        if(!ok)throw new Exception("Trends: "+name);
    }
    static Smart SmartData(string serial,long crc){
        var s=EvidenceTests.SmartOk();
        s.ToolModel="Fixture HDD 123";s.ToolSerial=serial;s.Rotating=true;s.Protocol="sat";
        s.Attr[199]=crc;
        return s;
    }
    static Run Sample(long crc=0,TestMode mode=TestMode.Full,string serial="Fixture-1024",int blocks=8){
        var d=new Disk{Model="USB Bridge",Serial="Common Bridge",Sector=512,Size=blocks*Plan.Block,
            BridgeId="fixture-bridge-instance",Link="USB SuperSpeed",UsbModel="1234:abcd"};
        var r=new Run(d,mode){Health=SmartData(serial,crc),After=SmartData(serial,crc)};
        for(int i=0;i<r.Plan.Count;i++)r.Measure(r.Plan.At(i),r.Plan.Length(i),.01,0,i);
        r.Processed=r.Plan.Count;r.Done=r.Plan.Bytes;r.MainSeconds=.08;r.Complete=true;
        return r;
    }
    static string Report(Run r){
        r.PrepareTrends(()=>new string[0]);
        return r.Report();
    }
    public static void RunAll(){
        var first=Sample();
        string report=Report(first);
        Check(report.Contains("Снимок SMART v1")&&!report.Contains(first.Disk.BridgeId)&&
            LabelCard.Parse(report).Serial==first.Health.ToolSerial,"readable snapshot, no bridge path");
        var next=Sample(2);
        next.MainSeconds=.16;
        next.PrepareTrends(()=>new[]{report});
        Check(next.TrendWarning&&next.TrendLinkWarning&&next.Grade==Grade.Check&&next.TrendSummary.Contains("C7")&&next.TrendSummary.Contains("0 → 2")&&
            next.TrendDetails.Contains("P99 подряд")&&next.TrendDetails.Contains("Средняя скорость"),"counter change and performance");
        var subsequent=Sample(2);
        subsequent.PrepareTrends(()=>new[]{next.Report()});
        Check(!subsequent.TrendWarning&&subsequent.TrendSummary.Contains("без изменений"),"historical alert is not permanent");
        var oldFull=Sample();oldFull.Ended=oldFull.Date.AddDays(-2);
        var lastQuick=Sample(1,TestMode.Quick);lastQuick.Ended=lastQuick.Date.AddDays(-1);
        var future=Sample(3);future.Ended=future.Date.AddDays(1);
        subsequent.PrepareTrends(()=>new[]{Report(future),Report(oldFull),Report(lastQuick)});
        Check(subsequent.TrendSummary.Contains("1 → 2")&&subsequent.TrendDetails.Contains("P99 подряд"),"latest SMART and latest comparable performance");
        lastQuick.After.Attr.Remove(199);
        subsequent.PrepareTrends(()=>new[]{Report(lastQuick)});
        Check(!subsequent.TrendWarning,"unknown previous counter is not zero");
        foreach(var run in new[]{Sample(1,TestMode.Auto),Sample(1,TestMode.Quick),Sample(1,TestMode.Deep),Sample(1)}){
            if(run.Kind==TestMode.Full)run.Paired=true;
            run.PrepareTrends(()=>new[]{report});
            Check(run.TrendWarning&&!run.TrendDetails.Contains("P99 подряд"),"skip performance for "+run.Kind);
        }
        foreach(string link in new[]{null,"USB 2.0 High-Speed"}){
            var other=Sample(1);other.Disk.Link=link;
            other.PrepareTrends(()=>new[]{report});
            Check(other.TrendWarning&&!other.TrendDetails.Contains("P99 подряд"),"changed or unknown link");
        }
        var otherBridge=Sample(1);otherBridge.Disk.BridgeId="other-bridge";
        otherBridge.PrepareTrends(()=>new[]{report});
        Check(otherBridge.TrendWarning&&!otherBridge.TrendDetails.Contains("P99 подряд"),"same disk, different bridge");
        var otherModel=Sample(2);otherModel.Health.ToolModel=otherModel.After.ToolModel="Different model";
        foreach(var run in new[]{Sample(1,serial:"Fixture-1025"),Sample(1,blocks:9),otherModel}){
            run.PrepareTrends(()=>new[]{report});
            Check(!run.TrendWarning&&run.TrendSummary.Contains("Нет предыдущего"),"never match by bridge");
        }
        var conflict=Sample(2);conflict.Health.Conflict=true;
        var duplicate=Sample(2);duplicate.DuplicateSmart="duplicate";
        var changed=Sample(2);changed.After.ToolSerial="Fixture-1030";
        var partial=Sample(2);partial.After.PartialTool=true;
        var incomplete=Sample(2);incomplete.Complete=false;
        foreach(var run in new[]{conflict,duplicate,changed,partial,incomplete,Sample(1,serial:null),Sample(1,serial:"0000000000")}){
            bool loaded=false;
            run.PrepareTrends(()=>{loaded=true;return new[]{report};});
            Check(!loaded&&!run.TrendWarning&&!run.Report().Contains("Снимок SMART v1"),"unverified identity excluded");
        }
        var nvme=Sample();
        foreach(var s in new[]{nvme.Health,nvme.After}){
            s.Nvme=s.Ssd=true;s.Rotating=false;s.MediaErrors=0;s.Spare=99;s.Used=3;s.WearSource="NVMe Percentage Used";
            s.SetWrites(1600,512000,"NVMe Data Units Written");
        }
        string older=Report(nvme);
        var newer=Sample();
        newer.Health=nvme.Health;newer.After=nvme.After;
        newer.Health.Used=newer.After.Used=4;
        newer.After.SetWrites(3200,512000,"NVMe Data Units Written");
        newer.PrepareTrends(()=>new[]{older});
        Check(!newer.TrendWarning&&newer.TrendSummary.Contains("3 → 4")&&
            newer.TrendDetails.Contains("Записано хостом"),"wear and writes alone are no alert");
        newer.Health.MediaErrors=newer.After.MediaErrors=1;
        newer.PrepareTrends(()=>new[]{older});
        Check(newer.TrendWarning&&newer.TrendSummary.Contains("NVMe"),"NVMe media growth");
        next.PrepareTrends(()=>new[]{"DiskCheck 1.9.1\r\nСерийный номер     Fixture-1024",report.Replace("C7=0","C7=-1"),next.Report()});
        Check(!next.TrendWarning&&next.TrendSummary.Contains("Нет предыдущего"),"legacy, malformed and same report");
        next.PrepareTrends(()=>{throw new IOException();});
        Check(!next.TrendWarning&&next.Report().Contains("Снимок SMART v1"),"history unavailable");
        string unique=Guid.NewGuid().ToString("N");
        var original=Sample(serial:unique);History.Save(original);
        var saved=Sample(9,serial:unique);History.Save(saved);
        Check(saved.TrendWarning&&File.ReadAllText(saved.SavedPath)==saved.Report()&&
            Path.GetFileName(Path.GetDirectoryName(saved.SavedPath))=="fixture-history","test fixture save and load");
        Console.WriteLine("History identity, SMART trends, matching read conditions and fixture save OK");
    }
}
