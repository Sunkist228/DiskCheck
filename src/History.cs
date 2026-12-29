using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;

static class History {
    public static string Compare(Run first,Run second){
        var b=new StringBuilder("DiskCheck "+Package.Current+"    /    Сравнение результатов\r\n");
        b.AppendLine("Последняя проверка в каждой колонке");
        Run[] both={first,second};
        for(int i=0;i<2;i++){
            Run t=both[i];
            b.AppendLine("\r\n0"+(i+1)+"   "+t.Disk.ToString()+"    S/N "+t.IdentitySerial);
            b.AppendLine(t.Date.ToString("dd.MM.yyyy   HH:mm:ss")+"    /    "+t.Mode);
            b.AppendLine(t.State+"    /    "+t.Finish);
            b.AppendLine("Полнота диагностики    "+t.EvidenceLevel);
            b.AppendLine("Носитель    "+t.MediaAssessment);
            b.AppendLine("Соединение    "+t.ConnectionSummary);
            b.AppendLine("Динамика    "+t.TrendSummary);
            b.AppendLine(t.Reason);
            b.AppendLine(t.Advice());
            if(t.SaveError!=null)b.AppendLine("Не удалось сохранить файл. Скопируйте индивидуальный отчёт.");
        }
        b.AppendLine();
        Action<string,Func<Run,string>> row=(label,get)=>b.AppendLine(label.PadRight(26)+get(first).PadLeft(17)+get(second).PadLeft(17));
        row("Номер в Windows",t=>"Диск "+t.Disk.Number);
        row("Категория",t=>t.Category);
        row("Стабильность",t=>t.Stability);
        row("Переходы от 150 мс",t=>t.Jumps.Slow.ToString());
        row("Подряд от 150 мс",t=>t.Linear.Slow.ToString());
        row("P99 подряд, мс",t=>t.Linear.Millis(99));
        row("P99,9, мс",t=>t.P999);
        row("Без ошибок в тесте",t=>t.Percent);
        row("Область теста",t=>t.Scope);
        row("Прочитано, %",t=>t.Coverage);
        row("Объём чтения",t=>Fmt.Size(t.Done));
        row("Ошибки с повторами",t=>(t.Errors+t.RecheckErrors).ToString());
        row("P95, мс",t=>t.Percentile(95));
        row("P99, мс",t=>t.Percentile(99));
        if(first.ControlReads){
            row("Повторные задержки",t=>t.Confirmed.ToString());
            row("Пик температуры, °C",t=>t.PeakTemp==0?"—":t.PeakTemp.ToString());
        }
        row("От 150 мс",t=>(t.Slow+t.VerySlow).ToString());
        row("Из них от 500 мс",t=>t.VerySlow.ToString());
        row("Максимум, мс",t=>t.Done==0?"—":t.MaxMs.ToString("0.0"));
        row("Средняя скорость, МБ/с",t=>t.Done==0?"—":t.Rate.ToString("0.0"));
        row("Время чтения",t=>Fmt.Time(t.Seconds));
        row("SMART",t=>t.SmartResult);
        row("Тип накопителя",t=>t.Latest.Kind);
        row("Износ SSD",t=>t.Latest.Ssd?t.Latest.WearText:"—");
        row("Источник SMART",t=>t.Latest.Protocol??"Windows / —");
        foreach(int id in new[]{5,197,198,199})row("ATA "+id.ToString("X2")+" после",t=>t.After==null?"—":t.After.Val(id));
        row("Температура, °C",t=>t.Latest.Val(194));
        row("Наработка, ч",t=>t.Latest.Val(9));
        b.AppendLine("\r\nСначала сравнивайте сигналы риска, затем охват и долю байтов в блоках без ошибок.\r\nОбщий канал USB влияет на скорость и задержки. Оценивайте каждый диск по его ошибкам, охвату проверки и доступным данным SMART.");
        return b.ToString();
    }
    public static string Report(this Run t){
        var b=new StringBuilder();Disk d=t.Disk;
        b.AppendLine("DiskCheck "+Package.Current+"   /   "+t.Date.ToString("dd.MM.yyyy   HH:mm:ss"));
        b.AppendLine(d.ToString()+"   /   USB");
        b.AppendLine("Серийный номер     "+(String.IsNullOrEmpty(t.IdentitySerial)?"не передан":t.IdentitySerial));
        b.AppendLine("Накопитель    "+t.Latest.Kind);
        b.AppendLine("Подключение    "+d.Connection);
        if(t.Latest.Ssd)b.AppendLine("Износ SSD    "+t.Latest.WearText);
        if(t.IdentitySerial!=d.Serial)b.AppendLine("Номер USB в Windows    "+d.Serial);
        if(t.Paired)b.AppendLine("Баланс USB    "+t.BalanceText+"    /    ожидание очереди    "+t.BalanceSeconds.ToString("0.000")+" с. Ожидание не входит во время запроса.");
        if(t.Batched)b.AppendLine("JMicron. Чтение по очереди сериями до 8 МиБ. При отсутствии активного соседа лимит снимается.");
        b.AppendLine("\r\nИТОГ    ·    "+t.State);
        b.AppendLine("Категория    "+t.Category);
        b.AppendLine("Охват    "+t.Coverage+" %");
        b.AppendLine("Стабильно    "+t.Stability);
        b.AppendLine("В срок    "+(t.Linear.Requests-t.Linear.Errors-t.Linear.Slow)+" из "+t.Linear.Requests+" последовательных запросов");
        b.AppendLine(Archive.GroupPrefix+t.SortGroup);
        b.AppendLine("Основание    "+t.KeyFinding);
        b.AppendLine(t.Evidence);
        b.AppendLine("Полнота диагностики    "+t.EvidenceLevel);
        b.AppendLine("Носитель    "+t.MediaAssessment);
        b.AppendLine("Соединение    "+t.ConnectionSummary);
        b.AppendLine("Задержки    "+t.LatencySummary);
        b.AppendLine("Динамика    "+t.TrendSummary);
        if(t.ThermalSlowdown)b.AppendLine("Нагрев SSD    "+t.ThermalInfo+".");
        b.AppendLine(Archive.Prefix+t.Percent+(t.Plan.Sparse&&t.Score.HasValue?"    (только выборка)":""));
        b.AppendLine(t.Breakdown);
        b.AppendLine("Ошибок чтения с повторами    "+(t.Errors+t.RecheckErrors));
        b.AppendLine("Процент характеризует чтение в этом тесте. Остаточный ресурс и вероятность отказа неизвестны.");
        b.AppendLine(t.Mode+"    /    "+t.Finish+"    /    только чтение");
        b.AppendLine(t.Reason);
        b.AppendLine(t.Advice());
        if(t.Fatal!=null&&t.Fatal!=t.Advice())b.AppendLine(t.Fatal);
        b.AppendLine("\r\n01    ОБЪЁМ И СКОРОСТЬ");
        b.AppendLine("Прочитано    "+t.Coverage+" % диска    /    "+t.Done+" из "+d.Size+" байт");
        b.AppendLine("План    "+(t.Plan.Sparse?"участков — "+t.Plan.Zones:t.Plan.Partial?"диапазон":"весь диск")+"    /    "+t.Plan.Bytes+" байт");
        string auto=t.AutoReport;
        if(!String.IsNullOrEmpty(auto))b.AppendLine(auto);
        b.AppendLine("Запросов    "+t.Processed+" из "+t.Plan.Count+"     /     блок до "+(t.Plan.Unit/1024)+" КиБ");
        b.AppendLine("Прошивка    "+(String.IsNullOrEmpty(d.Firmware)?"—":d.Firmware)+"    /    физический сектор    "+(d.PhysicalSector>0?d.PhysicalSector+" байт":"—"));
        b.AppendLine("Ошибок чтения блоков    "+t.Errors+"    /    размер сектора    "+d.Sector+" байт");
        b.AppendLine("Активное время    "+Fmt.Time(t.Seconds)+"     /     средняя скорость прохода    "+(t.Done==0?"—":t.Rate.ToString("0.0")+" МБ/с"));
        b.AppendLine(t.Telemetry());
        if(t.CsvPath!=null)b.AppendLine("Карта CSV рядом с отчётом    "+Path.GetFileName(t.CsvPath));
        if(t.CsvFailure!=null)b.AppendLine("Сохранить карту CSV не удалось. "+t.CsvFailure);
        if(t.Ended.HasValue)b.AppendLine("Окончание    "+t.Ended.Value.ToString("dd.MM.yyyy   HH:mm:ss"));
        b.AppendLine("\r\n02    ВРЕМЯ ЧТЕНИЯ БЛОКОВ");
        long count=t.Hist.Sum();
        if(count>0){
            b.AppendLine("Среднее    "+(t.TotalMs/count).ToString("0.00")+" мс     /     максимум    "+t.MaxMs.ToString("0.00")+" мс");
            b.AppendLine("Самый медленный блок    "+t.Range(t.MaxPos,t.MaxLength));
            b.AppendLine("Время, мс          Блоки      Доля успешных");
            for(int i=0;i<t.Hist.Length;i++)b.AppendLine(Run.Bands[i].PadRight(13)+t.Hist[i].ToString().PadLeft(11)+(100.0*t.Hist[i]/count).ToString("0.00").PadLeft(13)+" %");
        }else b.AppendLine("Нет успешно прочитанных блоков.");
        b.AppendLine("\r\n03    УЧАСТКИ ДИСКА");
        b.AppendLine("Каждая строка охватывает 1/16 диска. Показаны только измеренные блоки.");
        b.AppendLine("Участок, %      Прочитано    МБ/с    Макс. мс    ≥150 мс    Ошибки");
        for(int i=0;i<t.Regions.Length;i++){
            Region r=t.Regions[i];
            string span=(i*6.25).ToString("0.##")+"–"+((i+1)*6.25).ToString("0.##");
            b.AppendLine(span.PadRight(14)+(r.Reads+r.Errors==0?"  —":Fmt.Size(r.Bytes).PadLeft(11)+" "+r.Rate.PadLeft(7)+" "+(r.Reads==0?"—":r.Max.ToString("0.0")).PadLeft(10)+r.Delays.ToString().PadLeft(10)+r.Errors.ToString().PadLeft(10)));
        }
        b.AppendLine("\r\n04    ПРОБЛЕМНЫЕ ЗАПРОСЫ");
        b.AppendLine("LBA — диапазон логических секторов запроса, границы включены.");
        if(t.Errors>0)b.AppendLine("Первые "+t.Issues.Count+" ошибок\r\n"+String.Join("\r\n",t.Issues));
        if(t.Delays.Count>0)b.AppendLine("Первые "+t.Delays.Count+" задержек от 150 мс\r\n"+String.Join("\r\n",t.Delays));
        if(t.Errors+t.Delays.Count==0)b.AppendLine(count>0?"В основном проходе нет ошибок блоков и задержек от 150 мс.":"Нет измерений.");
        b.AppendLine("\r\n05    SMART И СЧЁТЧИКИ WINDOWS");
        b.AppendLine(t.Comparison());
        b.AppendLine("Перед тестом    /    "+t.Health.Details());
        if(t.ControlReads&&t.Reading!=null&&t.Reading!=t.Health&&t.After==null)b.AppendLine("\r\nПоследний доступный замер    /    "+t.Reading.Details());
        if(t.After!=null)b.AppendLine("\r\nПосле теста    /    "+t.After.Details());
        b.AppendLine("\r\n06    КАК ПОНИМАТЬ ИТОГ");
        b.AppendLine("A — весь диск прочитан, тип накопителя известен, прогноз и ключевые показатели до и после без тревог. B — весь диск прочитан, данные SMART или тип накопителя требуют уточнения. C — выборка, вывод предварительный.");
        if(t.Latest.Ssd)b.AppendLine("SSD. Для A нужен известный износ и счётчик переназначений SATA либо сведения о резерве, ошибках и предупреждениях NVMe. Прежние ошибки носителя требуют проверки, рост или критическое предупреждение — высокий риск.");
        b.AppendLine("D — требуется перепроверка. Брак — отложить до выяснения причин сбоя. Это категории отбора, а не прогноз ресурса.");
        b.AppendLine("При сомнительной привязке SMART или неполном ответе smartctl критический счётчик сам по себе даёт D. Ошибки чтения всегда важнее счётчиков.");
        b.AppendLine("Доля без ошибок = объём блоков без сбоев во всех попытках / объём плана × 100 %. Повторы не увеличивают объём. Сбой исключает весь блок, число повреждённых секторов неизвестно.");
        b.AppendLine("Высокий риск при ошибке чтения, прогнозе отказа, износе от 100 %, ненулевом C5/C6 с известным назначением, росте 05 или неисправленных ошибок Windows. Источник сбоя может быть в подключении.");
        b.AppendLine("Ненулевой 05 или неисправленные ошибки Windows без установленного роста требуют перепроверки. Сверьте смысл ATA с документацией модели. При отсутствии SMART чтение оценивается отдельно.");
        b.AppendLine("Повторные задержки, скопление локальных отклонений и возможное снижение скорости SSD при нагреве требуют перепроверки.");
        b.AppendLine("Для последовательного чтения порог перепроверки — запрос от 500 мс или более 1 % запросов от 150 мс при числе таких запросов от четырёх. Исключение возможно только для задержек при совместном чтении после полной изолированной перепроверки.");
        b.AppendLine("Рост 05, C5, C6, C7 или числа ошибок носителя NVMe между проверками требует перепроверки. Рост C7 указывает на возможные проблемы соединения.");
        if(t.Paired)b.AppendLine("Режим двух дисков. Общий USB-канал может уменьшать скорость и увеличивать задержки.");
        b.AppendLine("Проверка не оценивает запись и не гарантирует дальнейшую исправность. Храните резервные копии.");
        if(!String.IsNullOrEmpty(t.TrendDetails)){
            b.AppendLine("\r\n07    ДИНАМИКА СОСТОЯНИЯ");
            b.AppendLine(t.TrendDetails);
        }
        b.AppendLine("Код проверки    "+t.ReportId);
        return b.ToString();
    }
    internal static string DirectoryPath(bool create){
#if TEST
        string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-history");
#else
        string root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(String.IsNullOrEmpty(root)||!String.Equals(Path.GetPathRoot(root),Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase))
            throw new IOException("Профиль находится вне системного тома.");
        string folder=Path.Combine(root,"DiskCheck","History");
#endif
        for(var dir=new DirectoryInfo(folder);dir!=null;dir=dir.Parent){
            if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Папка истории перенаправлена.");
        }
        if(create)Directory.CreateDirectory(folder);
        return folder;
    }
    public static void Save(Run run){
        run.PrepareTrends(Load);
        string name=run.Date.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".txt";
        var path=Path.Combine(DirectoryPath(true),name);
        if(run.Deep&&run.Processed>0){
            try{run.SaveCells(Path.ChangeExtension(path,".csv"));}catch(Exception ex){run.CsvFailure=ex.Message;}
        }
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,Encoding.UTF8))writer.Write(run.Report());
        run.SavedPath=path;
    }
    public static string[] Load(){
        string folder=DirectoryPath(false);
        if(!Directory.Exists(folder))return new string[0];
        var items=new List<string>();
        foreach(var file in new DirectoryInfo(folder).EnumerateFiles("*.txt").Where(f=>f.Length<131072&&(f.Attributes&FileAttributes.ReparsePoint)==0)
            .OrderByDescending(f=>f.Name).Take(200)){
            try{items.Add(File.ReadAllText(file.FullName));}catch(IOException){}
        }
        return items.ToArray();
    }
    public static void Summary(Form parent,Run run){
        using(var form=new SummaryForm(parent,run))form.ShowDialog(parent);
    }
    public static void Show(Form parent,string title,params string[] reports){
        using(var reader=new ReportReader(parent,title,reports))reader.ShowDialog(parent);
    }
}
