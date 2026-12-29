using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

interface ISource : IDisposable,IReader { Smart Query(); }

sealed partial class Run {
    public static bool OtherInstances(Form parent){
#if !TEST
        try{
            using(var own=System.Diagnostics.Process.GetCurrentProcess()){
                foreach(var p in System.Diagnostics.Process.GetProcesses())using(p){
                    if(p.Id!=own.Id&&System.Text.RegularExpressions.Regex.IsMatch(p.ProcessName,@"^DiskCheck(?:[-. ][0-9.]+|\.App)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
                        return MessageBox.Show(parent,"Открыта ещё одна копия DiskCheck. Если она читает эти диски, скорости и задержки будут искажены. Дождитесь окончания той проверки и закройте старую копию.\r\n\r\nПродолжить сейчас?", "Другая копия DiskCheck",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
                    }
                }
            }
        }catch(Exception){}
#endif
        return true;
    }
    public readonly string ReportId=Guid.NewGuid().ToString("N");
    public bool Paired;
    public string SaveError;
    public string SavedPath;
    public Color Accent{
        get{
            switch(Grade){
                case Grade.Good:return Theme.Green;
                case Grade.Danger:return Theme.Red;
                case Grade.Sample:return Theme.Blue;
                default:return Theme.Amber;
            }
        }
    }
    public static bool Distinct(Disk a,Disk b){
        return a!=null&&b!=null&&a.Number!=b.Number&&!String.IsNullOrEmpty(a.Path)&&!String.IsNullOrEmpty(b.Path)&&
            !String.Equals(a.Path,b.Path,StringComparison.OrdinalIgnoreCase);
    }
    public static bool Confirm(Form parent,TestMode mode,params Disk[] drives){
        string message=String.Join("\r\n",Array.ConvertAll(drives,d=>d.ToString()+"    S/N "+d.Serial));
        if(mode==TestMode.Quick&&drives.Length==1)return true;
        message+="\r\n\r\n";
        if(mode==TestMode.Auto){
            message+="Сначала проверим SMART и участки по всему диску. При задержках прочитаем соседние блоки. "+
                "Если SMART неполный или обнаружены выраженные задержки, тест может продолжиться до полного чтения и занять несколько часов. "+
                "Если накопитель сообщил, что SMART выключен, выборка не расширяется. Диски до 4 ГиБ читаются целиком. Первая ошибка чтения остановит автотест.";
        }else message+=mode==TestMode.Full?"Чтение всего диска может занять несколько часов.":mode==TestMode.Extended?"Выборка от 15 % с перепроверкой задержек. Диски до 4 ГиБ читаются целиком.":"Будет прочитано до 1 ГиБ с каждого диска.";
        if(drives.Length==2)message+="\r\nДва диска будут проверяться одновременно и могут делить скорость USB.";
        message+="\r\n\r\nСохраните важные данные заранее. При щелчках и отключениях остановите проверку.\r\n\r\nНачать чтение?";
        return MessageBox.Show(parent,message,"DiskCheck   ·   Только чтение",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes;
    }
    Smart QuerySource(ISource device){
        if(Dock==null)return device.Query();
        lock(Dock.Probe){
            bool separate=Disk.UsbModel=="152D:2352"||Health.PortVerified;
            if(separate)Dock.Gate.EnterWriteLock();else Dock.Gate.EnterReadLock();
            try{return device.Query();}
            finally{if(separate)Dock.Gate.ExitWriteLock();else Dock.Gate.ExitReadLock();}
        }
    }
    public Task Start(Form owner){
        return Launch(()=>new Raw(Disk),()=> (bool)owner.Invoke(new Func<bool>(()=>!Cancelled&&MessageBox.Show(owner,
            Disk.ToString()+"\r\n\r\n"+(Health.OnlyPastHeat?"Ранее срабатывал температурный порог SMART BE. Сейчас "+Health.Val(194," °C")+". Проверьте охлаждение.":"Есть предупреждение о состоянии диска. "+KeyFinding+".")+"\r\nСначала сохраните важные данные.\r\n\r\nПродолжить чтение?",
            "Предупреждение SMART",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)));
    }
    public Task Launch(Func<ISource> open,Func<bool> confirm){
        return Task.Run(()=>{
            try{
                if(Cancelled)return;
                using(var device=open()){
                    if(Cancelled)return;
                    Health=QuerySource(device);
                    if(Dock!=null)Dock.Compare(this,Health,true);
                    if(Health.Risk&&(Kind!=TestMode.Auto||Health.OnlyPastHeat)&&!Cancelled&&!confirm()){Stop();return;}
                    Execute(device);
                    if(Complete&&!Cancelled&&Errors+RecheckErrors==0){
                        Finalizing=true;
                        if(Kind==TestMode.Auto&&pollAt==Processed&&RetryCount==0&&polled!=null)
                            After=polled;
                        else{
                            try{After=QuerySource(device);}catch(Exception){After=new Smart();}
                            if(ControlReads)Observe(After,false);
                            if(Dock!=null)Dock.Compare(this,After,false);
                        }
                    }
                }
            }catch(Exception e){Fatal=e.Message;}
            finally{
                if(Dock!=null)Dock.Detach(this);
                Ended=DateTime.Now;
                try{History.Save(this);}catch(Exception e){SaveError=e.Message;}
                Finalizing=false;
            }
        });
    }
}
