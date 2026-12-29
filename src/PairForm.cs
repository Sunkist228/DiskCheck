using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

sealed partial class PairForm:Form {
    readonly float scale;
    readonly Picker[] drives=new Picker[2];
    readonly Picker mode;
    readonly ActionButton[] pause=new ActionButton[2],stop=new ActionButton[2],report=new ActionButton[2];
    readonly ActionButton begin,reload,compare,labels,queue;
    readonly Timer timer=new Timer{Interval=230};
    readonly Dock station=new Dock();
    readonly Run[] tests=new Run[2];
    readonly SmoothPanel canvas;
    bool loading,closing,changing;
    volatile bool closed;
    readonly ActionButton[] scan=new ActionButton[2],swap=new ActionButton[2];
    Func<Disk[]> enumerate=()=>Disk.List().ToArray();
#if TEST
    Func<Run,Task> launcher;
#endif
    string note;
    int Px(int n){return (int)Math.Round(n*scale);}
    ActionButton ButtonAt(string title,int x,int y,int width,Action click,int kind){
        var b=new ActionButton{Text=title,AccessibleName=title,Kind=kind,ScaleFactor=scale};
        b.SetBounds(Px(x),Px(y),Px(width),Px(39));b.Click+=delegate{click();};canvas.Controls.Add(b);return b;
    }
    Picker SelectAt(int x,int y,int width){
        var pick=new Picker{ScaleFactor=scale,BackColor=Theme.Panel};
        pick.SetBounds(Px(x),Px(y),Px(width),Px(42));canvas.Controls.Add(pick);return pick;
    }
    public PairForm(TestMode chosen,Disk[] devices,Icon icon,float zoom){
        scale=zoom;AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;Icon=icon;
        Text="DiskCheck "+Package.Current+"   ·   Два USB-диска   ·   Только чтение";BackColor=Theme.Bg;ClientSize=new Size(Px(1060),Px(682));
        canvas=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(canvas);canvas.Paint+=Draw;
        smartPair=ButtonAt("SMART ×2",216,21,116,Inspect,1);smartPair.BackColor=Theme.Panel;
        var updates=Updates.Instance;
        if(updates!=null){
            var button=ButtonAt("",22,21,182,()=>updates.Show(this,true),1);
            button.BackColor=Theme.Panel;
            Action display=()=>{
                button.Visible=updates.Offer!=null;
                button.Text=updates.Scheduled?"При выходе":updates.Offer==null?"":"Версия "+updates.Offer.version;
                button.AccessibleName=button.Text;canvas.Invalidate();
            };
            updates.Changed+=display;display();
            FormClosed+=delegate{updates.Changed-=display;};
        }
        balance=ButtonAt("Баланс авто",340,21,137,()=>{
            if(station.Automatic)station.Automatic=false;
            else if(station.Balanced)station.Balanced=false;
            else station.Automatic=station.Balanced=true;
            UpdateUi();
        },1);balance.BackColor=Theme.Panel;
        mode=SelectAt(488,20,201);mode.Items.AddRange(new[]{"Быстрый тест","Подробный тест","Полный тест","Глубокий тест","Авто"});
        mode.SelectedIndex=(int)chosen;
        reload=ButtonAt("Обновить",696,21,140,()=>RefreshList(),4);reload.Glyph="refresh";reload.BackColor=Theme.Panel;
        begin=ButtonAt("Запустить оба",840,19,194,()=>StartBoth(),2);begin.Glyph="play";begin.Height=Px(44);begin.BackColor=Theme.Panel;
        compare=ButtonAt("Сравнить итоги",833,618,201,()=>History.Show(this,"Сравнение двух дисков",History.Compare(tests[0],tests[1])),1);compare.Glyph="swap";
        queue=ButtonAt("",423,618,192,()=>{LabelQueue.Open(this);UpdateUi();},1);queue.Glyph="print";
        labels=ButtonAt("Два ярлыка",627,618,194,()=>LabelForm.Open(this,tests),2);labels.Glyph="print";
        for(int i=0;i<2;i++){
            int ix=i,x=26+513*i;
            drives[i]=SelectAt(x+96,123,373);
            drives[i].Caption=o=>{Disk d=(Disk)o;return d.Model+"   /   "+Fmt.Size(d.Size);};
            drives[i].Detail=o=>{Disk d=(Disk)o;return d.ToString()+"    S/N "+d.Serial;};
            pause[i]=ButtonAt("Пауза",x+23,489,213,()=>{var t=tests[ix];t.Pause(!t.Paused);UpdateUi();},0);
            stop[i]=ButtonAt("Остановить",x+245,489,225,()=>{tests[ix].Stop();UpdateUi();},3);
            swap[i]=ButtonAt("Обновить",x+23,489,213,()=>Swap(ix),0);swap[i].Glyph="refresh";
            scan[i]=ButtonAt("Запустить",x+245,489,225,()=>StartSlots(ix),2);scan[i].Glyph="play";
            drives[i].SelectedIndexChanged+=delegate{if(!changing&&!Active(ix)){tests[ix]=null;note=null;UpdateUi();}};
            report[i]=ButtonAt("Открыть отчёт",x+245,489,225,()=>History.Summary(this,tests[ix]),1);
            foreach(var b in new[]{pause[i],stop[i],report[i],scan[i],swap[i]})b.BackColor=Theme.Panel;
            stop[i].Glyph="stop";report[i].Glyph="report";
        }
        mode.SelectedIndexChanged+=delegate{if(!running){tests[0]=tests[1]=null;note=null;UpdateUi();}};
        timer.Tick+=delegate{rates.Tick(tests);UpdateUi();};
        FormClosing+=delegate(object o,FormClosingEventArgs e){
            if(!running||e.CloseReason!=CloseReason.UserClosing)return;
            e.Cancel=true;
            if(!closing&&MessageBox.Show(this,"Остановить незавершённые проверки и закрыть окно?","DiskCheck",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){
                closing=true;foreach(var t in tests)if(t!=null&&!t.Finished)t.Stop();UpdateUi();if(!running)BeginInvoke(new Action(Close));
            }
        };
        FormClosed+=delegate{closed=true;timer.Dispose();};
        Fill(devices);
    }
    bool Active(int i){return tests[i]!=null&&!tests[i].Finished;}
    bool running{get{return Active(0)||Active(1);}}
    Disk Selected(int i){return drives[i].SelectedItem as Disk;}
    bool CanStart(int i){
        Disk d=Selected(i);
        if(loading||closing||Active(i)||d==null||String.IsNullOrEmpty(d.Path))return false;
        return Selected(1-i)==null||Run.Distinct(d,Selected(1-i));
    }
    void Fill(Disk[] devices){
        SetDevices(0,devices,devices.FirstOrDefault());
        SetDevices(1,devices,devices.Skip(1).FirstOrDefault());
        note=null;UpdateUi();
    }
    void SetDevices(int i,Disk[] devices,Disk choice){
        if(Active(i))return;
        changing=true;
        try{
            tests[i]=null;
            drives[i].Items.Clear();drives[i].Items.AddRange(devices);
            drives[i].SelectedIndex=Array.IndexOf(devices,choice);
        }finally{changing=false;}
    }
    void Swap(int i){
        if(Active(i)||loading||closing)return;
        if(tests[i]!=null
#if TEST
            &&launcher==null
#endif
        ){
            var old=tests[i];
            string text=old.Disk.ToString()+"    S/N "+old.Disk.Serial+
                "\r\n\r\nПроверка завершена. DiskCheck больше не обращается к этому диску."+
                (old.SaveError==null?"":"\r\nОтчёт не сохранён. Нажмите «Отмена» и скопируйте его перед заменой.")+
                "\r\n\r\nЗаменяйте диск во время второй проверки только при независимой горячей замене в док-станции. Если Windows предлагает извлечь всю станцию, дождитесь окончания второй проверки."+
                "\r\n\r\nПосле безопасной замены нажмите «ОК», чтобы найти новый диск.";
            if(MessageBox.Show(this,text,"Смена диска в "+(i==0?"левой":"правой")+" колонке",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
        }
        RefreshList(i);
    }
    // Commit results and update controls together on the form thread, even when
    // the caller had no WindowsFormsSynchronizationContext during the await.
    void OnFormThread(Action action){
        if(closed||IsDisposed||Disposing||!IsHandleCreated)return;
        if(!InvokeRequired){action();return;}
        try{
            BeginInvoke((Action)delegate{if(!closed&&!IsDisposed&&!Disposing)action();});
        }catch(InvalidOperationException){
            if(!closed&&!IsDisposed&&!Disposing&&IsHandleCreated)throw;
        }
    }
    async void RefreshList(int slot=-1){
        if(loading||closing||(slot>=0&&Active(slot)))return;
        if(slot<0&&running){
            if(Active(0)&&Active(1))return;
            slot=Active(0)?1:0;
        }
        // Capture the destination before enumeration. Its neighbour may finish mid-query.
        loading=true;note=null;UpdateUi();
        Disk[] items=null;
        string failure=null;
        try{items=await Task.Run(enumerate);}
        catch(Exception ex){failure=ex.Message;}
        OnFormThread(()=>FinishSearch(slot,items,failure));
    }
    void FinishSearch(int slot,Disk[] items,string failure){
        try{
            if(closing)return;
            if(failure!=null){note="Ошибка поиска. "+failure;return;}
            if(slot<0)Fill(items);
            else{
                Disk other=Selected(1-slot);
                var choices=items.Where(d=>other==null||Run.Distinct(d,other)).ToArray();
                var choice=choices.Length==1?choices[0]:null;
                SetDevices(slot,choices,choice);
                note=choices.Length==0?"Нет свободного диска. Обновите список.":choice==null?"Выберите диск в свободной колонке.":"Сверьте модель и S/N перед запуском.";
            }
        }catch(Exception ex){if(!IsDisposed)note="Ошибка поиска. "+ex.Message;}
        finally{loading=false;if(!IsDisposed)UpdateUi();}
    }
    void UpdateUi(){
        bool ready=!loading&&!closing;
        smartPair.Enabled=ready&&!running&&CanStart(0)&&CanStart(1);
        smartPair.Text=inspecting?"Опрос…":"SMART ×2";
        balance.Enabled=ready&&!running;
        balance.Text=station.Automatic?"Баланс авто":station.Balanced?"Баланс вкл.":"Баланс выкл.";
        balance.Kind=station.Balanced?1:0;
        mode.Enabled=ready&&!running;
        reload.Enabled=ready&&(!Active(0)||!Active(1));
        begin.Enabled=!running&&CanStart(0)&&CanStart(1);
        begin.Text=running?(Active(0)&&Active(1)?"Проверка идёт":"Идёт один тест"):tests.All(t=>t!=null)?"Повторить оба":"Запустить оба";
        queue.Enabled=ready;queue.Text=LabelQueue.Title;
        reload.Text="Обновить";
        labels.Visible=compare.Visible=ready&&tests.All(t=>t!=null&&t.Finished);
        for(int i=0;i<2;i++){
            Run t=tests[i];
            bool active=Active(i),done=t!=null&&t.Finished;
            drives[i].Enabled=ready&&!active&&drives[i].Items.Count>0;
            pause[i].Visible=stop[i].Visible=active;
            report[i].Visible=done;report[i].Enabled=!closing;
            scan[i].Visible=!active&&!done;scan[i].Enabled=CanStart(i);
            swap[i].Visible=!active;swap[i].Enabled=ready;
            swap[i].Text=done?"Сменить диск":"Обновить";
            swap[i].Kind=done?2:0;
            pause[i].Enabled=stop[i].Enabled=active&&!closing&&!t.Cancelled&&!t.Complete;
            pause[i].Glyph=active&&t.Paused?"play":"pause";
            pause[i].Text=active&&t.Paused?"Продолжить":"Пауза";
        }
        canvas.Invalidate();
    }
    void StartBoth(){if(!running)StartSlots(0,1);}
    void StartSlots(params int[] slots){
        if(!slots.All(CanStart))return;
        Disk[] selected=slots.Select(Selected).ToArray();
        TestMode chosen=(TestMode)mode.SelectedIndex;
        DeepOptions options=null;
#if TEST
        if(launcher==null)
#endif
        {
            if(chosen==TestMode.Deep){
                options=DeepDialog.Ask(this,scale,selected);
                if(options==null)return;
            }else if(!Run.Confirm(this,chosen,selected))return;
        }
        if(IsDisposed||!slots.All(CanStart))return;
        Run[] jobs;
        try{jobs=selected.Select(d=>new Run(d,chosen,options){Paired=true}).ToArray();}
        catch(Exception ex){note=ex.Message;UpdateUi();return;}
        for(int j=0;j<slots.Length;j++){tests[slots[j]]=jobs[j];station.Attach(slots[j],jobs[j]);}
        note=null;UpdateUi();timer.Start();
        foreach(var job in jobs)One(job);
    }
    async void One(Run t){
        try{
#if TEST
            if(launcher!=null)await launcher(t);else
#endif
            await t.Start(this);
        }catch(Exception e){t.Fatal=e.Message;t.SaveError=e.Message;}
        OnFormThread(()=>FinishTest(t));
    }
    void FinishTest(Run t){
        if(t.Finished||!tests.Contains(t))return;
        station.Detach(t);
        // Start completes only once the raw handle has been released and the report has been saved.
        try{LabelQueue.Collect(t);}catch(Exception ex){note="Ошибка очереди. "+ex.Message;}
        t.Finished=true;
        if(!running)timer.Stop();
        UpdateUi();
        if(closing&&!running)Close();
    }
    void Draw(object sender,PaintEventArgs e){
        Graphics g=e.Graphics;Theme.Begin(g,scale);
        Theme.Fill(g,Theme.Panel,0,0,1060,82);Theme.Rule(g,0,81,1060,81);
        if(Updates.Instance==null||Updates.Instance.Offer==null){
            Theme.Mark(g,"dual",Theme.Blue,27,25,30);Theme.T(g,"Два диска",24,Theme.Ink,70,19,172,42,true);
        }
        for(int i=0;i<2;i++){
            int x=26+513*i;
            Theme.Card(g,x,103,494,448);
            Hardware.Draw(g,x+14,129,75);
            Run t=tests[i];
            Disk d=Selected(i);
            string serial=t==null&&d!=null?d.Serial:t!=null?t.IdentitySerial:null;
            string media=t==null||!t.Health.Available?"USB":t.Health.Ssd?t.Health.Kind+" · "+t.Health.WearText:t.Health.Rotating?"HDD":"USB";
            Theme.T(g,d==null?"Устройство не выбрано":"Диск "+d.Number+"    /    "+media+"    /    S/N "+(String.IsNullOrEmpty(serial)?"—":serial),14,Theme.Muted,x+105,166,360,29);
            Theme.Rule(g,x+24,205,x+470,205);
            if(t==null)Column(g,x,d,null);else lock(t)Column(g,x,d,t);
        }
        if(mode.SelectedIndex==(int)TestMode.Deep)SurfaceKey.Draw(g,202,569,675);else Theme.Legend(g,202,569,675);
        string msg=loading?"Поиск устройств…":note??(Selected(0)!=null&&Selected(1)!=null&&!Run.Distinct(Selected(0),Selected(1))?"Выберите разные диски.":running?"Перед заменой сверьте номер и S/N.":compare.Visible?"Можно сменить один диск или оба.":"Запустите один диск или оба сразу.");
        if(inspecting)msg="Сверяем SMART двух дисков…";
        if(!loading&&running&&note==null)msg=rates.Caption;
        if(!loading&&!running&&note==null&&!compare.Visible&&CanStart(0)&&CanStart(1)&&Selected(0).BridgeId!=null&&Selected(0).BridgeId==Selected(1).BridgeId)
            msg="Общий канал    "+Selected(0).Connection;
        Theme.T(g,msg,14,Theme.Muted,27,617,390,40);
        if(running)Theme.T(g,"Замена зависит от поддержки док-станции.",14,Theme.Amber,636,618,393,40,true);
    }
    void Column(Graphics g,int x,Disk d,Run t){
        int l=x+24;
        bool done=t!=null&&t.Finished;
        string title=d==null?"Ожидание диска":"Готов к проверке";
        if(t!=null)title=done?(t.Grade==Grade.Limited?"B / SMART ограничен":t.VerdictTitle.Replace(" · "," / ")):t.Cancelled?"Остановка…":t.Paused?"Пауза":t.Rechecking?t.Stage:t.Finalizing?"Запрос SMART…":t.Processed==0?"Подготовка…":t.LiveMode.Replace(" · "," / ");
        Color accent=done?t.Accent:t==null?Theme.Ink:t.Paused?Theme.Amber:Theme.Blue;
        Theme.T(g,title.Split('·')[0].Trim(),done?15:17,accent,l,214,248,32,true);
        Theme.Right(g,done?"Охват  "+t.Coverage+" %":t==null?"":(t.Kind==TestMode.Auto?"Этап  ":"Тест  ")+(t.Progress*100).ToString("0.#")+" %",done?15:17,accent,x+275,214,196,32);
        Theme.Map(g,t,l,258,449,124,32);
        string[] labels={"Прочитано","МБ/с","Подряд ≥150","Ошибки"};
        string[] values=t==null?new[]{"—","—","—","—"}:new[]{Fmt.Size(t.Done),t.Done>0?t.Rate.ToString("0.0"):"—",t.Linear.Slow.ToString(),(t.Errors+t.RecheckErrors).ToString()};
        if(t!=null&&!done){labels[1]="МБ/с сейчас";values[1]=t.Paused||t.Rechecking||rates.Speed[t.Slot]<=0?"—":rates.Speed[t.Slot].ToString("0.0");}
        for(int j=0;j<4;j++){
            int col=l+new[]{0,136,250,366}[j];
            Theme.T(g,labels[j],14,Theme.Muted,col,393,115,23);
            Theme.T(g,values[j],18,j==3&&t!=null&&t.Errors+t.RecheckErrors>0?Theme.Red:Theme.Ink,col,415,126,28,true);
        }
        string desc="Подключите USB-накопитель";
        if(t==null&&d!=null){
            Plan p=new Plan(d.Size,d.Sector,(TestMode)mode.SelectedIndex);
            desc=(p.Sparse&&mode.SelectedIndex==(int)TestMode.Auto?"Старт   ":"К чтению   ")+Fmt.Size(p.Bytes)+"    /    "+Fmt.Cover(p.Bytes,d.Size)+" % диска";
        }
        if(t!=null)desc=done?(t.SaveError!=null?"Отчёт не сохранён. Скопируйте перед заменой.":(t.Grade==Grade.Sample&&t.DuplicateSmart==null&&!t.SourceConflict?t.Scope:t.KeyFinding)+"    /    стабильно "+t.Stability):"Прошло   "+Fmt.Time(t.Seconds)+"    /    Осталось   "+t.Remaining;
        if(t!=null&&!done&&t.ControlReads)desc="Прошло   "+Fmt.Time(t.Seconds)+"    /    "+(t.Rechecking?"Повторы":t.Kind==TestMode.Auto?"Охват   "+t.Coverage+" %":"Осталось   "+t.Remaining)+"    /    "+t.Latest.Val(194," °C");
        if(t!=null&&!done&&t.DuplicateSmart!=null)desc="Возможен дубль SMART    /    Прошло   "+Fmt.Time(t.Seconds);
        else if(t!=null&&!done&&t.SourceConflict)desc="SMART требует сверки    /    Прошло   "+Fmt.Time(t.Seconds);
        Theme.T(g,desc,14,Theme.Muted,l,450,448,27);
    }
#if TEST
    public void ExerciseSelections(){
        for(int i=0;i<8;i++){
            mode.Exercise(i%mode.Items.Count);
            drives[0].Exercise(i%2);
            drives[1].Exercise(i%2);
            if(begin.Enabled)throw new Exception("Duplicate selection accepted.");
            drives[1].Exercise(1-i%2);
            if(!begin.Enabled)throw new Exception("Two distinct disks rejected.");
        }
        Console.WriteLine("32 menu close/select cycles OK. Both disks and all modes; duplicate guard OK.");
    }
    public void Demo(Run first,Run second){
        tests[0]=first;tests[1]=second;UpdateUi();
    }
    public void Snapshot(string name){
        using(Bitmap bmp=new Bitmap(ClientSize.Width,ClientSize.Height)){
            canvas.DrawToBitmap(bmp,ClientRectangle);bmp.Save(name+".png");
        }
    }
#endif
}
