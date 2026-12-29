using System;
using System.Linq;

static class ObjectiveTests {
    static void Expect(bool condition,string name){
        if(!condition)throw new Exception("Assessment: "+name);
    }
    static Run Clean(){
        var run=new Run(new Disk{Size=4*1048576,Sector=512,Model="Demo"},false);
        run.Execute(new Check());
        run.Health=EvidenceTests.SmartOk();
        run.After=EvidenceTests.SmartOk();
        return run;
    }
    public static void RunAll(){
        Run clean=Clean(),limited=Clean(),past=Clean(),growth=Clean();
        limited.Health=new Smart();limited.After=new Smart();
        Expect(limited.Grade==Grade.Limited&&limited.Score==100,"no SMART penalty");
        past.Health.Attr[5]=past.After.Attr[5]=3;
        Expect(past.Grade==Grade.Check&&past.Score==100,"existing reallocation");
        growth.Health.Attr[5]=3;growth.After.Attr[5]=4;
        Expect(growth.Grade==Grade.Danger&&growth.Score==100&&growth.Reason.Contains("с 3 до 4"),"new reallocation");
        foreach(int id in new[]{197,198}){
            var risk=Clean();risk.Health.Attr[id]=1;
            Expect(risk.Grade==Grade.Danger&&risk.Reason.Contains(id.ToString("X2")),"pending or uncorrectable");
        }
        foreach(bool write in new[]{false,true}){
            var r=Clean();
            if(write)r.After.WriteErrors="1";else r.After.ReadErrors="1";
            Expect(r.Grade==Grade.Danger&&r.KeyFinding.Contains("Рост"),"new uncorrected");
            r.Health=r.After;
            Expect(r.Grade==Grade.Check,"existing uncorrected");
        }
        var link=Clean();link.Health.Attr[199]=7;link.After.Attr[199]=7;
        Expect(link.Grade==Grade.Good,"old interface history");
        link.After.Attr[199]++;
        Expect(link.Grade==Grade.Check&&link.Score==100,"interface delta");
        var stop=new Run(clean.Disk,false);stop.Execute(new Check{fault=-1,code=1117});
        Expect(stop.Grade==Grade.Danger&&stop.Score==null&&Archive.Rank(stop.Report())==0,"interrupted but risk retained");
        Run tail=new Run(new Disk{Sector=512,Size=1048576+512},false);
        tail.Execute(new Check{fault=2,code=23});
        Expect(tail.Score==100m*1048576/(1048576+512)&&Archive.Rating(tail.Report())==tail.Score,"actual last block length");
        var huge=new Run(new Disk{Size=2000000000000L,Sector=512},false);
        huge.Processed=huge.Plan.Count;huge.Done=huge.Plan.Bytes-512;huge.Complete=true;huge.Errors=1;
        string almost=huge.Report();huge.Done-=512;
        Expect(huge.Percent!="100 %"&&Archive.Display(almost)==huge.Percent,"small defect not rounded to 100");
        Expect(Archive.Sorted(new[]{huge.Report(),almost},1)[0]==almost,"sort beyond shown precision");
        string legacy="DiskCheck 1.3\r\nОценка состояния    100 %";
        string[] reports={past.Report(),legacy,growth.Report(),limited.Report(),clean.Report()};
        Expect(Archive.Sorted(reports,1).Select(Archive.Rank).SequenceEqual(new[]{4,3,1,0,-1}),"priority before percentage");
        Expect(Archive.Sorted(reports,2).Select(Archive.Rank).SequenceEqual(new[]{0,1,3,4,-1}),"reverse risk order");
        var live=new Run(clean.Disk,TestMode.Deep);
        live.Health.Attr[5]=1;var snap=new Smart();snap.Attr[5]=2;
        Expect(!live.Observe(snap)&&live.Grade==Grade.Danger,"stop on growth with prior warning");
        var danger=new Run(clean.Disk,TestMode.Deep);
        danger.Health.Attr[197]=2;var next=new Smart{Warning=true,Prediction=true};next.Attr[197]=2;
        Expect(!danger.Observe(next)&&danger.Grade==Grade.Danger,"new prediction during existing alert");
        Console.WriteLine("Objective assessment, evidence groups, last block, rounding, SMART changes and legacy history OK");
    }
}
