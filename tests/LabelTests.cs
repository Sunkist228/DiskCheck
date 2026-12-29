using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

static class LabelTests {
    static void Expect(bool ok,string s){if(!ok)throw new Exception("Labels: "+s);}
    static Run Example(bool risky){
        var disk=new Disk{Model=risky?"WDC WD5000AAKX":"TOSHIBA MQ01ABD100",Serial=risky?"DEMO-2-B702":"DEMO-1-A105",
            Path=risky?"DEMO-2":"DEMO-1",Number=risky?2:1,Size=risky?500107862016L:1000204886016L,Sector=512};
        var r=new Run(disk,TestMode.Deep){Paired=true,Complete=true,Finished=true,MockSeconds=7200,Done=disk.Size};
        r.Processed=r.Plan.Count;r.Health=EvidenceTests.SmartOk();r.After=EvidenceTests.SmartOk();r.Linear.Add(1048576,10,false);
        r.Health.Attr[5]=0;r.After.Attr[5]=risky?3:0;
        return r;
    }
    public static void RunAll(){
        Run a=Example(false),b=Example(true);
        var left=LabelCard.Parse(a.Report());var right=LabelCard.Parse(b.Report());
        Expect(left.Good&&left.Serial==a.Disk.Serial&&left.Cover=="100 %"&&left.Percent=="100 %","first");
        Expect(right.Warning&&right.Finding.Contains("Рост ATA 05")&&right.Serial==b.Disk.Serial&&right.Percent=="100 %","second warning");
        Expect(LabelCard.Parse(History.Compare(a,b))==null&&LabelCard.Parse("SMART")==null,"reject non-reports");
        var c=new Run(a.Disk,true);c.Execute(new Check());
        var sample=LabelCard.Parse(c.Report());
        Expect(sample.Cover!="100 %"&&sample.Percent=="100 %"&&sample.State.Contains("Выборка")&&!sample.Good,"sample");
        b.RecheckErrors=1;b.RecheckFailedBytes=b.Plan.Unit;
        var failed=LabelCard.Parse(b.Report());
        Expect(failed.Errors=="1"&&failed.Percent!="100 %","repeat");
        var stop=new Run(a.Disk,false);stop.Execute(new Check{fault=-1,code=23});
        var halted=LabelCard.Parse(stop.Report());
        Expect(halted.Finding.Contains("Прерван")&&halted.Errors=="3"&&halted.Percent=="—"&&halted.Warning,"interrupted");
        foreach(bool small in new[]{false,true})foreach(bool separate in new[]{false,true})foreach(int n in new[]{1,2}){
            using(var sheet=new LabelSheet(new[]{left,right}.Take(n).ToArray(),new string[n],small,separate)){
                Expect(sheet.Pages==(separate?n:1)&&sheet.Cards[0].Width==16*sheet.Width,"page size");
                Expect(!sheet.Fits(20,25,new RectangleF(0,0,20,25)),"reject narrow");
                if(separate)Expect(sheet.Fits(sheet.Width,sheet.Height,new RectangleF(0,0,sheet.Width,sheet.Height)),"roll");
                else Expect(sheet.Fits(210,297,new RectangleF(5,5,200,287)),"A4");
                string pdf=Encoding.ASCII.GetString(sheet.Pdf());
                Expect(pdf.StartsWith("%PDF-1.4")&&pdf.Contains("/Count "+sheet.Pages)&&pdf.EndsWith("%%EOF\n"),"document");
                if(!separate&&n==2&&!small){
                    using(var paper=new Bitmap(2100,700)){
                        paper.SetResolution(254,254);
                        using(var g=Graphics.FromImage(paper)){
                        g.PageUnit=GraphicsUnit.Millimeter;
                        g.Clear(Color.White);sheet.DrawPage(g,0,0,0);
                         }
                        Expect(paper.GetPixel(125,200).R>210&&paper.GetPixel(120,200).R<205&&paper.GetPixel(870,200).R<205&&paper.GetPixel(1569,200).R<205,"physical positions at 254 dpi");
                        paper.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"printed-test.png"));
                    }
                }
            }
        }
        Console.WriteLine("Labels OK: two IDs, risk, sample, interrupted and repeat errors, print area, 8 PDF layouts");
    }
    public static void Render(Form parent){
        Run a=Example(false),b=Example(true);
        var cards=new[]{LabelCard.Parse(a.Report()),LabelCard.Parse(b.Report())};
        using(var form=new LabelForm(parent,cards)){
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
            form.SnapshotLabels("labels",false);form.SnapshotLabels("roll",true);
        }
        var disk=new Disk{Number=12,Size=500107862016L,Model="SAMSUNG HD502HJ USB Device",Sector=512,Serial="0123456789ABCDEF12345678901234567890"};
        var run=new Run(disk,true);run.Execute(new Check());
        using(var form=new LabelForm(parent,new[]{LabelCard.Parse(run.Report())})){
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();Application.DoEvents();
            form.SnapshotLabels("single",true);
        }
        using(var pair=new PairForm(TestMode.Deep,new[]{a.Disk,b.Disk},parent.Icon,1)){
            pair.ShowInTaskbar=false;pair.Opacity=0;pair.Show();pair.Demo(a,b);Application.DoEvents();pair.Snapshot("pairlabels");
        }
    }
}

