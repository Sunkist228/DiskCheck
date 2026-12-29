using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
class Check : IReader {
    public int calls, fault, code;
    public void Read(long pos, int len) {
        calls++;
        if(calls==fault || fault==-1) throw new System.ComponentModel.Win32Exception(code);
    }
    static void Assert(bool ok,string s) {if(!ok)throw new Exception(s);}
    sealed class PaintProbe:ActionButton {
        public void PaintFrame(Bitmap image){
            using(Graphics g=Graphics.FromImage(image))
            using(var e=new PaintEventArgs(g,ClientRectangle))OnPaint(e);
        }
    }
    static bool RepaintTest(){
        foreach(float z in new[]{.85f,1f,1.25f,1.5f,2f}){
            int w=(int)(163*z),h=(int)(42*z);
            using(var b=new PaintProbe{Width=w,Height=h,ScaleFactor=z})
            using(var clean=new Bitmap(w,h))
            using(var reused=new Bitmap(w,h)){
                foreach(int k in new[]{4,5,7,2,6,3,1,0}){
                    b.BackColor=k==5||k==6?Theme.Tile:Theme.Panel;
                    using(Graphics g=Graphics.FromImage(clean))g.Clear(b.BackColor);
                    using(Graphics g=Graphics.FromImage(reused))g.Clear(Color.Black);
                    b.Kind=4;b.AlignLeft=false;b.Text="Два диска";b.Glyph="dual";b.PaintFrame(reused);
                    b.Kind=k;b.AlignLeft=k==7;b.Text=k==7?"Нет USB-дисков":"История";b.Glyph=k==7?"":"history";b.Enabled=k!=7;
                    b.PaintFrame(reused);b.PaintFrame(clean);
                    for(int i=0;i<w;i++)for(int j=0;j<h;j++){
                        if(clean.GetPixel(i,j)!=reused.GetPixel(i,j)){
                            Console.WriteLine("Repaint failed: style {0}, scale {1}, pixel ({2},{3})",k,z,i,j);return false;
                        }
                    }
                }
            }
        }
        Console.WriteLine("Repaint OK: 8 button styles at 85/100/125/150/200 percent");return true;
    }
    [STAThread] static int Main(string[] args) {
        try{
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            RunChecks(args);
            return Environment.ExitCode;
        }catch(Exception error){
            Console.Error.WriteLine("CHECK FAILED: "+error);
            return 1;
        }
    }
    static void RunChecks(string[] args) {
        if(args.Contains("--verify-github")){Updates.TestFeed();return;}
        if(args.Contains("--verify-published")){Updates.TestPublished();return;}
        if(args.Contains("--probe-failure")){PairForm.SwapChecks(true);return;}
        if(args.Contains("swap")){PairForm.SwapChecks();return;}
        if(args.Contains("menus")){
            var disks=new[]{new Disk{Model="Test A",Path="a",Number=1,Size=1048576,Sector=512},new Disk{Model="Test B",Path="b",Number=2,Size=2097152,Sector=512}};
            if(args.Contains("usb")){
                disks=Disk.List().ToArray();
                if(disks.Length<2){Console.WriteLine("Fewer than two disks visible.");Environment.ExitCode=2;return;}
                foreach(var item in disks)Console.WriteLine("Disk "+item.Number+" "+item.Model+" "+item.Size);
            }
            using(var pair=new PairForm(TestMode.Quick,disks,SystemIcons.Application,1)){
                pair.ShowInTaskbar=false;pair.Opacity=0;pair.Show();Application.DoEvents();
                pair.ExerciseSelections();
            }
            return;
        }
        if(args.Contains("paint")){Environment.ExitCode=RepaintTest()?0:1;return;}
        if(args.Contains("usb")) {foreach(Disk a in Disk.List()) Console.WriteLine(a.Model+" "+a.Size+" "+a.Sector+" "+a.Connection);return;}
        long m=1048576;
        foreach(int sector in new[]{512,4096})foreach(long n in new[]{sector, m-4096,m, m+4096, 259*m, 1000204886016L, 40000000000000L})foreach(bool q in new[]{false,true}){
            Plan p=new Plan(n,sector,q);
            long last=0,total=0;
            for(long i=0;i<p.Count;i+=q||p.Count<10000?1:Math.Max(1,p.Count/500)){
                long x=p.At(i);int l=p.Length(i);
                Assert(x%sector==0 && l%sector==0 && x>=last && x+l<=n && l>0,"alignment");
                last=x+l; total+=l;
            }
            Assert(p.At(0)==0 && p.At(p.Count-1)+p.Length(p.Count-1)==n,"ends");
            if(q||p.Count<10000)Assert(total==p.Bytes,"bytes");
            if(!q)Assert(p.Bytes==n,"full");
            if(q&&n>1024*m)Assert(p.Bytes<n,"sample");
        }
        Disk d=new Disk{Size=12*m,Model="Sample",Number=1,Sector=512,Serial="123",Path="USB1"};
        Run t=new Run(d,false);t.Execute(new Check());
        Assert(t.Complete && t.Done==d.Size && t.Errors==0 && t.Verdict().Contains("прочитан"),"full pass");
        t=new Run(d,false);t.Stop();t.Execute(new Check());Assert(!t.Complete && t.Done==0,"cancel");
        t=new Run(d,false);t.Execute(new Check{fault=1,code=23});Assert(t.Errors==1&&t.Done<d.Size&&t.Verdict().Contains("Ошиб"),"CRC");
        t=new Run(d,false);t.Execute(new Check{fault=2,code=1167});Assert(!t.Complete&&t.Fatal!=null,"disconnect");
        t=new Run(d,false);t.Execute(new Check{fault=-1,code=1117});Assert(!t.Complete&&t.Errors==3,"halt");
        t=new Run(d,false);t.Pause(true);var reader=new Check();var thread=new Thread(()=>t.Execute(reader));thread.Start();Thread.Sleep(60);Assert(reader.calls==0,"pause");t.Stop();Assert(thread.Join(2000),"stop paused");
        Assert(d.Same(d)&&!d.Same(new Disk{Number=1,Size=12*m,Model="Sample",Path="USB1",Sector=512,Serial="321"}),"changed disk");
        var b=new byte[512];b[0]=1;b[2]=197;b[7]=3;b[511]=55;
        var health=Smart.Parse(b);
        Assert(health.Risk&&health.Attr[197]==3,"SMART C5");
        b[511]=56; Assert(!Smart.Parse(b).Available,"checksum");
        d.Size=1000204886016;d.Model="TOSHIBA MQ01ABD100";d.Serial="DEMO-HDD1";
        t=new Run(d,true);t.Execute(new Check());
        Assert(t.Report().Contains("Выборка")&&t.Report().Contains("Недоступен")&&t.Report().Contains(d.Serial),"report");
        DetailedChecks(d, t);
        ParallelChecks();
        DeepTests.RunAll();
        ObjectiveTests.RunAll();
        AutoTests.RunAll();
        if(args.Contains("benchmark"))AutoTests.Benchmark();
        LatencyTests.RunAll();
        TrendTests.RunAll();
        EvidenceTests.RunAll();
        BridgeTests.RunAll();
        UpdateTests.RunAll(args.Contains("render"));
        LabelTests.RunAll();
        QueueTests.RunAll();
        PairForm.SwapChecks();
        History.Save(t);
        Assert(History.Load().Contains(t.Report()),"history");
        var fixture=new byte[3*1048576+4096];
        new Random(17).NextBytes(fixture);
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"read-test.bin");
        File.WriteAllBytes(path,fixture);
        var testDisk=new Disk{Size=fixture.Length,Sector=4096};
        using(var raw=new Raw(testDisk,path)){
            Run actual=new Run(testDisk,false);
            actual.Execute(raw);
            Assert(actual.Complete&&actual.Done==fixture.Length&&actual.Errors==0,"native read "+actual.Fatal);
            foreach(int size in new[]{65536,262144,1048576}){
                var test=new Run(testDisk,TestMode.Deep,new DeepOptions(size,55,true));
                test.Execute(raw);
                Assert(test.Complete&&test.Done==fixture.Length&&test.Processed==test.Plan.Count,"native deep read");
                var area=new Run(testDisk,TestMode.Deep,new DeepOptions(size,55,true,3,259));
                area.Execute(raw);
                Assert(area.Complete&&area.Done==257L*4096&&area.Score==null,"native range");
            }
            bool blocked=false;
            try{raw.Read(4096,1048576+4096);}catch(ArgumentOutOfRangeException){blocked=true;}
            Assert(blocked,"oversize");
        }
        Assert(File.ReadAllBytes(path).SequenceEqual(fixture),"fixture unchanged");
        var path2=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"read-test-second.bin");
        var fixture2=new byte[9*1048576+512];
        new Random(98).NextBytes(fixture2);File.WriteAllBytes(path2,fixture2);
        var disk2=new Disk{Size=fixture2.Length,Sector=512};
        using(var raw1=new Raw(testDisk,path))
        using(var raw2=new Raw(disk2,path2))
        using(var gate=new Barrier(2)){
            Run left=new Run(testDisk,TestMode.Extended),right=new Run(disk2,TestMode.Extended);
            Task.WaitAll(Task.Run(()=>{gate.SignalAndWait();left.Execute(raw1);}),Task.Run(()=>{gate.SignalAndWait();right.Execute(raw2);}));
            Assert(left.Complete&&right.Complete&&left.Done==fixture.Length&&right.Done==fixture2.Length,"native concurrent");
        }
        Assert(File.ReadAllBytes(path).SequenceEqual(fixture)&&File.ReadAllBytes(path2).SequenceEqual(fixture2),"both unchanged");
        Console.WriteLine("Two file handles, 512 and 4096 tails, byte-for-byte unchanged OK");
        Console.WriteLine("Native read, final 4096 bytes, unchanged file, report & history OK");
        if(args.Contains("render")){
            using(var f=new App(true)){
                f.ShowInTaskbar=false; f.Opacity=0; f.Show(); f.Sample(d); Application.DoEvents();
                RenderExtra(f);
                LabelTests.Render(f);
                QueueTests.Render(f);
                foreach(string label in new[]{"idle","running","done","empty","deepstats","auto"}){
                    f.Preview(label); Application.DoEvents();
                    using(Bitmap im=new Bitmap(f.ClientSize.Width,f.ClientSize.Height)){
                        f.Surface.DrawToBitmap(im,new Rectangle(Point.Empty,im.Size)); im.Save(label+".png");
                    }
                }
            }
        }
        if(!RepaintTest()){Environment.ExitCode=1;return;}
        Console.WriteLine("OK");
    }
    sealed class Source : ISource {
        public readonly Barrier Gate;
        public readonly int Fail;
        public int Reads;
        public Source(Barrier gate,int fail){Gate=gate;Fail=fail;}
        public Smart Query(){return new Smart{Temp=Reads==0?"26":"28",ReadErrors="0"};}
        public void Read(long pos,int len){
            if(++Reads==1&&Gate!=null&&!Gate.SignalAndWait(5000))throw new Exception("No parallel reader");
            if(Reads==Fail)throw new System.ComponentModel.Win32Exception(1167);
        }
        public void Dispose(){}
    }
    static void ParallelChecks(){
        var a=new Disk{Number=1,Size=67108864,Sector=512,Path="USB1",Model="A"};
        var b=new Disk{Number=2,Size=134217728,Sector=4096,Path="USB2",Model="B"};
        Assert(!Run.Distinct(a,a)&&Run.Distinct(a,b)&&!Run.Distinct(a,null),"selection");
        b.Path="usb1";Assert(!Run.Distinct(a,b),"same path");b.Path="USB2";
        b.Number=1;Assert(!Run.Distinct(a,b),"same number");b.Number=2;
        using(var gate=new Barrier(2)){
            Run left=new Run(a,false){Paired=true},right=new Run(b,false){Paired=true};
            Task.WaitAll(left.Launch(()=>new Source(gate,4),()=>true),right.Launch(()=>new Source(gate,0),()=>true));
            Assert(left.Fatal!=null&&left.Processed==3&&right.Complete&&right.Done==b.Size,"independent disconnect");
            Assert(right.After.Temp=="28"&&right.Health.Temp=="26","second SMART");
            string summary=History.Compare(left,right);
            Assert(summary.Contains("Недостаточно данных")&&summary.Contains("Чтение в норме")&&summary.Contains("Диск 2"),"pair summary");
            Assert(left.SavedPath!=right.SavedPath&&File.ReadAllText(left.SavedPath)==left.Report()&&File.ReadAllText(right.SavedPath)==right.Report(),"two reports");
        }
        Run paused=new Run(a,false),other=new Run(b,false);
        paused.Pause(true);
        var waiting=paused.Launch(()=>new Source(null,0),()=>true);
        other.Launch(()=>new Source(null,0),()=>true).Wait();
        Assert(other.Complete&&paused.Processed==0,"independent pause");
        paused.Stop();Assert(waiting.Wait(3000)&&paused.Cancelled,"independent stop");
        using(var gate=new Barrier(2)){
            Run left=new Run(a,TestMode.Deep){Paired=true},right=new Run(b,TestMode.Deep){Paired=true};
            Task.WaitAll(left.Launch(()=>new Source(gate,0),()=>true),right.Launch(()=>new Source(gate,0),()=>true));
            Assert(left.Complete&&right.Complete&&left.Done==a.Size&&right.Done==b.Size&&left.Score==100&&right.Score==100,"parallel deep");
            Assert(left.CsvPath!=right.CsvPath&&File.Exists(left.CsvPath)&&File.Exists(right.CsvPath),"two maps");
            Console.WriteLine("Two simultaneous deep scans and separate CSV maps OK");
        }
        Console.WriteLine("Concurrent readers, unique devices, disconnect, separate pause, stop & reports OK");
    }
    static void RenderExtra(App f){
        Disk a=new Disk{Number=1,Size=1000204886016L,Sector=512,Model="Demo HDD 1",Serial="DEMO-A",Path="A"};
        Disk b=new Disk{Number=2,Size=500107862016L,Sector=4096,Model="Demo HDD 2",Serial="DEMO-B",Path="B"};
        using(var setup=new DeepDialog(f.Icon,1,a)){
            setup.ShowInTaskbar=false;setup.Opacity=0;setup.Show();Application.DoEvents();
            setup.Snapshot("deep",false);setup.Snapshot("range",true);
        }
        Run first=new Run(a,TestMode.Extended){Paired=true,Finished=true},second=new Run(b,TestMode.Extended){Paired=true};
        first.Health=new Smart{Temp="26",ReadErrors="0"};first.After=new Smart{Temp="30",ReadErrors="0"};
        first.Complete=true;first.Done=first.Plan.Bytes;first.Processed=first.Plan.Count;
        first.MainSeconds=first.MockSeconds=4400;
        for(int i=0;i<first.Plan.Count;i++)first.Measure(first.Plan.At(i),first.Plan.Length(i),first.Plan.Transition(i)?.280:i%1000==0?.165:i%5==1?.021:.032,0,i,true);
        first.Slow=first.Linear.Slow+first.Jumps.Slow;
        for(int i=0;i<first.Map.Length;i++)first.Map[i]=1;
        History.Save(first);
        second.MockSeconds=1067;
        second.Done=second.Plan.Bytes/2;second.Processed=second.Plan.Count/2;
        for(int i=0;i<256;i++)second.Map[i]=1;
        using(var w=new PairForm(TestMode.Extended,new[]{a,b},f.Icon,1)){
            w.ShowInTaskbar=false;w.Opacity=0;w.Show();Application.DoEvents();w.Snapshot("pair");
            LabelQueue.Collect(first);w.Demo(first,second);Application.DoEvents();w.Snapshot("both");
            second.Finished=true;w.Demo(first,second);w.Snapshot("paired-final");
            second.Finished=false;w.DemoReplace(new Disk{Number=1,Size=2000398934016L,Sector=512,Model="Demo HDD 3",Serial="DEMO-C",Path="C"});w.Snapshot("swapped");
            second.Finished=true;LabelQueue.Current.Cards.Clear();LabelQueue.Current.Save();
        }
        using(var w=new SummaryForm(f,first)){
            w.ShowInTaskbar=false;w.Opacity=0;w.Show();Application.DoEvents();w.Snapshot();
        }
        Run full=new Run(b,TestMode.Full){Complete=true,Finished=true,Done=b.Size,MockSeconds=4500};
        full.Processed=full.Plan.Count;full.Health=EvidenceTests.SmartOk();full.After=full.Health;
        string good=full.Report();
        full.Health.Attr[5]=0;full.After=new Smart{Prediction=true};full.After.Attr[5]=3;string flagged=full.Report();
        full.Health.Attr[5]=2;
        full.After=new Smart{Prediction=true};full.After.Attr[5]=2;string check=full.Report();
        full.Health.Attr[5]=0;full.After=new Smart{Prediction=true};full.Errors=1;full.Done-=1048576;
        using(var w=new ArchiveForm(f,new[]{first.Report(),second.Report(),good,check,flagged,full.Report()},true)){
            w.ShowInTaskbar=false;w.Opacity=0;w.Show();Application.DoEvents();w.CheckLabels();w.Snapshot();
        }
    }
    static void DetailedChecks(Disk d,Run quick){
        Run longSample=new Run(d,TestMode.Extended);
        Plan p=longSample.Plan;
        Assert(p.Bytes>quick.Plan.Bytes && p.Bytes>=d.Size*.15 && p.Bytes<d.Size*.152 && p.At(0)==0,"sample size");
        for(long i=1;i<p.Count;i++)Assert(p.At(i)>=p.At(i-1)+p.Length(i-1)&&p.At(i)%512==0,"sample monotone");
        Assert(p.At(p.Count-1)+p.Length(p.Count-1)==d.Size,"last block");
        longSample.Execute(new Check());
        Assert(longSample.Grade==Grade.Sample&&longSample.Regions.Sum(x=>x.Bytes)==longSample.Done&&longSample.Regions.All(x=>x.Reads>0),"zones");
        Assert(longSample.Hist.Sum()==longSample.Processed&&longSample.Report().Contains("LBA"),"timings");
        Assert(longSample.Score==100&&Archive.Rating(longSample.Report())==100,"sample rating");
        var fake=new Disk{Size=64*1048576,Sector=512,Serial="DEMO",Model="Sample"};
        var a=new Run(fake,false);a.Execute(new Check());
        Assert(a.Grade==Grade.Limited&&a.Coverage=="100","no SMART");
        a.Health=EvidenceTests.SmartOk();a.After=a.Health;Assert(a.Grade==Grade.Good,"clean");
        a.After=new Smart{Warning=true,Prediction=true};Assert(a.Grade==Grade.Danger,"SMART after");
        a.After=null;a.VerySlow=1;Assert(a.Grade==Grade.Check,"slow");
        var b=new Run(fake,false);b.Execute(new Check{fault=5,code=23});
        Assert(b.Grade==Grade.Danger&&b.Report().Contains("8192")&&b.Regions.Sum(x=>x.Errors)==1,"LBA");
        var c=new Run(fake,false);c.Execute(new Check{fault=2,code=1167});
        Assert(c.Grade==Grade.Incomplete&&c.Coverage!="100","partial");
        Assert(!c.Score.HasValue&&b.Score==98.4375m,"no rating on interruption");
        var old=new[]{"old",longSample.Report(),b.Report(),c.Report()};
        Assert(Archive.Rating(Archive.Sorted(old,1)[0])==100&&Archive.Rating(Archive.Sorted(old,2)[0])==b.Score,"history sort");
        var good=new Run(fake,false);good.Execute(new Check());
        good.Health=new Smart{Prediction=true};good.After=new Smart{Prediction=true};
        Assert(good.Score==100&&Archive.Rating(good.Report())==100,"full score");
        good.After.Warning=true;Assert(good.Score==100&&good.Grade==Grade.Danger,"prediction risk");
        good.After=new Smart{ReadErrors="1"};Assert(good.Score==100&&good.Grade==Grade.Check,"counter risk");
        good.After=new Smart{Prediction=true};good.VerySlow=1;Assert(good.Score==100&&good.Grade==Grade.Check,"slow check");
        good.Stop();var aborted=new Run(fake,false);aborted.Stop();aborted.Execute(new Check());
        Assert(!aborted.Score.HasValue&&Archive.Rating(aborted.Report())==-1,"unrated");
        Console.WriteLine("Read ratios and both sort orders OK");
        Assert(Fmt.Cover(d.Size-512,d.Size)!="100","rounding");
        var bands=new Run(fake,false);
        foreach(double ms in new[]{9,10,25,50,150,500})bands.Measure(0,1048576,ms/1000,0);
        Assert(bands.Hist.All(n=>n==1)&&bands.Delays.Count==2&&bands.MaxMs==500,"latency boundaries");
        var link=new Run(fake,false);
        link.Execute(new Check());link.Health.Attr[199]=1;link.After=new Smart();link.After.Attr[199]=2;
        Assert(link.Grade==Grade.Check&&link.Report().Contains("рост C7"),"interface counter");
        Console.WriteLine("Extended test, zones, SMART, grading, coverage and LBA OK");
    }
}



