using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

sealed class DeepDialog : Form {
    readonly float z;
    readonly Disk[] disks;
    readonly SmoothPanel canvas;
    readonly Picker unit,heat,area,retry;
    readonly TextBox begin,end;
    readonly ActionButton start;
    readonly long last;
    string note;
    bool valid;
    public DeepOptions Options;
    int Px(int n){return (int)Math.Round(z*n);}
    Picker SelectMenu(int x,int y,int w,int selected,params string[] items){
        var b=new Picker{BackColor=Theme.Panel,ScaleFactor=z};
        b.Items.AddRange(items);b.SelectedIndex=selected;
        b.SetBounds(Px(x),Px(y),Px(w),Px(42));canvas.Controls.Add(b);return b;
    }
    TextBox Input(int x,string name,long value){
        var b=new TextBox{AccessibleName=name,BackColor=Theme.Panel,ForeColor=Theme.Ink,
            Font=new Font("Segoe UI",16*z,GraphicsUnit.Pixel),BorderStyle=BorderStyle.None,MaxLength=19,
            Text=value.ToString(CultureInfo.InvariantCulture)};
        b.SetBounds(Px(x),Px(341),Px(183),Px(28));canvas.Controls.Add(b);return b;
    }
    public static DeepOptions Ask(Form owner,float zoom,params Disk[] disks){
        using(var setup=new DeepDialog(owner.Icon,zoom,disks)){
            return setup.ShowDialog(owner)==DialogResult.OK?setup.Options:null;
        }
    }
    public DeepDialog(Icon icon,float zoom,params Disk[] targets){
        disks=targets;z=zoom;last=disks[0].Size/disks[0].Sector-1;
        Text="DiskCheck   ·   Глубокий тест";Icon=icon;AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedSingle;StartPosition=FormStartPosition.CenterParent;
        BackColor=Theme.Bg;MaximizeBox=MinimizeBox=false;ClientSize=new Size(Px(806),Px(626));
        canvas=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(canvas);canvas.Paint+=Draw;
        unit=SelectMenu(44,207,191,1,"64 КиБ","256 КиБ","1024 КиБ");
        heat=SelectMenu(251,207,174,1,"50 °C","55 °C","60 °C","65 °C");
        retry=SelectMenu(442,207,320,0,"Дважды, до 64 участков","Без повторов");
        area=SelectMenu(44,332,269,0,"Весь диск","Диапазон LBA");
        area.Enabled=disks.Length==1;
        begin=Input(343,"Начальный LBA",0);end=Input(568,"Последний LBA",last);
        var cancel=new ActionButton{Text="Отмена",ScaleFactor=z,BackColor=Theme.Bg,DialogResult=DialogResult.Cancel};
        cancel.SetBounds(Px(414),Px(555),Px(138),Px(47));canvas.Controls.Add(cancel);
        start=new ActionButton{Text=disks.Length==1?"Начать чтение":"Запустить оба",Kind=2,ScaleFactor=z,Glyph="play",BackColor=Theme.Bg};
        start.SetBounds(Px(564),Px(555),Px(218),Px(47));canvas.Controls.Add(start);
        CancelButton=cancel;
        start.Click+=delegate{UpdatePlan();if(valid)DialogResult=DialogResult.OK;};
        foreach(var b in new[]{unit,heat,area,retry})b.SelectedIndexChanged+=delegate{UpdatePlan();};
        begin.TextChanged+=delegate{UpdatePlan();};end.TextChanged+=delegate{UpdatePlan();};
        UpdatePlan();
    }
    void UpdatePlan(){
        bool partial=area.SelectedIndex==1;
        begin.Enabled=end.Enabled=begin.Visible=end.Visible=partial;
        valid=false;
        try{
            long a=0,b=last;
            if(partial&&(!Int64.TryParse(begin.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out a)
              ||!Int64.TryParse(end.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out b)||b<a||b>last))
                throw new ArgumentException("Введите номера секторов от 0 до "+last+" в порядке возрастания.");
            Options=new DeepOptions(new[]{65536,262144,1048576}[unit.SelectedIndex],50+5*heat.SelectedIndex,retry.SelectedIndex==0,a,partial?(long?)b:null);
            var p=new Plan(disks[0].Size,disks[0].Sector,TestMode.Deep,Options);
            note=disks.Length==2?"Два полных прохода параллельно. Общий USB-канал влияет на скорость.":
                Fmt.Size(p.Bytes)+"   /   "+p.Count.ToString("N0")+" запросов   /   "+(p.Partial?"без оценки всего диска":"весь адресный диапазон");
            valid=true;
        }catch(ArgumentException e){note=e.Message;}
        start.Enabled=valid;canvas.Invalidate();
    }
    void Draw(object sender,PaintEventArgs e){
        Graphics g=e.Graphics;Theme.Begin(g,z);
        Theme.Mark(g,"detail",Theme.Blue,24,24,28);Theme.T(g,"Глубокая проверка",24,Theme.Ink,64,15,497,43,true);
        Theme.Mark(g,"shield",Theme.Green,618,26,20);Theme.T(g,"Только чтение",15,Theme.Green,647,19,139,33,true);
        Theme.Card(g,24,72,758,73);
        for(int i=0;i<disks.Length;i++){
            int y=disks.Length==1?92:78+i*30;
            Theme.T(g,disks[i].ToString(),16,Theme.Ink,44,y,445,30,true);
            Theme.Right(g,"S/N   "+(String.IsNullOrEmpty(disks[i].Serial)?"—":disks[i].Serial),14,Theme.Muted,494,y,266,30);
        }
        Theme.Card(g,24,162,758,263);
        Theme.T(g,"Блок чтения",14,Theme.Muted,45,174,181,28,true);
        Theme.T(g,"Остановка при",14,Theme.Muted,252,174,174,28,true);
        Theme.T(g,"Проверка медленных блоков",14,Theme.Muted,443,174,318,28,true);
        Theme.T(g,"Замер температуры каждые 2 минуты, если док-станция передаёт показания.",14,Theme.Muted,45,253,715,29);
        Theme.Rule(g,45,290,761,290);
        Theme.T(g,"Область чтения",14,Theme.Muted,45,298,258,28,true);
        Theme.T(g,"Начальный LBA",14,Theme.Muted,333,298,206,28,true);
        Theme.T(g,"Последний LBA включительно",14,Theme.Muted,554,298,217,28,true);
        if(area.SelectedIndex==1){
            Theme.Rect(g,Theme.Panel,331,333,207,40,9,Theme.Line);Theme.Rect(g,Theme.Panel,555,333,207,40,9,Theme.Line);
        }else{
            Theme.Rect(g,Theme.Soft,331,333,207,40,9);Theme.Rect(g,Theme.Soft,555,333,207,40,9);
            Theme.T(g,"0",15,Theme.Muted,345,335,188,36);
            Theme.T(g,disks.Length==1?last.ToString():"Конец каждого диска",15,Theme.Muted,566,335,188,36);
        }
        Theme.T(g,note,14,valid?Theme.Blue:Theme.Red,45,382,714,32,true);
        Theme.Rect(g,Theme.WarnBg,24,443,758,88,12);
        Theme.Mark(g,"warn",Theme.Amber,43,459,22);Theme.T(g,"Перед запуском сохраните важные данные",16,Theme.Amber,75,453,670,30,true);
        Theme.T(g,"Чтение может занять несколько часов. При щелчках или обрывах связи остановите тест.",14,Theme.Ink,75,485,690,30);
        Theme.T(g,"Без записи, исправлений и переназначения",14,Theme.Muted,25,558,368,41);
    }
#if TEST
    public void Snapshot(string file,bool range){
        if(range){area.SelectedIndex=1;begin.Text="8192";end.Text="131071";}
        using(var img=new Bitmap(ClientSize.Width,ClientSize.Height)){canvas.DrawToBitmap(img,ClientRectangle);img.Save(file+".png");}
    }
#endif
}
