using System;
using System.Text;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

static class PairInfo {
    public static Smart[] Read(Disk[] drives){
        if(drives.Length!=2||!Run.Distinct(drives[0],drives[1]))throw new InvalidOperationException("Выберите два разных диска.");
        var result=new Smart[2];
        for(int i=0;i<2;i++){
            try{using(var r=new Raw(drives[i]))result[i]=r.Query();}
            catch(Exception e){result[i]=new Smart{Source=e.Message,Conflict=true};}
        }
        var actual=Disk.List();
        if(drives.Any(d=>!actual.Any(x=>d.Same(x))))throw new InvalidOperationException("Состав дисков изменился. Обновите список.");
        return result;
    }
    public static string Describe(Disk[] disks,Smart[] snapshots){
        var b=new StringBuilder("DiskCheck "+Package.Current+"   /   SMART двух дисков    "+DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")+"\r\n");
        string duplicate=Dock.Duplicate(snapshots[0],snapshots[1]);
        bool verified=duplicate==null&&snapshots.All(s=>!String.IsNullOrEmpty(s.ToolSerial)&&!s.Conflict&&s.Available);
        b.AppendLine(duplicate!=null?"Возможен дубль SMART. "+duplicate+".":verified?"Получены два разных серийных номера. Объёмы и идентификаторы сверены.":"Независимость показаний не подтверждена. Проверьте каждый диск отдельно.");
        b.AppendLine("Только запрос SMART. Область данных не проверялась.\r\n");
        if(disks[0].BridgeId!=null&&disks[0].BridgeId==disks[1].BridgeId)
            b.AppendLine("Общий канал    "+disks[0].Connection+"\r\n");
        for(int i=0;i<2;i++){
            Smart s=snapshots[i];
            b.AppendLine(disks[i].ToString()+"    /    "+s.Kind+"    /    "+(s.Protocol??"протокол неизвестен"));
            b.AppendLine("S/N диска    "+(s.ToolSerial??"—")+"    /    № USB в Windows    "+disks[i].Serial);
            b.AppendLine(s.Status+"    /    "+s.Val(9," ч")+"    /    "+s.Val(194," °C")+(s.Ssd?"    /    износ "+s.WearText:""));
            if(s.Conflict)b.AppendLine("Источник SMART требует сверки. См. подробности ниже.");
            if(s.PastThreshold)b.AppendLine("Порог в прошлом    "+(s.PastAttribute??"атрибут не указан"));
            if(!s.Ssd)b.AppendLine("05    "+s.Val(5)+"     C5    "+s.Val(197)+"     C6    "+s.Val(198)+"     C7    "+s.Val(199));
            b.AppendLine();
        }
        for(int i=0;i<2;i++)b.AppendLine("\r\n"+disks[i].ToString()+"\r\n"+snapshots[i].Details()+"\r\n");
        return b.ToString();
    }
}
sealed partial class PairForm {
    readonly PairRate rates=new PairRate();
    readonly ActionButton smartPair,balance;
    bool inspecting;
    async void Inspect(){
        if(running||loading||closing||!CanStart(0)||!CanStart(1))return;
        Disk[] pair={Selected(0),Selected(1)};
        loading=inspecting=true;UpdateUi();
        try{
            var results=await Task.Run(()=>PairInfo.Read(pair));
            if(closed||IsDisposed)return;
            History.Show(this,"Сверка SMART двух дисков",PairInfo.Describe(pair,results));
        }catch(Exception e){if(!closed)MessageBox.Show(this,e.Message,"Сверка SMART");}
        finally{inspecting=loading=false;if(!closed)UpdateUi();}
    }
}
