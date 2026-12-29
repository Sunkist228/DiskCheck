using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
using System.Collections.Generic;

sealed class ArchiveForm:Form {
    sealed class Entry {
        public string Model,Serial,Date,Test,State,Body;
        public int Rank;
        public string Score,Finding,Band,Cover;
        public Entry(string report){
            Body=report;Rank=Archive.Rank(report);Band=Archive.Field(report,"Категория");Cover=Archive.Field(report,"Охват");Score=Archive.Field(report,"Стабильно");
            if(Band=="")Score="Архив";
            var lines=report.Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries);
            Date=(lines.ElementAtOrDefault(0)??"").Split('/').Last().Trim().Replace("   ","  ");
            Model=(lines.ElementAtOrDefault(1)??"—").Split('·')[0].Trim();
            string media=Archive.Field(report,"Накопитель");
            if(media.StartsWith("SSD"))Model=media+" · "+Model;
            Serial=(lines.ElementAtOrDefault(2)??"—").Replace("Серийный номер","").Trim();
            Test="—";
            foreach(string mode in new[]{"Быстрый","Подробный","Полный","Глубокий","Автоматический"})
                if(lines.Any(x=>x.StartsWith(mode+" тест")))Test=mode=="Автоматический"?"Авто":mode;
            string grade=lines.FirstOrDefault(x=>x.StartsWith("ИТОГ"));
            State=grade!=null?grade.Substring(4).Trim(' ','·'):(lines.FirstOrDefault(x=>x.StartsWith(Test+" тест"))??"").Split('/').Last().Trim();
            Finding=(lines.FirstOrDefault(x=>x.StartsWith("Основание    "))??"").Replace("Основание    ","");
            if(media.StartsWith("SSD")&&(Rank==3||Rank==4))Finding="Износ    "+Archive.Field(report,"Износ SSD");
            if(!report.Contains(Archive.GroupPrefix))Score="Архив";
            if(Rank>=0)return;
            if(report.Contains("Проход    остановлен")||report.Contains("/    Остановлен"))State="Остановлен";
            if(report.Contains("Проход    прерван")||report.Contains("/    Прерван"))State="Прерван";
        }
        public override string ToString(){return Model+" "+Serial+" "+Score+" "+Test;}
    }
    readonly SmoothPanel panel;
    readonly ActionButton open,label,enqueue;
    readonly ListBox rows;
    readonly Picker order,mode;
    readonly Dictionary<string,Entry> data;
    readonly string[] reports;
    readonly float z;
    int Px(int n){return (int)Math.Round(z*n);}
    Picker SelectMenu(int x,int w,params string[] items){
        var b=new Picker{BackColor=Theme.Bg,ScaleFactor=z};b.Items.AddRange(items);b.SelectedIndex=0;
        b.SetBounds(Px(x),Px(22),Px(w),Px(43));panel.Controls.Add(b);b.SelectedIndexChanged+=delegate{Rebuild();};return b;
    }
    public ArchiveForm(Form owner,string[] items,bool best){
        Text="История проверок   ·   DiskCheck";Icon=owner.Icon;BackColor=Theme.Bg;StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedSingle;AutoScaleMode=AutoScaleMode.None;MaximizeBox=MinimizeBox=false;
        using(var g=CreateGraphics())z=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Width-36)/1032f,(Screen.PrimaryScreen.WorkingArea.Height-67)/628f));
        ClientSize=new Size(Px(1032),Px(628));reports=items;
        data=items.Distinct().ToDictionary(x=>x,x=>new Entry(x));
        panel=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(panel);
        mode=SelectMenu(540,221,"Все режимы","Быстрый","Подробный","Полный","Глубокий","Авто");
        order=SelectMenu(771,236,"Сначала новые","Сначала лучшие","Сначала худшие");
        rows=new ListBox{SelectionMode=SelectionMode.MultiExtended,IntegralHeight=false,BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(61),
            BackColor=Theme.Panel,ForeColor=Theme.Ink,AccessibleName="Проверки дисков"};
        rows.SetBounds(Px(27),Px(128),Px(977),Px(430));rows.DrawItem+=Row;panel.Controls.Add(rows);
        rows.DoubleClick+=delegate{Open();};
        open=new ActionButton{Text="Открыть отчёт",Kind=2,Glyph="report",ScaleFactor=z,BackColor=Theme.Bg};
        open.SetBounds(Px(806),Px(570),Px(202),Px(44));open.Click+=delegate{Open();};panel.Controls.Add(open);AcceptButton=open;
        label=new ActionButton{Text="Ярлык",Glyph="print",Kind=1,ScaleFactor=z,BackColor=Theme.Bg};
        label.SetBounds(Px(648),Px(570),Px(146),Px(44));panel.Controls.Add(label);
        enqueue=new ActionButton{Text="В очередь",Glyph="print",Kind=0,ScaleFactor=z,BackColor=Theme.Bg};
        enqueue.SetBounds(Px(462),Px(570),Px(174),Px(44));panel.Controls.Add(enqueue);
        enqueue.Click+=delegate{
            var records=rows.SelectedItems.Cast<Entry>().Select(r=>LabelCard.Parse(r.Body)).ToArray();
            LabelQueue.Current.Add(records);LabelQueue.Open(this);
        };
        rows.SelectedIndexChanged+=delegate{
            int n=rows.SelectedItems.Count;
            open.Enabled=n==1;
            label.Text=n==2?"Два ярлыка":"Ярлык";
            enqueue.Enabled=n>=1&&rows.SelectedItems.Cast<Entry>().All(r=>LabelCard.Parse(r.Body)!=null);
            label.Enabled=n<=2&&enqueue.Enabled;
            panel.Invalidate();
        };
        label.Click+=delegate{
            var cards=rows.SelectedItems.Cast<Entry>().Select(r=>LabelCard.Parse(r.Body)).ToArray();
            if(cards.Length>=1&&cards.Length<=2)LabelForm.ShowCards(this,cards);
        };
        var back=new ActionButton{Text="Назад",Kind=4,Glyph="back",ScaleFactor=z,BackColor=Theme.Bg};
        back.SetBounds(Px(24),Px(570),Px(115),Px(44));back.Click+=delegate{Close();};panel.Controls.Add(back);CancelButton=back;
        panel.Paint+=delegate(object sender,PaintEventArgs e){
            var g=e.Graphics;Theme.Begin(g,z);Theme.Mark(g,"history",Theme.Blue,24,30,26);
            Theme.T(g,"История проверок",24,Theme.Ink,64,16,292,52,true);
            Theme.T(g,"Показано "+rows.Items.Count+" из "+items.Length,14,Theme.Muted,308,22,221,42);
            Theme.Card(g,24,83,983,479);
            int[] x={44,239,493,639,873};string[] headings={"Дата и время","Диск и серийный номер","Режим / охват","Отбор","Стабильно"};
            for(int i=0;i<5;i++)Theme.T(g,headings[i],14,Theme.Muted,x[i],92,240,29,true);
            Theme.Rule(g,26,127,1004,127);
            Theme.T(g,rows.SelectedItems.Count>1?"Выбрано отчётов    "+rows.SelectedItems.Count:"Выбор нескольких с Ctrl или Shift",14,Theme.Muted,153,572,308,40);
            if(rows.Items.Count==0)Theme.T(g,items.Length==0?"Здесь появятся результаты первой проверки.":"Для этого режима пока нет отчётов.",17,Theme.Muted,50,266,930,56,true,StringAlignment.Center);
        };
        if(best)order.SelectedIndex=1;else Rebuild();
    }
    void Open(){
        if(rows.SelectedItems.Count!=1)return;
        Entry entry=rows.SelectedItem as Entry;if(entry!=null)History.Show(this,entry.Model,entry.Body);
    }
    void Rebuild(){
        rows.BeginUpdate();rows.Items.Clear();
        foreach(string report in Archive.Sorted(reports,order.SelectedIndex)){
            Entry item=data[report];if(mode.SelectedIndex==0||mode.Text==item.Test)rows.Items.Add(item);
        }
        enqueue.Enabled=label.Enabled=open.Enabled=rows.Visible=rows.Items.Count>0;
        if(rows.Items.Count>0)rows.SelectedIndex=0;
        rows.EndUpdate();panel.Invalidate();
    }
    void Row(object sender,DrawItemEventArgs e){
        if(e.Index<0)return;
        var r=(Entry)rows.Items[e.Index];var g=e.Graphics;var state=g.Save();
        g.TranslateTransform(0,e.Bounds.Top);Theme.Begin(g,z);
        bool selected=(e.State&DrawItemState.Selected)!=0;
        Theme.Fill(g,selected?Theme.Tint:Theme.Panel,0,0,980,61);Theme.Rule(g,0,60,978,60);
        if(selected)Theme.Fill(g,Theme.Blue,0,0,4,61);
        Theme.T(g,r.Date,14,Theme.Muted,17,0,188,60);
        Theme.T(g,r.Model,15,Theme.Ink,212,5,243,26,true);
        Theme.T(g,r.Serial,13,Theme.Muted,212,30,230,24);
        Theme.T(g,r.Test,15,Theme.Ink,466,5,132,26);
        Theme.T(g,r.Cover,13,Theme.Muted,466,30,132,24);
        Color ink=r.Rank<0?Theme.Muted:r.Rank==0?Theme.Red:r.Rank==1?Theme.Amber:r.Rank==2?Theme.Blue:r.Rank==3?Theme.Muted:Theme.Green;
        string[] title=r.State.Split('·');
        Theme.T(g,(r.Band==""||r.Band=="—"?"":r.Band+" / ")+title[0].Trim(),14,ink,612,r.Finding.Length>0?5:0,218,r.Finding.Length>0?26:60,true);
        if(r.Finding.Length>0)Theme.T(g,r.Finding,13,Theme.Muted,612,30,216,24);
        Theme.Rect(g,r.Rank<0?Theme.Bg:Theme.Pale(ink),834,14,114,32,8);
        Theme.T(g,r.Score,15,Theme.Ink,834,14,114,32,true,StringAlignment.Center);
        g.Restore(state);
    }
#if TEST
    public void CheckLabels(){
        rows.SetSelected(1,true);
        if(!label.Enabled||label.Text!="Два ярлыка"||open.Enabled)throw new Exception("History selection pair");
        rows.SetSelected(2,true);
        if(label.Enabled||!enqueue.Enabled)throw new Exception("History limit");
        rows.ClearSelected();rows.SetSelected(0,true);
        if(!label.Enabled||!open.Enabled)throw new Exception("History single selection");
    }
    public void Snapshot(){using(var b=new Bitmap(ClientSize.Width,ClientSize.Height)){panel.DrawToBitmap(b,ClientRectangle);b.Save("archive.png");}}
#endif
}
