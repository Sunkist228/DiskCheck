using System;
using System.Drawing;
using System.Windows.Forms;

partial class App {
    void Draw(object o,PaintEventArgs e){
        var g=e.Graphics;Theme.Begin(g,scale);
        if(run==null)PaintMain(g);else lock(run)PaintMain(g);
    }
    void PaintMain(Graphics g){
        var t=run;Disk d=current;Smart s=t!=null?t.Latest:d==null?new Smart():d.Health;
        bool has=t!=null,done=has&&t.Finished;
        Theme.Fill(g,Theme.Panel,0,0,1080,72);
        Theme.Fill(g,Theme.Panel,0,72,296,628);
        Theme.Rule(g,296,72,296,700);Theme.Rule(g,0,72,1080,72);
        Theme.Logo(g,27,18);
        Theme.Rule(g,1000,20,1000,52);
        Hardware.Draw(g,39,85,218);
        string info=d==null?"—":!smartChecked&&!has?"По запросу":active&&t.Processed==0&&!s.Available?"Запрос…":s.Status;
        if(d!=null){
            Theme.T(g,(s.Ssd?s.Kind:s.Rotating?"HDD":"USB")+"   /   Диск "+d.Number,15,Theme.Muted,26,292,154,28);
            Theme.Right(g,Fmt.Size(d.Size),16,Theme.Ink,164,292,106,28);
        }else Theme.T(g,"Подключите накопитель по USB",14,Theme.Muted,26,292,256,28);
        Theme.Rule(g,26,339,269,339);
        string[] fields={"Серийный номер","Сектор","Температура","Наработка","SMART"};
        string[] vals={d==null||String.IsNullOrEmpty(d.Serial)?"—":d.Serial,d==null?"—":d.Sector+" байт",s.Val(194," °C"),s.Val(9," ч"),info};
        if(s.Ssd){fields[1]="Износ SSD";vals[1]=s.WearText;}
        if(s.ToolSerial!=null&&!s.Conflict)vals[0]=s.ToolSerial;
        for(int i=0;i<5;i++){
            int y=355+i*41;
            Theme.T(g,fields[i],14,Theme.Muted,26,y,133,30);
            Theme.Right(g,vals[i],14,i==4&&s.Risk?Theme.Red:Theme.Ink,i==0?153:133,y,i==0?117:137,30);
        }
        Theme.Rule(g,26,626,269,626);
        Theme.Rect(g,Theme.Tile,324,95,444,48,11);
        Plan p=has?t.Plan:d==null?null:new Plan(d.Size,d.Sector,mode);
        string desc=p==null?"Диск не выбран":p.Sparse?"К чтению "+Fmt.Size(p.Bytes)+" из "+Fmt.Size(d.Size)+"   /   Участков "+p.Zones:"Весь диск   /   "+Fmt.Size(d.Size);
        Theme.Card(g,324,163,728,294);
        if(mode==TestMode.Auto&&p!=null)desc=has?"Охват диска "+t.Coverage+" %   /   "+t.AutoStage:p.Sparse?"Старт "+Fmt.Size(p.Bytes)+"   /   возможно полное чтение":"Весь диск   /   "+Fmt.Size(d.Size);
        if(mode==TestMode.Deep&&p!=null)desc=has?(t.Plan.Partial?t.RangeLabel:"Весь диск")+"   /   "+p.Unit/1024+" КиБ":"Блок, диапазон LBA и контроль температуры";
        if(has&&statistics)DrawStats(g,t);
        else{
        Theme.T(g,p!=null&&p.Sparse?"Карта выборки":"Карта чтения",20,Theme.Ink,349,177,260,36,true);
        Theme.Right(g,desc,14,Theme.Muted,575,180,452,30,false);
        Theme.Map(g,t,350,228,680,172,32);
        if(mode==TestMode.Deep)SurfaceKey.Draw(g,350,413,678);else Theme.Legend(g,350,413,678);
        }
        Theme.Card(g,324,475,728,128);
        Theme.Mark(g,"chart",Theme.Blue,349,496,19);
        Theme.T(g,"Скорость чтения",14,Theme.Muted,375,489,209,31);
        Theme.T(g,has&&t.Done>0?t.Rate.ToString("0.0")+" МБ/с":"— МБ/с",23,Theme.Ink,349,525,175,45,true);
        Theme.Plot(g,t,511,507,193,66);
        Theme.Rule(g,732,494,732,584);
        string[] counters={"Прочитано","Подряд ≥150 мс","Ошибки чтения"};
        string[] values={has?Fmt.Size(t.Done):"—",has?t.Linear.Slow.ToString():"—",has?(t.Errors+t.RecheckErrors).ToString():"—"};
        for(int i=0;i<3;i++){
            Theme.T(g,counters[i],15,Theme.Muted,755,489+i*34,165,31);
            Theme.Right(g,values[i],16,i==2&&has&&t.Errors+t.RecheckErrors>0?Theme.Red:i==1&&has&&t.Linear.Slow>0?Theme.Amber:Theme.Ink,907,489+i*34,121,31);
        }
        string status=busy?"Получение данных":d==null?"Ожидание диска":changed?"Обновите список устройств":"Готов к проверке";
        string subtitle=notice!=""?notice:d==null?"После подключения нажмите кнопку обновления справа вверху.":"Чтение без изменения данных. Отчёт сохранится в истории.";
        Color accent=notice!=""||changed?Theme.Amber:d==null?Theme.Muted:Theme.Blue;
        if(active){
            status=t.Cancelled?"Остановка…":t.Paused?"Пауза":t.Processed==0?"Подготовка диска…":t.LiveMode;
            if(mode==TestMode.Auto)subtitle="Прошло   "+Fmt.Time(t.Seconds)+"      /      До конца этапа   "+t.Remaining+"      /      Охват диска   "+t.Coverage+" %";
            else subtitle="Прошло   "+Fmt.Time(t.Seconds)+"      /      Осталось   "+t.Remaining+"      /      "+t.Processed.ToString("N0")+" из "+t.Plan.Count.ToString("N0")+" блоков";
            if(t.Rechecking&&!t.Cancelled){
                status=(t.Paused?"Пауза   /   ":"")+t.Stage;
                subtitle="Первый проход завершён. Повторных задержек   "+t.Confirmed+"    /    Ошибок повтора   "+t.RecheckErrors;
            }
            if(t.Finalizing)status="Итоговый запрос SMART…";
            accent=t.Paused?Theme.Amber:Theme.Blue;
            Theme.Right(g,t.Rechecking?"Контроль":(100*t.Progress).ToString("0.0")+(mode==TestMode.Auto?" % этапа":" % теста"),17,accent,862,628,190,28);
        }
        if(done){
            status=t.VerdictTitle;
            subtitle=t.Score.HasValue?"Охват "+t.Coverage+" %    /    стабильно "+t.Stability+"    /    SMART "+t.SmartResult:t.Finish+". "+t.Advice();
            accent=t.Accent;
        }
        Theme.Meter(g,324,620,728,has?t.Progress:0,accent);
        Theme.T(g,status,17,accent,325,632,done?535:525,29,true);
        Theme.T(g,subtitle,14,Theme.Muted,325,660,done?546:727,27);
    }
    void DrawStats(Graphics g,Run t){
        Theme.T(g,"Время чтения блоков",20,Theme.Ink,349,177,386,36,true);
        Theme.Right(g,"P50   "+t.Percentile(50)+"     P95   "+t.Percentile(95)+"     P99   "+t.Percentile(99)+" мс",14,Theme.Blue,599,180,429,30);
        long total=t.Processed-t.Errors;
        for(int i=0;i<6;i++){
            int y=218+i*31;
            Theme.T(g,Run.Bands[i].Replace("–< ","–")+" мс",14,Theme.Muted,350,y,111,28);
            double f=total>0?t.Hist[i]/(double)total:0;
            Theme.Meter(g,467,y+11,360,f,i<4?Theme.Blue:Theme.Levels[i-2]);
            Theme.Right(g,t.Hist[i].ToString("N0"),14,Theme.Ink,830,y,108,28);
            Theme.Right(g,(100*f).ToString("0.00")+" %",14,Theme.Muted,937,y,92,28,false);
        }
        Theme.Rule(g,349,409,1025,409);
        string info="Максимум   "+(total>0?t.MaxMs.ToString("0.0")+" мс":"—")+"    /    От 50 мс   "+t.Over50;
        if(t.ControlReads)info+="    /    Повторились   "+t.Confirmed+"    /    Пик   "+(t.PeakTemp==0?"—":t.PeakTemp+" °C");
        Theme.T(g,info,14,Theme.Muted,350,415,678,27);
    }
    int hoverCell=-1;
    void InspectMap(object sender,MouseEventArgs e){
        float x=e.X/scale-350,y=e.Y/scale-228;
        int cell=statistics||run==null||x<0||y<0||x>=680||y>=172?-1:(int)(y*16/172)*32+(int)(x*32/680);
        if(hoverCell==cell)return;
        hoverCell=cell;
        if(cell<0){hint.SetToolTip(Surface,null);return;}
        lock(run)hint.SetToolTip(Surface,run.CellInfo(cell));
    }
}
