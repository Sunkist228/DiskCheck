using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Linq;

sealed partial class PairForm {
    sealed class SwapSource:ISource {
        public readonly ManualResetEventSlim gate=new ManualResetEventSlim();
        public volatile bool Released;
        public int Reads;
        public Smart Query(){return new Smart{Prediction=true};}
        public void Read(long position,int length){
            if(++Reads==2&&!gate.Wait(10000))throw new TimeoutException();
        }
        public void Dispose(){Released=true;}
    }
    static void Require(bool ok,string name){if(!ok)throw new Exception("Swap: "+name);}
    static async Task Until(Func<bool> done,string name){
        var watch=Stopwatch.StartNew();
        while(!done()&&watch.ElapsedMilliseconds<8000)await Task.Delay(10);
        Require(done(),name);
    }
    static void WithoutUiContext(Action start){
        var previous=SynchronizationContext.Current;
        try{
            SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
            start();
        }finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }
    static Disk SampleDisk(int number,string serial){
        return new Disk{Model="USB demo",Number=number,Serial=serial,Path="USB"+number,Unique=serial,Sector=512,Size=16*1048576};
    }
    // Exercise the same continuous STA message loop as the desktop application.
    public static void SwapChecks(bool probe=false){
        Exception error=null;
        using(var context=new ApplicationContext())
        using(var start=new System.Windows.Forms.Timer{Interval=1}){
            start.Tick+=async delegate{
                start.Stop();
                try{
                    if(probe){await Task.Yield();throw new InvalidOperationException("intentional UI failure probe");}
                    await SwapChecksAsync();
                }catch(Exception e){error=e;}
                finally{context.ExitThread();}
            };
            start.Start();
            Application.Run(context);
        }
        if(error!=null)throw new Exception("UI test failed",error);
    }
    static async Task SwapChecksAsync(){
        Control.CheckForIllegalCrossThreadCalls=true;
        for(int free=0;free<2;free++){
            var queue=LabelQueue.Current;queue.Cards.Clear();queue.Auto=true;
            var pair=new[]{SampleDisk(1,"A"),SampleDisk(2,"B")};
            int busy=1-free;
            Disk keep=pair[busy],old=pair[free],next=SampleDisk(old.Number,"C");
            var slow=new SwapSource();var fast=new SwapSource();fast.gate.Set();
            using(var f=new PairForm(free==0?TestMode.Full:TestMode.Deep,pair,SystemIcons.Application,1)){
                f.ShowInTaskbar=false;f.Opacity=0;f.Show();await Task.Yield();
                Require(SynchronizationContext.Current is WindowsFormsSynchronizationContext,"UI context");
                f.launcher=t=>t.Launch(()=>t.Disk==keep?slow:fast,()=>true);
                try{
                    if(free==0)f.begin.PerformClick();else WithoutUiContext(f.StartBoth);
                    Run longRun=f.tests[busy],first=f.tests[free];
                    await Until(()=>first.Finished&&longRun.Processed==1&&f.report[free].Visible,"first complete");
                    Require(fast.Released&&!slow.Released&&f.Active(busy)&&f.swap[free].Visible&&f.report[free].Visible&&!f.swap[busy].Visible,"handle and controls");
                    Require(queue.Cards.Count==1&&queue.Cards[0].Serial==old.Serial&&File.Exists(first.SavedPath),"early report and queue");
                    if(free==1)f.pause[busy].PerformClick();
                    f.enumerate=()=>{throw new IOException("enumeration failed");};
                    f.swap[free].PerformClick();await Until(()=>!f.loading,"enumeration failure");
                    Require(f.tests[free]==first&&f.tests[busy]==longRun,"state on failure");
                    f.enumerate=()=>new[]{keep};
                    f.swap[free].PerformClick();await Until(()=>!f.loading,"temporarily removed");
                    Require(f.Selected(free)==null&&!f.scan[free].Enabled&&f.Active(busy),"reject duplicate");
                    f.enumerate=()=>new[]{keep,next};
                    f.reload.PerformClick();await Until(()=>!f.loading,"refresh with reused number");
                    Require(f.Selected(free)==next&&f.scan[free].Enabled&&f.Selected(busy)==keep,"new disk in free slot");
                    f.scan[free].PerformClick();
                    Run replacement=f.tests[free];await Until(()=>replacement.Finished,"new check finished");
                    Require(replacement.Complete&&replacement.Disk.Serial=="C"&&replacement.SavedPath!=first.SavedPath,"separate results");
                    Require(f.tests[busy]==longRun&&longRun.Processed==1&&longRun.Paused==(free==1)&&!longRun.Cancelled&&!slow.Released,"other job untouched");
                    Require(queue.Cards.Count==2&&queue.Cards[1].Serial=="C"&&!f.compare.Visible,"queue before neighbour");
                    if(free==1)f.pause[busy].PerformClick();
                    var search=new ManualResetEventSlim();
                    f.enumerate=()=>{search.Wait(6000);return new[]{keep,old};};
                    WithoutUiContext(()=>f.RefreshList());
                    slow.gate.Set();await Until(()=>longRun.Finished,"other finished while searching");
                    search.Set();await Until(()=>!f.loading,"late enumeration");
                    Require(longRun.Complete&&slow.Released&&f.tests[busy]==longRun&&f.report[busy].Visible,"keep opposite result");
                    Require(queue.Cards.Count==3&&queue.Cards[2].Serial==keep.Serial&&queue.Take(false,2)==2,"per-run queue once");
                    Require(f.Selected(free)==old&&f.scan[free].Enabled,"ready for next drive");
                    f.scan[free].PerformClick();await Until(()=>!f.running,"restart after completion");
                    Require(f.compare.Visible&&f.labels.Visible&&f.tests[busy]==longRun&&queue.Cards.Count==4,"latest reports");
                    Require(!f.InvokeRequired,"form thread");
                    f.Close();
                }finally{
                    slow.gate.Set();
                    foreach(var test in f.tests)if(test!=null&&!test.Finished)test.Stop();
                }
            }
            queue.Cards.Clear();queue.Save();
        }
        using(var form=new PairForm(TestMode.Quick,new Disk[0],SystemIcons.Application,1))
        using(var pending=new ManualResetEventSlim()){
            form.ShowInTaskbar=false;form.Opacity=0;form.Show();
            form.enumerate=()=>{pending.Wait(5000);return new[]{SampleDisk(1,"Late")};};
            WithoutUiContext(()=>form.RefreshList());
            Require(form.loading,"refresh in progress");
            form.Close();pending.Set();await Task.Delay(60);
            Require(form.closed&&form.Selected(0)==null,"no updates after close");
        }
        Console.WriteLine("UI dispatch and late refresh after window close OK");
        Console.WriteLine("Slot replacement on both sides OK: running / paused neighbour, same disk number, failed search, missing disk, late completion, queue and reports");
    }
    public void DemoReplace(Disk disk){SetDevices(0,new[]{disk},disk);UpdateUi();}
}
