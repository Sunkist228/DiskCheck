using System;
using System.Drawing;
using System.Windows.Forms;

sealed class UpdateForm:Form {
    readonly Updates u;
    readonly bool occupied;
    readonly ActionButton check,install,later,skip,restore,undo,channel;
    readonly CheckBox automatic,download,apply;
    readonly TextBox notes;
    readonly Label state;
    readonly float z;
    int P(int n){return (int)Math.Round(z*n);}
    ActionButton Button(string text,int x,int y,int w,int kind,Action click){
        var b=new ActionButton{Text=text,AccessibleName=text,Kind=kind,ScaleFactor=z,BackColor=Theme.Panel};
        b.SetBounds(P(x),P(y),P(w),P(40));b.Click+=delegate{click();};Controls.Add(b);return b;
    }
    CheckBox Option(string text,int y,bool initial,Action<bool> save){
        var b=new CheckBox{Text=text,Checked=initial,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=new Font("Segoe UI",15*z,GraphicsUnit.Pixel)};
        b.SetBounds(P(32),P(y),P(382),P(30));b.CheckedChanged+=delegate{save(b.Checked);u.Save();};Controls.Add(b);return b;
    }
    public UpdateForm(Updates updates,bool busy){
        u=updates;occupied=busy;
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
        Text="Обновления   ·   DiskCheck";MinimizeBox=MaximizeBox=false;ShowInTaskbar=false;BackColor=Theme.Panel;DoubleBuffered=true;
        using(var g=CreateGraphics())z=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Width-40)/650f,(Screen.PrimaryScreen.WorkingArea.Height-80)/556f));
        ClientSize=new Size(P(650),P(556));
        check=Button("Проверить",462,23,160,1,()=>u.Check(true));
        state=new Label{Font=new Font("Segoe UI",14*z,GraphicsUnit.Pixel),ForeColor=Theme.Muted,AutoEllipsis=true};
        state.SetBounds(P(29),P(84),P(593),P(40));Controls.Add(state);
        notes=new TextBox{ReadOnly=true,Multiline=true,BorderStyle=BorderStyle.None,ForeColor=Theme.Ink,BackColor=Theme.Soft,ScrollBars=ScrollBars.Vertical,Font=new Font("Segoe UI",15*z,GraphicsUnit.Pixel)};
        notes.SetBounds(P(46),P(142),P(558),P(85));Controls.Add(notes);
        channel=Button("",421,263,201,1,()=>{u.Options.Beta=!u.Options.Beta;u.SwitchChannel();u.Check(true);});
        automatic=Option("Проверять раз в сутки",266,u.Options.Check,v=>u.Options.Check=v);
        download=Option("Скачивать обновления в фоне",300,u.Options.Background,v=>u.Options.Background=v);
        apply=Option("Автоматически устанавливать при выходе",334,u.Options.OnExit,v=>{
            u.Options.OnExit=v;if(v)download.Checked=true;
            if(u.Ready)u.Scheduled=v;
            if(v&&!u.Ready&&u.Offer!=null)u.Download(true);
        });
        Button("История изменений",26,379,192,4,u.OpenHistory);
        restore=Button("Вернуть прошлую версию",355,379,267,0,()=>{
            if(!occupied&&MessageBox.Show(this,"Вернуть версию "+u.Rollback+" и перезапустить DiskCheck?","Возврат версии",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){u.Exit=21;Close();}
        });
        skip=Button("Пропустить версию",25,492,180,4,()=>{u.Delay(true);Close();});
        undo=Button("Отменить установку",25,492,195,0,()=>{u.Scheduled=false;u.Options.OnExit=false;apply.Checked=false;u.Save();});
        later=Button("Позже",256,492,111,0,()=>{if(u.Offer!=null&&!u.Scheduled&&!u.Busy)u.Delay(false);Close();});
        install=Button("",375,492,247,2,()=>{
            if(u.Offer==null||u.Scheduled){Close();return;}
            if(!u.Ready){u.Download(occupied);return;}
            if(occupied)u.Scheduled=true;else u.Exit=19;
            u.Notify();Close();
        });
        u.Changed+=RefreshState;FormClosed+=delegate{u.Changed-=RefreshState;};RefreshState();
    }
    void RefreshState(){
        bool found=u.Offer!=null;
        check.Enabled=channel.Enabled=!u.Busy&&!u.Scheduled;
        check.Text=u.Busy?"Подождите…":"Проверить";
        channel.Text=u.Options.Beta?"Канал · Тестовый":"Канал · Стабильный";
        automatic.Enabled=apply.Enabled=!u.Busy;
        download.Enabled=!u.Busy&&!u.Options.OnExit;
        state.Text=u.Scheduled?"Установка запланирована на выход из DiskCheck":u.Status;
        notes.Text=found?u.Offer.notes.Replace("\r","").Replace("\n","\r\n"):
            "Выпуски из Sunkist228/DiskCheck на GitHub\r\n\r\nПрограмма проверяет подпись выпуска и контрольную сумму пакета. Данные ваших дисков остаются на компьютере.";
        restore.Enabled=!occupied&&!u.Busy&&u.Rollback!=null&&!u.Scheduled;
        restore.Text=u.Rollback==null?"Вернуть прошлую версию":"Вернуть версию "+u.Rollback;
        skip.Visible=found&&!u.Scheduled;skip.Enabled=!u.Busy;undo.Visible=u.Scheduled;
        later.Visible=found&&!u.Scheduled&&!u.Busy;
        install.Enabled=!u.Busy;
        install.Text=!found||u.Scheduled?"Закрыть":!u.Ready?occupied?"Скачать и отложить":"Скачать":occupied?"Обновить при выходе":"Обновить и перезапустить";
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);var g=e.Graphics;Theme.Begin(g,z);
        Theme.Rect(g,Theme.Blue,28,23,41,41,10);Theme.Mark(g,"refresh",Color.White,37,32,23);
        Theme.T(g,u.Offer==null?"Обновления DiskCheck":"Доступен DiskCheck "+u.Offer.version,21,Theme.Ink,82,13,374,34,true);
        Theme.T(g,"Установлено "+u.Current+(u.Offer==null?"":"   /   "+Fmt.Size(u.Offer.size)),14,Theme.Muted,83,44,365,25);
        Theme.Rect(g,Theme.Soft,28,126,594,118,10,Theme.Line);
        Theme.Rule(g,28,430,622,430);
        Theme.Mark(g,occupied?"time":"shield",Theme.Green,30,448,21);
        Theme.T(g,occupied?"Проверка продолжается. Установка возможна при выходе.":"Настройки, очередь печати и отчёты сохранятся.",15,Theme.Muted,61,440,562,36);
    }
#if TEST
    public void Snapshot(){using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(Point.Empty,Size));b.Save("update-center.png");}}
#endif
}
