using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;

sealed class SummaryForm:Form {
    readonly Run t;
    readonly float scale;
    readonly SmoothPanel canvas;
    readonly TextBox details;
    bool expanded;
    int Px(int n){return (int)Math.Round(n*scale);}
    ActionButton Btn(string title,int x,int width,int kind){
        var b=new ActionButton{Text=title,AccessibleName=title,ScaleFactor=scale,Kind=kind,BackColor=Theme.Bg};
        b.SetBounds(Px(x),Px(603),Px(width),Px(40));canvas.Controls.Add(b);return b;
    }
    public SummaryForm(Form parent,Run test){
        t=test;
        AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedSingle;
        Text="Результат   ·   "+t.Disk.Model+"   ·   DiskCheck 1.9.1";Icon=parent.Icon;MinimizeBox=MaximizeBox=false;
        using(Graphics g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Height-67)/671f,(Screen.PrimaryScreen.WorkingArea.Width-36)/964f));
        ClientSize=new Size(Px(964),Px(671));BackColor=Theme.Bg;
        canvas=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(canvas);canvas.Paint+=Draw;
        details=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,Font=new Font("Consolas",14*scale,GraphicsUnit.Pixel),
            ForeColor=Theme.Ink,BackColor=Theme.Panel,ScrollBars=ScrollBars.Vertical,Text=t.Report(),TabStop=true};
        details.SetBounds(Px(46),Px(92),Px(874),Px(468));canvas.Controls.Add(details);details.Visible=false;
        var toggle=Btn("Весь отчёт",25,150,1);toggle.Glyph="report";
        toggle.Click+=delegate{expanded=!expanded;details.Visible=expanded;toggle.Text=expanded?"Сводка":"Весь отчёт";toggle.Glyph=expanded?"back":"report";canvas.Invalidate();};
        var copy=Btn("Скопировать",183,155,0);copy.Glyph="copy";
        copy.Click+=delegate{try{Clipboard.SetText(t.Report());copy.Text="Скопировано";}catch{copy.Text="Повторить";}};
        var file=Btn("Файл",346,117,0);file.Glyph="folder";file.Enabled=t.SavedPath!=null;
        file.Click+=delegate{Reveal(t.SavedPath);};
        if(t.CsvPath!=null){
            var csv=Btn("Карта CSV",471,146,0);csv.Glyph="grid";csv.Click+=delegate{Reveal(t.CsvPath);};
        }
        var label=Btn("Ярлык",625,145,1);label.Glyph="print";label.Click+=delegate{LabelForm.Open(this,t);};
        var close=Btn("Готово",778,160,2);close.Click+=delegate{Close();};
        CancelButton=close;AcceptButton=close;Shown+=delegate{details.Select(0,0);close.Focus();};
    }
    void Reveal(string path){
            try{
                if(!File.Exists(path))throw new IOException("Отчёт был перемещён или удалён.");
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+path+"\""){UseShellExecute=false});
            }catch(Exception e){MessageBox.Show(this,e.Message);}
    }
    void Draw(object sender,PaintEventArgs e){
        var g=e.Graphics;Theme.Begin(g,scale);
        Theme.Mark(g,"report",Theme.Blue,25,26,23);
        Theme.T(g,t.Disk.ToString(),19,Theme.Ink,59,12,556,46,true);
        Theme.Right(g,t.Mode+"   /   "+t.Finish,15,Theme.Muted,599,14,338,42);
        if(expanded){Theme.Card(g,25,71,913,509);return;}
        Theme.Card(g,25,71,913,219);
        Color accent=t.Accent;int x=65,y=98,r=160;
        using(var p=new Pen(Theme.Tile,12))g.DrawEllipse(p,x,y,r,r);
        if(t.Done>0)using(var p=new Pen(accent,12){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(p,x,y,r,r,-90,360f*(float)((double)t.Done/t.Disk.Size));
        Theme.T(g,t.Coverage+" %",t.Coverage.Length>5?21:32,Theme.Ink,x,y+39,r,59,true,StringAlignment.Center);
        Theme.T(g,"Охват диска",15,Theme.Muted,x,y+94,r,28,false,StringAlignment.Center);
        Theme.T(g,t.VerdictTitle,23,accent,266,87,650,40,true);
        string retries=t.RetryCount==0?"без повторов":"повторных задержек "+t.Confirmed;
        if(t.Latest.Ssd)retries=t.Latest.Kind+"    /    износ "+t.Latest.WearText;
        Theme.T(g,t.Scope+"    /    без ошибок "+t.Percent+"    /    "+retries,15,Theme.Muted,266,124,645,27);
        using(var f=new Font("Segoe UI",15,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(Theme.Ink))
        using(var muted=new SolidBrush(Theme.Muted))
        using(var format=new StringFormat{Trimming=StringTrimming.EllipsisWord}){
            g.DrawString(t.Advice(),f,ink,new RectangleF(264,157,642,48),format);
            g.DrawString(t.Reason,f,muted,new RectangleF(264,213,642,65),format);
        }
        Theme.Card(g,25,307,440,273);Theme.Card(g,482,307,456,273);
        Theme.T(g,"Результаты чтения",19,Theme.Ink,48,320,380,36,true);
        string[] labels={"Стабильно (<150 мс)","Скорость чтения","Ошибки блоков","Подряд / переход ≥150","SMART","Время проверки"};
        string[] vals={t.Stability,t.Done==0?"—":t.Rate.ToString("0.0")+" МБ/с",(t.Errors+t.RecheckErrors).ToString(),t.Linear.Slow+" / "+t.Jumps.Slow,t.SmartResult,Fmt.Time(t.Seconds)};
        Theme.T(g,"Все блоки чтения",18,Theme.Ink,505,320,246,36,true);
        Theme.Right(g,"P99   "+t.Percentile(99)+" мс",14,Theme.Blue,757,320,157,36);
        for(int i=0;i<6;i++){
            int top=362+i*34;
            Theme.T(g,labels[i],15,Theme.Muted,48,top,221,28);
            Theme.Right(g,vals[i],16,(i==2&&t.Errors+t.RecheckErrors>0)||(i==4&&t.Risk)?Theme.Red:Theme.Ink,244,top,197,28);
            Theme.T(g,Run.Bands[i].Replace("–< ","–")+" мс",14,Theme.Muted,505,top,121,28);
            Theme.Meter(g,625,top+11,188,t.Processed==t.Errors?0:t.Hist[i]/(double)(t.Processed-t.Errors),i<4?Theme.Blue:Theme.Levels[i-2]);
            Theme.Right(g,t.Hist[i].ToString("N0"),14,Theme.Ink,819,top,95,28);
        }
        if(t.CsvPath==null)Theme.T(g,t.SavedPath!=null?"В истории":"Файл не сохранён",14,t.SavedPath!=null?Theme.Green:Theme.Red,466,604,153,41,true,StringAlignment.Center);
    }
#if TEST
    public void Snapshot(){
        using(Bitmap bmp=new Bitmap(ClientSize.Width,ClientSize.Height)){
            canvas.DrawToBitmap(bmp,ClientRectangle);bmp.Save("summary.png");
        }
    }
#endif
}
