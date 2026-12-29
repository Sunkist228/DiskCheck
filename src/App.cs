using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Globalization;
using System.Threading;
using System.Runtime.InteropServices;
using Timer=System.Windows.Forms.Timer;
[assembly:System.Reflection.AssemblyTitle("DiskCheck")]
[assembly:System.Reflection.AssemblyVersion("2.0.0.0")]
[assembly:System.Reflection.AssemblyFileVersion("2.0.0.0")]

partial class App : Form {
    [STAThread] static int Main(string[] args){
        Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if(args.Length==1&&args[0]=="--probe"){
            try{using(var preview=new App(true))return preview.Handle==IntPtr.Zero?1:0;}catch{return 1;}
        }
        if(args.Length!=1||args[0]!="--managed"){
            MessageBox.Show("Запустите DiskCheck.exe из основной папки программы.","DiskCheck");return 0;
        }
        var u=Updates.Instance=new Updates();
        if(!Run.OtherInstances(null))return 0;
        using(var app=new App())Application.Run(app);
        u.End();return u.Exit;
    }
    readonly Timer ticker=new Timer{Interval=220},detect=new Timer{Interval=1600};
    readonly float scale;
    readonly ActionButton choose,refresh,history,smart,automatic,quick,extended,full,deep,stats,start,pause,stop,report,pair,queue;
    readonly ToolTip hint=new ToolTip();
    public readonly Panel Surface;
    Disk[] disks=new Disk[0];
    Choices diskChoices;
    Disk current;
    Run run;
    bool statistics,busy,active,closing,smartChecked,changed;
    TestMode mode=TestMode.Quick;
    string notice="";
    int Px(int n){return (int)Math.Round(n*scale);}
    ActionButton Add(string title,int x,int y,int width,int h,Action action,string tooltip){
        var b=new ActionButton{Text=title,AccessibleName=title,ScaleFactor=scale,BackColor=Theme.Bg,TabStop=true};
        b.SetBounds(Px(x),Px(y),Px(width),Px(h));b.Click+=delegate{action();};
        Surface.Controls.Add(b);hint.SetToolTip(b,tooltip);return b;
    }
    public App(bool preview=false){
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;
        StartPosition=FormStartPosition.CenterScreen;MaximizeBox=false;
        Text="DiskCheck "+Package.Current+"   ·   Диагностика USB-дисков   ·   Только чтение";BackColor=Theme.Bg;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        using(Graphics g=CreateGraphics()){
            Rectangle r=Screen.PrimaryScreen.WorkingArea;
            scale=Math.Min(g.DpiX/96f,Math.Min((r.Width-26)/1080f,(r.Height-65)/700f));
#if TEST
            if(preview&&Environment.GetEnvironmentVariable("DISKCHECK_SMALL")=="1")scale=.85f;
#endif
        }
        ClientSize=new Size(Px(1080),Px(700));
        Surface=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};
        Controls.Add(Surface);Surface.Paint+=Draw;
        Surface.MouseMove+=InspectMap;
        pair=Add("Два диска",226,15,132,42,OpenPair,"Проверить два накопителя одновременно");
        pair.Kind=4;pair.Glyph="dual";
        history=Add("История",362,15,127,42,ShowHistory,"Завершённые проверки и сортировка по риску");
        history.Kind=4;history.Glyph="history";
        refresh=Add("",1014,14,47,44,()=>RefreshDisks(),"Обновить список   F5");
        refresh.AccessibleName="Обновить";refresh.Glyph="refresh";refresh.Kind=4;
        choose=Add("Выберите диск",21,251,257,42,Choose,"Данные устройства");choose.Kind=7;
        choose.AlignLeft=true;
        var sorting=Add("Сортировка по риску",22,637,254,45,()=>ShowHistory(true),"Сначала лучшие результаты");sorting.Glyph="chart";sorting.Kind=4;sorting.BackColor=Theme.Panel;
        smart=Add("Показатели SMART",24,564,247,44,()=>Query(),"Запросить SMART через Windows и smartctl");smart.Glyph="pulse";smart.Kind=1;
        automatic=Add("Авто",327,98,62,42,()=>Mode(TestMode.Auto),"Выборка со сменой адресов, соседние блоки и при необходимости весь диск");
        quick=Add("Быстрый",389,98,87,42,()=>Mode(TestMode.Quick),"До 1 ГиБ из разных частей диска");
        extended=Add("Подробный",476,98,107,42,()=>Mode(TestMode.Extended),"Выборка от 15 % и повторное чтение медленных блоков");
        full=Add("Полный",583,98,84,42,()=>Mode(TestMode.Full),"Весь диск блоками по 1 МиБ");
        deep=Add("Глубокий",667,98,98,42,()=>Mode(TestMode.Deep),"Весь диск или диапазон LBA, настройка блока, температуры и повторов");
        stats=Add("Задержки",494,15,145,42,()=>{statistics=!statistics;Sync();},"Переключить карту и статистику времени чтения");
        queue=Add("",646,15,176,42,()=>{LabelQueue.Open(this);Sync();},"Очередь печати и автоматический сбор ярлыков");queue.Kind=1;queue.Glyph="print";queue.BackColor=Theme.Panel;
        stats.Kind=1;stats.Glyph="chart";stats.BackColor=Theme.Panel;
        var u=Updates.Instance;
        var updates=Add("Обновления",830,15,164,42,()=>{
            if(u==null)return;
            u.Show(this,active||busy);
            if(u.Exit!=0)Close();
        },"Проверить обновления DiskCheck и настроить установку");
        updates.Kind=4;updates.BackColor=Theme.Panel;
        if(u!=null){
            Action display=()=>{
                updates.Text=u.Scheduled?"При выходе":u.Offer==null?"Обновления":"Версия "+u.Offer.version;
                updates.Kind=u.Offer==null?4:1;updates.Invalidate();
            };
            display();u.Changed+=display;
            FormClosed+=delegate(object sender,FormClosedEventArgs e){
                u.Changed-=display;
                if(e.CloseReason==CloseReason.UserClosing&&u.Exit==0&&u.Scheduled&&u.Ready&&!active)u.Exit=20;
            };
            if(!preview)Shown+=delegate{u.Start();};
        }
        start=Add("Начать проверку",818,94,235,50,()=>StartTest(),"Прочитать блоки без изменения данных");
        start.Kind=2;start.Glyph="play";
        pause=Add("Пауза",775,95,155,48,Pause,"После текущего запроса");pause.Glyph="pause";
        stop=Add("Стоп",936,95,117,48,Stop,"Завершить после текущего запроса");stop.Kind=3;stop.Glyph="stop";
        report=Add("Открыть отчёт",867,639,186,45,()=>History.Summary(this,run),"Посмотреть результат");report.Glyph="report";
        report.Kind=2;
        foreach(var b in new[]{choose,refresh,smart,pair,history})b.BackColor=Theme.Panel;
        foreach(var b in new[]{automatic,quick,extended,full,deep})b.BackColor=Theme.Tile;
        ticker.Tick+=delegate{Surface.Invalidate();};
        detect.Tick+=delegate{
            detect.Stop();
            if(!active&&!busy&&!closing&&run==null)RefreshDisks();
            else {changed=true;Sync();}
        };
        KeyPreview=true;KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.F5&&refresh.Enabled)RefreshDisks();};
        FormClosing+=delegate(object o,FormClosingEventArgs e){
            if(active && e.CloseReason==CloseReason.UserClosing){
                e.Cancel=true;
                if(!closing&&MessageBox.Show(this,"Остановить проверку и закрыть программу после текущего запроса?","DiskCheck",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){closing=true;Stop();}
            }
        };
        FormClosed+=delegate{ticker.Dispose();detect.Dispose();hint.Dispose();};
        if(!preview)Shown+=delegate{RefreshDisks();};
        Sync();
    }
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg==0x219 && (m.WParam.ToInt64()==7||m.WParam.ToInt64()==0x8000||m.WParam.ToInt64()==0x8004)&&IsHandleCreated&&!IsDisposed){
            detect.Stop();detect.Start();
        }
    }
    void ShowHistory(){ShowHistory(false);}
    void ShowHistory(bool best){
        try{using(var view=new ArchiveForm(this,History.Load(),best))view.ShowDialog(this);}catch(Exception e){MessageBox.Show(this,e.Message,"Журнал недоступен");}Sync();
    }
    void OpenPair(){
        if(active||busy)return;
        using(var form=new PairForm(mode,disks,Icon,scale)){form.ShowDialog(this);}
        Sync();if(changed)RefreshDisks();
    }
    void Sync(){
        bool ready=!busy&&!active;
        queue.Enabled=!active;queue.Text=LabelQueue.Title;
        choose.Text=current==null?(busy?"Поиск устройств…":"Нет USB-дисков"):current.Model;
        choose.Enabled=ready&&current!=null;
        choose.Arrow=disks.Length>1;
        quick.Kind=mode==TestMode.Quick?6:5;full.Kind=mode==TestMode.Full?6:5;extended.Kind=mode==TestMode.Extended?6:5;
        automatic.Kind=mode==TestMode.Auto?6:5;
        deep.Kind=mode==TestMode.Deep?6:5;
        if(run==null)statistics=false;
        stats.Visible=run!=null;stats.Text=statistics?"Карта чтения":"Задержки";stats.Glyph=statistics?"grid":"chart";
        pair.Enabled=automatic.Enabled=deep.Enabled=quick.Enabled=extended.Enabled=full.Enabled=refresh.Enabled=ready;
        smart.Enabled=start.Enabled=ready&&current!=null;
        start.Visible=!active;pause.Visible=stop.Visible=active;
        start.Text=changed?"Обновить список":mode==TestMode.Deep?"Настроить тест":"Начать проверку";
        pause.Enabled=stop.Enabled=active&&!run.Cancelled&&!run.Finalizing&&!run.Complete;
        pause.Glyph=active&&run.Paused?"play":"pause";
        start.Glyph=changed?"refresh":"play";
        pause.Text=active&&run.Paused?"Продолжить":"Пауза";
        report.Visible=run!=null&&run.Finished;
        Surface.Invalidate(true);
    }
    void Mode(TestMode chosen){
        if(mode==chosen)return;
        mode=chosen;run=null;notice="";Sync();
        if(changed)RefreshDisks();
    }
    void SelectDisk(Disk d){
        current=d;run=null;notice="";smartChecked=d!=null&&d.Health.Available;
        if(d!=null)hint.SetToolTip(choose,d.ToString()+"\r\nS/N "+d.Serial);
        Sync();
    }
    void Choose(){
        if(disks.Length==1){MessageBox.Show(this,current.ToString()+"\r\nS/N   "+current.Serial+"\r\nРазмер сектора   "+current.Sector+" байт","USB-диск");return;}
        if(diskChoices==null)diskChoices=new Choices(choose,scale);
        Disk[] shown=disks;
        diskChoices.Show(shown.Length,Array.IndexOf(shown,current),
            i=>shown[i].ToString()+"    S/N "+shown[i].Serial,
            i=>{if(disks==shown&&!active&&!busy)SelectDisk(shown[i]);});
    }
    async void RefreshDisks(){
        if(active||busy||IsDisposed)return;
        var old=current;busy=true;changed=false;SelectDisk(null);
        try{
            disks=await Task.Run(()=>Disk.List().ToArray());
            if(IsDisposed)return;
            SelectDisk(disks.FirstOrDefault(x=>x.Same(old))??disks.FirstOrDefault());
        }catch(Exception e){notice="Список дисков недоступен. "+e.Message;}
        finally{busy=false;if(!IsDisposed)Sync();}
    }
    async void Query(){
        if(current==null||busy||active)return;
        Disk d=current;busy=true;notice="Запрос SMART…";Sync();
        try{
            d.Health=await Task.Run(()=>{using(var r=new Raw(d))return r.Query();});
            if(IsDisposed)return;
            smartChecked=true;notice="";History.Show(this,d.Model,d.Health.Details());
        }catch(Exception e){if(!IsDisposed)MessageBox.Show(this,e.Message,"Не удалось открыть диск");notice="Обновите список устройств.";}
        finally{busy=false;if(!IsDisposed)Sync();}
    }
    void Pause(){if(active){run.Pause(!run.Paused);Sync();}}
    void Stop(){if(active){run.Stop();Sync();}}
    async void StartTest(){
        if(current==null||active||busy)return;
        if(changed){RefreshDisks();return;}
        Disk d=current;
        DeepOptions options=null;
        if(mode==TestMode.Deep){
            options=DeepDialog.Ask(this,scale,d);
            if(options==null)return;
        }else if(!Run.Confirm(this,mode,d))return;
        if(current!=d||busy||changed)return;
        statistics=false;hoverCell=-1;hint.SetToolTip(Surface,null);
        try{run=new Run(d,mode,options);}catch(Exception e){MessageBox.Show(this,e.Message);return;}
        var t=run;active=true;notice="";ticker.Start();Sync();
        await t.Start(this);
        if(IsDisposed)return;
        d.Health=t.Latest;smartChecked=true;LabelQueue.Collect(t);
        ticker.Stop();active=false;t.Finished=true;Sync();
        if(closing)Close();
        else History.Summary(this,t);
    }
#if TEST
    public void Sample(Disk d){current=d;disks=new[]{d};Sync();PerformLayout();Surface.Bounds=ClientRectangle;}
    public void Preview(string state){
        Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo("ru-RU");
        if(state=="running"){
            run=new Run(current,false);mode=TestMode.Full;active=true;
            for(int i=0;i<298;i++)run.Map[i]=(byte)(i==100?2:i==211?3:1);
            for(int i=0;i<75;i++)run.Speed[i]=125-i*.5+Math.Sin(i*2.7)*7;
            run.Health=new Smart{Temp="32",Hours="5703",ReadErrors="0"};run.MockSeconds=5210;
            run.Processed=run.Plan.Count*58/100;run.Done=run.Processed*Plan.Block;run.Slow=run.VerySlow=1;
        }
        if(state=="deepstats"){
            active=true;current=disks[0];
            mode=TestMode.Deep;statistics=true;run=new Run(current,mode);
            run.Health=new Smart{Temp="34",ReadErrors="0",Hours="8200"};
            run.Observe(run.Health);
            for(int i=0;i<32000;i++)run.Measure((long)i*262144,262144,i==65?.178:i%200==0?.058:i%20==0?.027:i%6==0?.016:.007,0);
            run.Processed=32000;run.Done=32000L*262144;run.MockSeconds=340;run.Slow=1;
            run.Speed[0]=24.7;
        }
        if(state=="done"){active=false;run.Finished=true;run.Complete=true;run.Processed=run.Plan.Count;run.Done=run.Disk.Size-1048576;for(int j=298;j<512;j++)run.Map[j]=1;run.Errors=1;run.Map[175]=4;}
        if(state=="empty"){run=null;current=null;mode=TestMode.Quick;}
        if(state=="auto"){mode=TestMode.Auto;active=true;statistics=false;run=new Run(current,mode);
            run.Health=EvidenceTests.SmartOk();run.Health.Temp="34";
            run.MockSeconds=23.8;
            for(long i=0;i<run.Plan.Count*3/5;i++){
                long pos=run.Plan.At(i);
                int cell=run.MapCell(i,512);
                run.Map[cell]=1;run.Speed[cell/4]=135-cell/16+Math.Sin(cell)*3;
                run.Processed++;run.Done+=run.Plan.Length(i);
                run.Measure(pos,run.Plan.Length(i),.008,0,i);
            }
        }
        Sync();
    }
#endif
}
