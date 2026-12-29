using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class QueueTests {
    static void CheckIt(bool ok,string s){if(!ok)throw new Exception("Queue: "+s+" "+LabelQueue.Error);}
    static Run TestDisk(int i){
        var d=new Disk{Model="Демо HDD "+i.ToString("00"),Serial="DEMO-"+(500+i),Number=i%2==1?1:2,Path="USB"+i,Size=i%2==0?500107862016L:1000204886016L,Sector=512};
        var r=new Run(d,false){Done=d.Size,Complete=true,Finished=true};r.Processed=r.Plan.Count;
        r.Health=EvidenceTests.SmartOk();r.After=EvidenceTests.SmartOk();r.Linear.Add(1048576,10,false);
        if(i%4==0){r.Health.Attr[5]=0;r.After.Attr[5]=3;}
        if(i%5==0)r.VerySlow=1;
        r.MockSeconds=7500;
        return r;
    }
    public static void RunAll(){
        var q=LabelQueue.Current;q.Cards.Clear();q.Compact=true;q.First=0;q.Auto=true;
        var a=TestDisk(1);var b=TestDisk(2);
        LabelQueue.Collect(a,b);LabelQueue.Collect(a,b);CheckIt(q.Cards.Count==2,"duplicates");
        q.Auto=false;LabelQueue.Collect(TestDisk(3));CheckIt(q.Cards.Count==2,"disabled");
        q.Cards[0].Tag="Контроль";q.Save();LabelQueue.Reload();q=LabelQueue.Current;
        CheckIt(!q.Auto&&q.Cards.Count==2&&q.Cards[0].Tag=="Контроль"&&LabelQueue.Error==null,"persistence");
        q.Auto=true;
        q.Add(Enumerable.Range(3,23).Select(i=>LabelCard.Parse(TestDisk(i).Report())));
        CheckIt(q.Take(true)==21&&q.Take(false)==25,"full pages only");
        foreach(bool compact in new[]{true,false}){
            q.Compact=compact;
            int cap=LabelSheet.Capacity(compact);
            foreach(int offset in new[]{0,2,cap-1}){
                q.First=offset;
                using(var sheet=q.Make(q.Take(false))){
                    CheckIt(sheet.Pages==(offset+25+cap-1)/cap,"pagination");
                    CheckIt(sheet.Fits(210,297,new System.Drawing.RectangleF(5,5,200,287)),"fit");
                    CheckIt(sheet.Slot(0)==sheet.Slot(cap),"repeat coordinates");
                    CheckIt(sheet.Slot(cap-offset).X<20&&sheet.Slot(cap-offset).Y<15,"reset on page two");
                    if(offset==2&&compact)File.WriteAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"batch-test.pdf"),sheet.Pdf());
                }
            }
        }
        q.Compact=true;q.First=0;q.Printed(q.Take(true),false);
        CheckIt(q.Cards.Count==4&&q.Cards[0].Serial=="DEMO-522"&&q.Take(true)==0,"keep partial");
        q.Printed(q.Take(false),true);CheckIt(q.Cards.Count==0&&q.First==4,"resume offset");
        q.First=0;q.Save();
        Console.WriteLine("Batch OK: queue reload, duplicate and auto guards, 21/18 slots, page carry, print whole leaves 4 of 25");
    }
    public static void Render(Form parent){
        var q=LabelQueue.Current;q.Cards.Clear();q.First=0;q.Compact=true;
        q.Add(Enumerable.Range(1,21).Select(i=>LabelCard.Parse(TestDisk(i).Report())));
        q.Cards[0].Tag="Полка 2";
        using(var sheet=q.Make(21))File.WriteAllBytes("batch.pdf",sheet.Pdf());
        using(var form=new QueueForm(parent,q)){
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();form.Snapshot();
        }
        q.Cards.Clear();q.Save();
    }
}
