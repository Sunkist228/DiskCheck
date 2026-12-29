using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Diagnostics;

sealed class QueueForm:Form {
    readonly LabelQueue q;
    readonly float z;
    readonly SmoothPanel panel;
    readonly ListBox rows;
    readonly TextBox tag;
    readonly ActionButton auto,remove,print,pdf,mark,file;
    readonly Picker format,portion;
    bool syncing;
    int visibleCount;
    string saved;
    int Px(int n){return (int)Math.Round(z*n);}
    int Count{get{return q.Take(portion.SelectedIndex==1,visibleCount);}}
    int Capacity{get{return LabelSheet.Capacity(q.Compact);}}
    ActionButton Btn(string text,string glyph,int type,int x,int y,int w,Action action){
        var b=new ActionButton{Text=text,Glyph=glyph,Kind=type,ScaleFactor=z,BackColor=Theme.Bg};
        b.SetBounds(Px(x),Px(y),Px(w),Px(42));panel.Controls.Add(b);b.Click+=delegate{action();};return b;
    }
    Picker Options(int x,int w,int selected,params string[] items){
        var p=new Picker{ScaleFactor=z,BackColor=Theme.Bg};
        p.Items.AddRange(items);p.SelectedIndex=selected;p.SetBounds(Px(x),Px(18),Px(w),Px(42));panel.Controls.Add(p);
        return p;
    }
    public QueueForm(Form owner,LabelQueue queue){
        q=queue;visibleCount=q.Cards.Count;Icon=owner.Icon;Text="Очередь ярлыков    ·    DiskCheck";BackColor=Theme.Bg;
        MaximizeBox=MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedSingle;AutoScaleMode=AutoScaleMode.None;
        using(var g=CreateGraphics())z=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Width-36)/1000f,(Screen.PrimaryScreen.WorkingArea.Height-67)/663f));
        ClientSize=new Size(Px(1000),Px(663));panel=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(panel);
        auto=Btn("","",1,309,18,210,()=>{q.Auto=!q.Auto;q.Save();UpdateButtons();});
        format=Options(530,222,q.Compact?0:1,"58 × 40 мм  ·  21 шт.","65 × 45 мм  ·  18 шт.");
        portion=Options(764,211,0,"Вся очередь","Полные листы");
        format.SelectedIndexChanged+=delegate{q.Compact=format.SelectedIndex==0;q.First=0;q.Save();UpdateButtons();};
        portion.SelectedIndexChanged+=delegate{UpdateButtons();};
        rows=new ListBox{DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(54),BorderStyle=BorderStyle.None,ForeColor=Theme.Ink,
            BackColor=Theme.Panel,IntegralHeight=false,AccessibleName="Очередь по порядку добавления"};
        rows.SetBounds(Px(29),Px(127),Px(580),Px(324));rows.DrawItem+=DrawRow;panel.Controls.Add(rows);
        rows.SelectedIndexChanged+=delegate{SelectRow();};
        rows.DoubleClick+=delegate{
            if(rows.SelectedIndex>=0){LabelForm.ShowCards(this,q.Cards[rows.SelectedIndex]);SelectRow();rows.Invalidate();}
        };
        tag=new TextBox{MaxLength=26,Font=new Font("Segoe UI",15*z,GraphicsUnit.Pixel),BackColor=Theme.Panel,ForeColor=Theme.Ink,BorderStyle=BorderStyle.None};
        tag.SetBounds(Px(132),Px(484),Px(303),Px(25));tag.AccessibleName="Пометка выбранного диска";panel.Controls.Add(tag);
        tag.TextChanged+=delegate{
            if(syncing||rows.SelectedIndex<0)return;
            q.Cards[rows.SelectedIndex].Tag=tag.Text;rows.Invalidate();panel.Invalidate();
        };
        tag.Leave+=delegate{q.Save();};
        remove=Btn("Убрать","",3,461,473,133,delegate{
            int i=rows.SelectedIndex;if(i<0)return;
            q.Cards.RemoveAt(i);visibleCount--;q.Save();Reload(i);
        });
        remove.BackColor=Theme.Panel;
        CancelButton=Btn("Назад","back",4,22,598,116,Close);
        file=Btn("Показать PDF","folder",4,143,598,170,Reveal);
        mark=Btn("Отпечатано","check",1,333,598,210,Mark);
        pdf=Btn("Сохранить PDF","report",0,552,598,212,()=>Output(false));
        print=Btn("Печать…","print",2,774,598,201,()=>Output(true));
        panel.Paint+=PaintPanel;
        panel.MouseClick+=delegate(object sender,MouseEventArgs e){
            int x=(int)(e.X/z)-686,y=(int)(e.Y/z)-139;
            if(x<0||x>=240||y<0||y>=336)return;
            q.First=(y*(Capacity/3)/336)*3+x/80;q.Save();UpdateButtons();
        };
        FormClosing+=delegate{q.Save();};
        Reload(0);
    }
    void Reload(int at){
        rows.BeginUpdate();rows.Items.Clear();
        foreach(var c in q.Cards.Take(visibleCount))rows.Items.Add(c.Model+" "+c.Serial);
        if(visibleCount>0)rows.SelectedIndex=Math.Min(visibleCount-1,at);
        rows.EndUpdate();SelectRow();UpdateButtons();
    }
    void SelectRow(){
        int i=rows.SelectedIndex;syncing=true;
        tag.Enabled=remove.Enabled=i>=0;tag.Text=i<0?"":q.Cards[i].Tag??"";syncing=false;panel.Invalidate();
    }
    void UpdateButtons(){
        int count=Count;
        file.Visible=saved!=null;print.Enabled=pdf.Enabled=mark.Enabled=count>0;
        mark.Text="Отпечатано  ·  "+count;
        auto.Text=q.Auto?"Автосбор включён":"Автосбор выключен";auto.Kind=q.Auto?1:0;auto.Glyph=q.Auto?"check":"";
        rows.Invalidate();panel.Invalidate();
    }
    void DrawRow(object sender,DrawItemEventArgs e){
        int i=e.Index;if(i<0||i>=q.Cards.Count)return;
        var c=q.Cards[i];var g=e.Graphics;var state=g.Save();
        g.TranslateTransform(0,e.Bounds.Top);Theme.Begin(g,z);
        bool selected=(e.State&DrawItemState.Selected)!=0;
        Theme.Fill(g,selected?Theme.Tint:Theme.Panel,0,0,580,54);
        if(selected)Theme.Fill(g,Theme.Blue,0,0,3,54);
        Theme.Rule(g,0,53,580,53);
        Theme.T(g,(i+1).ToString(),14,i<Count?Theme.Blue:Theme.Muted,7,0,46,53,true,StringAlignment.Center);
        Theme.T(g,c.Model,15,Theme.Ink,58,3,277,25,true);
        Theme.T(g,"S/N "+c.Serial+"   ·   "+c.Number,13,Theme.Muted,58,26,277,23);
        Theme.T(g,(String.IsNullOrEmpty(c.Category)?"":c.Category+" / ")+c.State,14,c.Warning?Theme.Red:c.Good?Theme.Green:Theme.Muted,348,3,207,25,true);
        Theme.T(g,String.IsNullOrWhiteSpace(c.Tag)?c.Date:c.Tag,13,Theme.Muted,348,26,206,23);
        g.Restore(state);
    }
    void PaintPanel(object sender,PaintEventArgs e){
        var g=e.Graphics;Theme.Begin(g,z);
        Theme.Mark(g,"print",Theme.Blue,24,26,25);Theme.T(g,"Очередь ярлыков",23,Theme.Ink,63,12,243,50,true);
        Theme.Card(g,24,79,590,453);Theme.Card(g,631,79,344,453);
        int n=Count,cap=Capacity,pages=n==0?0:(q.First+n+cap-1)/cap;
        Theme.T(g,"В очереди   "+visibleCount,18,Theme.Ink,45,87,224,33,true);
        Theme.Right(g,"К печати   "+n+"    /    Листов A4   "+pages,15,Theme.Blue,252,87,340,33);
        Theme.Rule(g,25,124,613,124);
        if(visibleCount==0){
            Theme.T(g,"Пока нет ярлыков",19,Theme.Ink,40,215,558,40,true,StringAlignment.Center);
            Theme.T(g,q.Auto?"Результаты новых проверок появятся здесь.":"Включите автосбор или добавьте отчёты из истории.",15,Theme.Muted,40,258,558,32,false,StringAlignment.Center);
        }
        Theme.Rule(g,26,460,612,460);Theme.T(g,"Пометка",14,Theme.Muted,43,473,86,40,true);
        Theme.Rule(g,129,509,441,509);
        Theme.T(g,"Первый лист  ·  старт с № "+(q.First+1),17,Theme.Ink,642,88,322,37,true,StringAlignment.Center);
        int h=336/(cap/3);
        for(int i=0;i<cap;i++){
            int x=686+80*(i%3),y=139+h*(i/3),index=i-q.First;
            bool filled=index>=0&&index<n;
            bool focus=filled&&index==rows.SelectedIndex;
            Theme.Rect(g,focus?Theme.Blue:filled?Theme.Tint:index<0?Theme.Tile:Theme.Soft,x+1,y+1,77,h-3,5,i==q.First?Theme.Blue:Theme.Line);
            Theme.T(g,index<0?"—":filled?(index+1).ToString():"",16,focus?Color.White:filled?Theme.Blue:Theme.Muted,x,y,78,h-2,true,StringAlignment.Center);
        }
        Theme.T(g,"Нажмите первую свободную ячейку",14,Theme.Muted,635,482,335,36,false,StringAlignment.Center);
        string info=LabelQueue.Error!=null?"Очередь только в памяти. "+LabelQueue.Error:
            q.Cards.Count>visibleCount?"Новые ярлыки сохранены. Откройте очередь заново, чтобы включить их в печать.":
            visibleCount==0?"Можно добавить несколько отчётов из истории с помощью Ctrl или Shift.":
            portion.SelectedIndex==1?(n==0?"До полного листа не хватает "+(cap-q.First-visibleCount)+" шт. Для печати сейчас выберите «Вся очередь».":"Останется в очереди после отметки    "+(visibleCount-n)+" шт."):
            ((q.First+n)%cap==0?"Листы заполнены.":"До заполнения листа   "+(cap-(q.First+n)%cap)+" шт.")+"    /    После печати нажмите «Отпечатано».";
        Theme.T(g,info,15,LabelQueue.Error!=null?Theme.Red:Theme.Muted,20,541,958,38,false,StringAlignment.Center);
    }
    void Reveal(){
        try{
            if(!File.Exists(saved))throw new IOException("Файл перемещён или удалён.");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"/select,\""+saved+"\""){UseShellExecute=false});
        }catch(Exception e){MessageBox.Show(this,e.Message);}
    }
    void Output(bool direct){
        if(Count<1)return;
        try{
            using(var sheet=q.Make(Count)){
                if(direct){sheet.Print(this);return;}
                var path=Path.Combine(History.DirectoryPath(true),"Batch-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".pdf");
                var data=sheet.Pdf();
                using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(data,0,data.Length);
                saved=path;UpdateButtons();Reveal();
            }
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Ярлыки");}
    }
    void Mark(){
        int n=Count;if(n==0)return;
        bool partial=(q.First+n)%Capacity!=0;
        string message="Убрать из очереди первые "+n+" шт.? Отчёты останутся в истории.";
        if(partial)message+="\r\n\r\nСледующая свободная ячейка № "+((q.First+n)%Capacity+1)+". Для нового листа нажмите первую ячейку на схеме.";
        if(MessageBox.Show(this,message,"Подтвердите печать",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        q.Printed(n,partial);visibleCount-=n;Reload(0);
    }
#if TEST
    public void Snapshot(){
        using(var image=new Bitmap(ClientSize.Width,ClientSize.Height)){panel.DrawToBitmap(image,ClientRectangle);image.Save("queue.png");}
    }
#endif
}
