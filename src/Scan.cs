using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Globalization;

interface IReader { void Read(long position,int length); }
enum TestMode { Quick, Extended, Full, Deep }

sealed class Plan {
    public const int Block=1048576;
    public readonly long Count,Bytes,Size;
    public readonly bool Sparse;
    public readonly int Unit;
    public readonly long Offset,Limit;
    public bool Partial {get{return Offset!=0||Limit!=Size;}}
    public readonly int Zones;
    readonly long Group;
    readonly long blocks;
    public Plan(long size,int sector,bool quick):this(size,sector,quick?TestMode.Quick:TestMode.Full){}
    public Plan(long size,int sector,TestMode mode,DeepOptions options=null){
        if(size<=0 || sector<512 || Block%sector!=0 || size%sector!=0) throw new ArgumentException("Некорректный размер диска или сектора.");
        Size=size;Unit=Block;Limit=size;
        if(mode==TestMode.Deep){
            var cfg=options??new DeepOptions();
            long last=cfg.End??(size/sector-1);
            if(cfg.Begin<0||last<cfg.Begin||last>=size/sector)throw new ArgumentException("Укажите LBA в пределах диска. Конечный сектор должен быть не меньше начального.");
            Unit=cfg.Unit;
            if(Unit%sector!=0)throw new ArgumentException("Размер блока не кратен размеру сектора.");
            Offset=cfg.Begin*sector;Limit=(last+1)*sector;
        }
        blocks=1+(Limit-Offset-1)/Unit;
        // Upper rounding includes the short final block. Small devices up to 4 GiB are read in full.
        bool detailed=mode==TestMode.Extended;
        Zones=detailed?(blocks<=4096?1024:(int)Math.Min(1024,blocks/32)):256;
        Group=detailed&&blocks>4096?(15*blocks+85+100L*Zones-1)/(100L*Zones):4;
        Sparse=(mode==TestMode.Quick||mode==TestMode.Extended) && blocks>Zones*Group;
        Count=Sparse?Zones*Group:blocks;
        Bytes=Limit-Offset-(blocks-Count)*Unit;
    }
    public long At(long i) {
        if(i<0||i>=Count)throw new ArgumentOutOfRangeException();
        return Offset+Unit*(Sparse? (i/Group)*(blocks-Group)/(Zones-1)+i%Group : i);
    }
    public bool Transition(long i){return Sparse&&i%Group==0;}
    public int Length(long i){return (int)Math.Min(Unit,Limit-At(i));}
}
static class Fmt {
    public static string Cover(long read,long size){
        if(read==size)return "100";
        if(read==0)return "0";
        decimal pct=100m*read/size;
        return pct<.0001m?"<0,0001":pct>99.9999m?">99,9999":pct.ToString("0.####");
    }
    public static string Size(long bytes){
        if(bytes<1000)return bytes+" Б";
        if(bytes<1000000)return (bytes/1e3).ToString("0.##")+" КБ";
        if(bytes>=1000000000000L)return (bytes/1e12).ToString("0.##")+" ТБ";
        if(bytes>=1000000000L)return (bytes/1e9).ToString("0.##")+" ГБ";
        return (bytes/1e6).ToString("0.##")+" МБ";
    }
    public static string Time(double s){
        if(s<0||s>315360000||Double.IsInfinity(s))return "—";
        TimeSpan t=TimeSpan.FromSeconds(s);
        return (int)t.TotalHours+t.ToString(@"\:mm\:ss");
    }
}
sealed partial class Run {
    public readonly Disk Disk;
    public readonly Plan Plan;
    public readonly TestMode Kind;
    public readonly DateTime Date=DateTime.Now;
    public readonly Stopwatch Clock=new Stopwatch();
    public readonly byte[] Map=new byte[512];
    public readonly double[] Speed=new double[128];
    readonly double[] elapsed=new double[128];
    readonly long[] volume=new long[128];
    public readonly List<string> Issues=new List<string>();
    public volatile bool Paused,Cancelled,Complete;
    public volatile string Fatal;
    public long Done,Processed,Errors,Slow,VerySlow;
    public int Last=-1;
    public bool Finished;
    public volatile Smart Health;
    public Run(Disk d,bool quick):this(d,quick?TestMode.Quick:TestMode.Full){}
    public Run(Disk d,TestMode mode,DeepOptions settings=null) {
        Disk=d;Kind=mode;Config=settings??new DeepOptions();
        Plan=new Plan(d.Size,d.Sector,mode,Config); Health=new Smart();
    }
    public void Pause(bool pause){Paused=pause;}
    public void Stop(){Cancelled=true;Paused=false;}
#if TEST
    public double MockSeconds;
#endif
    public double Seconds{get{
#if TEST
        if(MockSeconds>0)return MockSeconds;
#endif
        return Clock.Elapsed.TotalSeconds;
    }}
    public string Remaining{get{return Progress<.002?"—":Fmt.Time(Seconds*(1-Progress)/Progress);}}
    public double Rate {get{return Done/1e6/Math.Max(.001,MainSeconds>0?MainSeconds:Seconds);}}
    public double Progress {get{return (double)Processed/Plan.Count;}}
    public string Mode {get{return Kind==TestMode.Quick?"Быстрый тест":Kind==TestMode.Extended?"Подробный тест":Deep?"Глубокий тест":"Полный тест";}}
    public string Verdict(){
        if(Errors+RecheckErrors>0)return "Ошибки чтения";
        if(Risk)return "Предупреждение SMART";
        if(Fatal!=null)return "Тест прерван";
        if(!Complete)return Cancelled?"Тест остановлен":"Проверка не завершена";
        if(Grade==Grade.Check)return "Нужна перепроверка";
        if(Plan.Partial)return "Диапазон прочитан";
        if(Plan.Sparse)return "Выборка без ошибок";
        return "Весь диск прочитан";
    }
    public string Advice(){
        if(Errors+RecheckErrors>0)return "Не доверяйте диску данные. Проверьте питание и кабель. Сохраните ценные данные до новых тестов.";
        if(Grade==Grade.Danger)return "Не используйте для важных данных. Сохраните файлы и проверьте предупреждения SMART для этой модели.";
        if(ControlReads&&PeakTemp>=Config.TempLimit)return "Температура достигла заданного предела. Дайте диску остыть и проверьте охлаждение.";
        if(Fatal!=null)return Fatal;
        if(DuplicateSmart!=null)return "Счётчики двух дисков совпадают. Сверьте SMART при отдельном подключении. До проверки не доверяйте важные данные.";
        if(SourceConflict)return "Данные SMART расходятся. Сверьте модель, серийный номер и показатели при отдельном подключении.";
        if(EvidenceSamples.Any(s=>s.OnlyPastHeat)&&!EvidenceSamples.Any(s=>s.ActiveRisk))return "Ранее сработал температурный порог SMART BE. Проверьте охлаждение и следите за температурой при полном чтении.";
        if(Risk)return "Есть предупреждения SMART. Сверьте их с документацией модели и сравните с предыдущим замером.";
        if(!Complete)return "Проверка неполная. Судить обо всём диске пока нельзя.";
        if(Confirmed>0)return "Повторные задержки на тех же адресах. Сохраните данные, проверьте соединение и сравните с одиночным проходом.";
        if(CounterAlert)return "За время проверки выросли счётчики ошибок. Сверьте изменения SMART в отчёте.";
        if(LinkErrors)return "Увеличился счётчик C7. Проверьте соединение и повторите тест с другим кабелем.";
        if(Grade==Grade.Check)return "Повторите полный тест без другой нагрузки. На задержки влияют порт и кабель.";
        if(Plan.Partial)return "Проверен только выбранный диапазон. Для оценки диска прочитайте весь объём.";
        if(Plan.Sparse)return "Прочитана только выборка. Для отбора диска запустите полный тест.";
        if(Grade==Grade.Limited)return "Всё прочитано. Данных SMART мало. Используйте только для файлов, у которых есть копия.";
        return "Ошибок чтения не выявлено. Для важных файлов храните ещё одну копию. Запись не проверялась.";
    }
    public void Execute(IReader reader){
        int consecutive=0;
        if(ControlReads&&!Observe(Health))return;
        if(Dock!=null)Dock.BeginRead(this);
        Clock.Start();
        try{
            for(long i=0;i<Plan.Count;i++){
                if(!ContinueReading(reader))return;
                long pos=Plan.At(i);int length=Plan.Length(i);
                if(Dock!=null){
                    Dock.Pace(this,length);
                    if(Cancelled)return;
                    if(Paused){i--;continue;}
                }
                int mark=Dock==null?0:Dock.Enter();
                bool shared=false;
                long endTime;
                long start=Stopwatch.GetTimestamp();
                int error=0;
                try{if(Cancelled)return;reader.Read(pos,length);}
                catch(Win32Exception ex){
                    error=ex.NativeErrorCode;
                    if(error!=23&&error!=1117&&error!=27&&error!=30){
                        Fatal="Чтение прервано на LBA "+(pos/Disk.Sector)+" · "+ex.Message+" ("+error+")";return;
                    }
                }
                finally{
                    endTime=Stopwatch.GetTimestamp();
                    if(Dock!=null)shared=Dock.Leave(mark);
                }
                double sec=Math.Max(0.000001,(endTime-start)/(double)Stopwatch.Frequency);
                lock(this){
                    Measure(pos,length,sec,error,i,shared);
                    int cell=(int)(i*Map.Length/Plan.Count);
                    int graph=(int)(i*Speed.Length/Plan.Count);
                    byte level=(byte)(error!=0?4:sec>=.5?3:sec>=.15?2:1);
                    int end=Math.Max(cell+1,(int)((i+1)*Map.Length/Plan.Count));
                    for(int j=cell;j<end;j++){
                        Map[j]=Math.Max(Map[j],level);
                        AddCell(j,length,sec,error!=0);
                    }
                    Last=cell;
                    if(error!=0){
                        Errors++;consecutive++;
                        if(Issues.Count<100)Issues.Add(Range(pos,length)+"    ·    байт "+pos+"    ·    код Windows "+error);
                    }else{
                        consecutive=0;Done+=length;
                        if(level==3)VerySlow++;else if(level==2)Slow++;
                        volume[graph]+=length;elapsed[graph]+=sec;
                        Speed[graph]=volume[graph]/1e6/elapsed[graph];
                    }
                    Processed=i+1;
                    if(consecutive>=3){Fatal="Три ошибки подряд. Проверка прекращена для защиты носителя.";return;}
                }
            }
            MainSeconds=Clock.Elapsed.TotalSeconds;
            if(Dock!=null)Dock.EndRead(this);
            if(ControlReads&&!Revisit(reader))return;
            Complete=!Cancelled;
        }catch(Exception e){Fatal=e.Message;}
        finally{Clock.Stop();Paused=false;Rechecking=false;if(Dock!=null&&MainSeconds==0)Dock.EndRead(this);}
    }
}
