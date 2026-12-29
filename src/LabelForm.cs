using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

sealed class LabelForm:Form {
    readonly float z;
    readonly SmoothPanel panel;
    readonly Picker size,paper;
    readonly TextBox[] tags;
    readonly LabelCard[] items;
    readonly ActionButton show;
    LabelSheet sheet;
    string saved,note;
    int Px(int n){return (int)Math.Round(n*z);}
    int LeftFor(int i){return items.Length==1?255:24+462*i;}
    ActionButton ButtonAt(string name,string icon,int kind,int x,int width,Action run){
        var b=new ActionButton{Text=name,Glyph=icon,Kind=kind,ScaleFactor=z,BackColor=Theme.Bg};
        b.SetBounds(Px(x),Px(483),Px(width),Px(44));panel.Controls.Add(b);b.Click+=delegate{run();};return b;
    }
    Picker Options(int left,int width,params string[] names){
        var p=new Picker{BackColor=Theme.Bg,ScaleFactor=z};
        p.Items.AddRange(names);p.SelectedIndex=0;
        p.SetBounds(Px(left),Px(19),Px(width),Px(42));panel.Controls.Add(p);
        p.SelectedIndexChanged+=delegate{RefreshSheet();};return p;
    }
    public static void Open(Form owner,params Run[] runs){
        ShowCards(owner,runs.Select(t=>LabelCard.Parse(t.Report())).ToArray());
    }
    public static void ShowCards(Form owner,params LabelCard[] cards){
        if(cards.Any(c=>c==null)){MessageBox.Show(owner,"Для этого отчёта не хватает данных.","DiskCheck");return;}
        using(var window=new LabelForm(owner,cards))window.ShowDialog(owner);
    }
    internal LabelForm(Form owner,LabelCard[] cards){
        items=cards;Text="Ярлыки для печати    ·    DiskCheck";Icon=owner.Icon;
        BackColor=Theme.Bg;StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedSingle;
        AutoScaleMode=AutoScaleMode.None;MaximizeBox=MinimizeBox=false;
        using(var g=CreateGraphics())z=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Width-36)/940f,(Screen.PrimaryScreen.WorkingArea.Height-67)/550f));
        ClientSize=new Size(Px(940),Px(550));
        panel=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(panel);
        size=Options(444,199,"70 × 45 мм","58 × 40 мм");
        paper=Options(655,260,"На листе A4","По одному на страницу");
        tags=new TextBox[items.Length];
        for(int i=0;i<items.Length;i++){
            int left=LeftFor(i);
            var box=new TextBox{MaxLength=26,Font=new Font("Segoe UI",15*z,GraphicsUnit.Pixel),ForeColor=Theme.Ink,
                BackColor=Theme.Panel,BorderStyle=BorderStyle.None,AccessibleName="Пометка для "+cards[i].Number};
            box.SetBounds(Px(left+95),Px(382),Px(323),Px(25));panel.Controls.Add(box);tags[i]=box;
            var queued=LabelQueue.Current.Cards.FirstOrDefault(c=>c.Id==items[i].Id);
            box.Text=(queued??items[i]).Tag??"";box.TextChanged+=delegate{RefreshSheet();};
        }
        CancelButton=ButtonAt("Назад","back",4,24,122,Close);
        show=ButtonAt("Показать PDF","folder",4,202,198,Reveal);
        ButtonAt("Сохранить PDF","report",1,505,206,SavePdf);
        ButtonAt("Печать…","print",2,721,194,PrintCards);
        FormClosing+=delegate{
            var q=LabelQueue.Current;
            for(int i=0;i<items.Length;i++){
                var item=q.Cards.FirstOrDefault(c=>c.Id==items[i].Id);
                if(item!=null)item.Tag=tags[i].Text;
            }
            q.Save();
        };
        panel.Paint+=PaintPanel;
        RefreshSheet();
    }
    void RefreshSheet(){
        if(sheet!=null)sheet.Dispose();
        sheet=new LabelSheet(items,tags.Select(x=>x.Text).ToArray(),size.SelectedIndex==1,paper.SelectedIndex==1);
        note=null;saved=null;show.Visible=false;panel.Invalidate();
    }
    protected override void Dispose(bool disposing){
        if(disposing&&sheet!=null){sheet.Dispose();sheet=null;}
        base.Dispose(disposing);
    }
    void PaintPanel(object sender,PaintEventArgs e){
        if(sheet==null)return;
        var g=e.Graphics;Theme.Begin(g,z);Theme.Mark(g,"print",Theme.Blue,25,26,26);
        Theme.T(g,items.Length==2?"Ярлыки для двух дисков":"Ярлык для диска",23,Theme.Ink,64,14,365,48,true);
        for(int i=0;i<items.Length;i++){
            int x=LeftFor(i);
            int w=sheet.Width==70?430:374,h=(int)Math.Round(w*sheet.Height/(double)sheet.Width);
            int l=x+(430-w)/2,top=81+(278-h)/2;
            Theme.Fill(g,Theme.Line,l-1,top-1,w+2,h+3);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(sheet.Cards[i],new Rectangle(l,top,w,h));
            Theme.Rect(g,Theme.Panel,x,371,430,42,10,Theme.Line);
            Theme.T(g,"Пометка",14,Theme.Muted,x+14,371,78,42,true);
        }
        bool ambiguous=items.Any(x=>x.Serial=="не указан")||items.Length==2&&String.Equals(items[0].Serial,items[1].Serial,StringComparison.OrdinalIgnoreCase);
        string hint=ambiguous?"Сверьте номера дисков и добавьте пометки. Серийные номера совпадают или отсутствуют.":
            sheet.Separate?"Задайте в принтере размер этикетки "+sheet.Width+" × "+sheet.Height+" мм. Печатайте в масштабе 100 %.":
            "Масштаб печати 100 %. Вырежьте по рамке. Пустую строку можно подписать от руки.";
        Theme.T(g,note??hint,15,note!=null?Theme.Green:ambiguous?Theme.Amber:Theme.Muted,19,425,902,40,false,StringAlignment.Center);
    }
    void SavePdf(){
        try{
            byte[] data=sheet.Pdf();string path=Path.Combine(History.DirectoryPath(true),"Labels-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".pdf");
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(data,0,data.Length);
            saved=path;show.Visible=true;note="PDF сохранён в папке отчётов. Нажмите «Показать PDF», чтобы найти файл.";panel.Invalidate();
        }catch(Exception e){MessageBox.Show(this,e.Message,"Не удалось сохранить PDF");}
    }
    void Reveal(){
        try{
            if(!File.Exists(saved))throw new IOException("Файл перемещён или удалён.");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+saved+"\""){UseShellExecute=false});
        }catch(Exception e){MessageBox.Show(this,e.Message);}
    }
    void PrintCards(){
        try{
            if(sheet.Print(this)){note="Задание передано на печать.";panel.Invalidate();}
        }catch(Exception e){MessageBox.Show(this,e.Message,"Проверьте параметры печати");}
    }
#if TEST
    public void SnapshotLabels(string name,bool compact){
        size.SelectedIndex=compact?1:0;paper.SelectedIndex=compact?1:0;
        tags[0].Text="Полка 2";
        if(tags.Length==2)tags[1].Text="Проверить отдельно";
        using(var bmp=new Bitmap(ClientSize.Width,ClientSize.Height)){panel.DrawToBitmap(bmp,ClientRectangle);bmp.Save(name+".png");}
        File.WriteAllBytes(name+".pdf",sheet.Pdf());
    }
#endif
}

