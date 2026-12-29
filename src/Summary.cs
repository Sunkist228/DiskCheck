using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;

sealed class SummaryForm:Form {
    const int LayoutWidth=1040,LayoutHeight=688;
    readonly Run t;
    readonly float scale;
    readonly SmoothPanel canvas;
    readonly TextBox details;
    readonly string[] findings;
    bool expanded;
    int Px(int n){return (int)Math.Round(n*scale);}
    ActionButton Btn(string title,int x,int width,int kind){
        var b=new ActionButton{Text=title,AccessibleName=title,ScaleFactor=scale,Kind=kind,BackColor=Theme.Bg};
        b.SetBounds(Px(x),Px(630),Px(width),Px(40));canvas.Controls.Add(b);return b;
    }
    public SummaryForm(Form parent,Run test){
        t=test;
        AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedSingle;
        Text="Результат   ·   "+t.Disk.Model+"   ·   DiskCheck "+Package.Current;Icon=parent.Icon;MinimizeBox=MaximizeBox=false;
        var area=Screen.FromControl(parent).WorkingArea;
        using(Graphics g=CreateGraphics())scale=Math.Min(g.DpiX/96f,Math.Min((area.Height-67)/(float)LayoutHeight,(area.Width-36)/(float)LayoutWidth));
        ClientSize=new Size(Px(LayoutWidth),Px(LayoutHeight));BackColor=Theme.Bg;
        canvas=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(canvas);canvas.Paint+=Draw;
        details=new TextBox{AccessibleName="Весь отчёт",Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,Font=new Font("Consolas",14*scale,GraphicsUnit.Pixel),
            ForeColor=Theme.Ink,BackColor=Theme.Panel,ScrollBars=ScrollBars.Vertical,Text=t.Report(),TabStop=true};
        details.SetBounds(Px(46),Px(82),Px(948),Px(510));canvas.Controls.Add(details);details.Visible=false;
        findings=new[]{t.MediaAssessment,t.ConnectionSummary,t.LatencySummary,t.TrendSummary};
        canvas.AccessibleName=t.VerdictTitle;
        canvas.AccessibleDescription=t.Advice()+Environment.NewLine+String.Join(Environment.NewLine,findings);
        var toggle=Btn("Весь отчёт",25,150,1);toggle.Glyph="report";
        toggle.Click+=delegate{expanded=!expanded;details.Visible=expanded;toggle.AccessibleName=toggle.Text=expanded?"Сводка":"Весь отчёт";toggle.Glyph=expanded?"back":"report";canvas.Invalidate();};
        var copy=Btn("Скопировать",183,155,0);copy.Glyph="copy";
        copy.Click+=delegate{try{Clipboard.SetText(details.Text);copy.Text="Скопировано";}catch{copy.Text="Повторить";}};
        var file=Btn("Файл",346,117,0);file.Glyph="folder";file.Enabled=t.SavedPath!=null;
        file.Click+=delegate{Reveal(t.SavedPath);};
        if(t.CsvPath!=null){
            var csv=Btn("Карта CSV",471,146,0);csv.Glyph="grid";csv.Click+=delegate{Reveal(t.CsvPath);};
        }
        var label=Btn("Ярлык",701,145,1);label.Glyph="print";label.Click+=delegate{LabelForm.Open(this,t);};
        var close=Btn("Готово",854,160,2);close.Click+=delegate{Close();};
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
        Theme.Mark(g,"report",Theme.Blue,25,20,23);
        Theme.T(g,t.Disk.ToString(),19,Theme.Ink,59,9,546,44,true);
        Theme.Right(g,t.Mode+"   /   "+t.Finish+"   /   "+Fmt.Time(t.Seconds),15,Theme.Muted,609,9,406,44);
        if(expanded){Theme.Card(g,25,62,990,552);return;}
        DrawVerdict(g);
        DrawReadings(g);
        DrawFindings(g);
        if(t.CsvPath==null)Theme.T(g,t.SavedPath!=null?"В истории":"Файл не сохранён",14,t.SavedPath!=null?Theme.Green:Theme.Red,471,630,213,40,true,StringAlignment.Center);
    }
    void DrawVerdict(Graphics g){
        Theme.Card(g,25,62,990,180);
        Color accent=t.Accent;
        const int x=54,y=82,r=140;
        using(var p=new Pen(Theme.Tile,10))g.DrawEllipse(p,x,y,r,r);
        if(t.Done>0)using(var p=new Pen(accent,10))g.DrawArc(p,x,y,r,r,-90,360f*(float)((double)t.Done/t.Disk.Size));
        string coverage=t.Coverage;
        Theme.T(g,coverage+" %",coverage.Length>7?17:coverage.Length>5?21:30,Theme.Ink,x,y+34,r,50,true,StringAlignment.Center);
        Theme.T(g,"Охват диска",15,Theme.Muted,x,y+81,r,26,false,StringAlignment.Center);
        Theme.T(g,t.VerdictTitle,22,accent,229,71,431,36,true);
        Theme.Right(g,"Полнота диагностики   /   "+t.EvidenceLevel,15,Theme.Muted,665,71,328,36);
        Theme.T(g,t.Scope+"    /    прочитано "+Fmt.Size(t.Done)+"    /    без ошибок в тесте "+t.Percent,15,Theme.Muted,229,106,764,28);
        using(var f=new Font("Segoe UI",15,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(Theme.Ink))
        using(var muted=new SolidBrush(Theme.Muted))
        using(var format=new StringFormat{Trimming=StringTrimming.EllipsisWord,FormatFlags=StringFormatFlags.LineLimit}){
            g.DrawString(t.Advice(),f,ink,new RectangleF(228,141,764,45),format);
            g.DrawString(t.Reason,f,muted,new RectangleF(228,187,764,45),format);
        }
    }
    void DrawReadings(Graphics g){
        Theme.Card(g,25,256,488,220);Theme.Card(g,527,256,488,220);
        Theme.T(g,"Результаты чтения",18,Theme.Ink,47,264,235,34,true);
        Theme.Right(g,t.Done==0?"—":t.Rate.ToString("0.0")+" МБ/с",15,Theme.Blue,288,264,203,34);
        long errors=t.Errors+t.RecheckErrors;
        string[] labels={"Ошибки чтения","Стабильно подряд (<150 мс)","Подряд / переходы ≥150 мс","Подтверждённые задержки","SMART",t.ControlReads?"Пиковая температура":"Температура"};
        string[] vals={t.Processed>0||errors>0?errors.ToString():"—",t.Stability,t.Processed>0?t.Linear.Slow+" / "+t.Jumps.Slow:"—",
            t.RetryCount-t.RecheckErrors<2?"—":t.Confirmed.ToString(),t.SmartResult,t.ControlReads?(t.PeakTemp==0?"—":t.PeakTemp+" °C"):t.Latest.Val(194," °C")};
        Color[] colors={errors>0?Theme.Red:Theme.Ink,Theme.Ink,Theme.Ink,t.Confirmed>0?Theme.Amber:Theme.Ink,
            t.Risk||t.LinkErrors||t.CounterAlert||t.SourceConflict||t.DuplicateSmart!=null?Theme.Amber:Theme.Ink,t.ThermalSlowdown||t.PeakTemp>=t.Config.TempLimit?Theme.Amber:Theme.Ink};
        Theme.T(g,"Время чтения блоков",18,Theme.Ink,549,264,244,34,true);
        if(t.Done>0)Theme.Right(g,"P99   "+t.Percentile(99)+" мс",15,Theme.Blue,793,264,200,34);
        else Theme.T(g,"Нет успешных чтений",15,Theme.Muted,549,301,444,157,false,StringAlignment.Center);
        for(int i=0;i<6;i++){
            int top=299+i*27;
            Theme.T(g,labels[i],15,Theme.Muted,47,top,244,27);
            Theme.Right(g,vals[i],15,colors[i],291,top,200,27);
            if(t.Done==0)continue;
            Theme.T(g,Run.Bands[i]+" мс",14,Theme.Muted,549,top,115,27);
            Theme.Meter(g,665,top+11,213,t.Hist[i]/(double)Math.Max(1L,t.Processed-t.Errors),i<4?Theme.Blue:Theme.Levels[i-2]);
            Theme.Right(g,t.Hist[i].ToString("N0"),14,Theme.Ink,884,top,109,27);
        }
    }
    void DrawFindings(Graphics g){
        Theme.Card(g,25,490,990,124);
        string[] labels={"Носитель","Подключение","Задержки","Динамика"};
        string[] icons={"disk","swap","pulse","history"};
        bool[] warning={t.Risk,t.LinkErrors||t.DuplicateSmart!=null||t.SourceConflict||t.Errors+t.RecheckErrors>0,t.LocalConcern||t.Confirmed>0,t.TrendWarning};
        for(int i=0;i<findings.Length;i++){
            int y=498+i*27;
            Theme.Mark(g,icons[i],warning[i]?Theme.Amber:Theme.Blue,47,y+5,18);
            Theme.T(g,labels[i],15,Theme.Muted,76,y,124,27,true);
            Theme.T(g,String.IsNullOrWhiteSpace(findings[i])?"Нет данных":findings[i],15,warning[i]?Theme.Amber:Theme.Ink,204,y,789,27);
        }
    }
#if TEST
    public void Snapshot(){
        using(Bitmap bmp=new Bitmap(ClientSize.Width,ClientSize.Height)){
            canvas.DrawToBitmap(bmp,ClientRectangle);bmp.Save("summary.png");
        }
    }
#endif
}
