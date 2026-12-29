using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Text;
using System.Globalization;
using System.Windows.Forms;

sealed partial class Run {
    public readonly Region[] Cells=Enumerable.Range(0,512).Select(i=>new Region()).ToArray();
    public readonly bool[] Persistent=new bool[512];
    public string CsvPath,CsvFailure;
    public void AddCell(int cell,int length,double seconds,bool failed){
        var r=Cells[cell];
        if(failed){r.Errors++;return;}
        r.Bytes+=length;r.Seconds+=seconds;r.Reads++;
        r.Max=Math.Max(r.Max,seconds*1000);
        if(seconds>=.15)r.Delays++;
    }
    public long FirstBlock(int cell){
        return Plan.Count<512?((cell+1)*Plan.Count-1)/512:(cell*Plan.Count+511)/512;
    }
    public long LastBlock(int cell){return Math.Max(FirstBlock(cell),((cell+1)*Plan.Count-1)/512);}
    public int DetailLevel(int index){
        var r=Cells[index];
        if(r.Errors>0||Map[index]==4)return 8;
        if(Persistent[index])return 7;
        if(r.Reads==0)return 0;
        double v=r.Max;
        return v<10?1:v<25?2:v<50?3:v<150?4:v<500?5:6;
    }
    public string CellInfo(int i){
        var r=Cells[i];
        string label="Ячейка "+(i+1)+"   /   "+(Deep?SurfaceKey.Names[DetailLevel(i)]:new[]{"Ожидание","< 150 мс","150–499 мс","≥ 500 мс","Ошибка"}[Map[i]]);
        if(Plan.AddressMap){
            long first=(i*Plan.BlockCount+511)/512,limit=((i+1)*Plan.BlockCount+511)/512;
            label+="\r\nГраницы ячейки LBA "+(first*Plan.Unit/Disk.Sector)+"–"+(Math.Min(Plan.Size,limit*Plan.Unit)/Disk.Sector-1);
            label+="\r\nПроверено блоков "+(r.Reads+r.Errors)+" из "+(limit-first);
        }else{
            long first=FirstBlock(i),last=LastBlock(i);
            label+="\r\nЗапросы "+(first+1)+"–"+(last+1)+" из "+Plan.Count;
            if(!Plan.Sparse)label+="\r\nLBA "+Plan.At(first)/Disk.Sector+"–"+((Plan.At(last)+Plan.Length(last))/Disk.Sector-1);
        }
        if(r.Reads>0)label+="\r\n"+r.Rate+" МБ/с    /    Макс. "+r.Max.ToString("0.0")+" мс";
        if(r.Errors>0)label+="\r\nОшибок первого прохода   "+r.Errors;
        return label;
    }
    public void SaveCells(string path){
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,Encoding.UTF8)){
            writer.WriteLine("Ячейка;Начало LBA;Конец LBA включительно;Запросов по плану;Успешно;Прочитано байт;Скорость МБ/с;Макс. мс;От 150 мс;Ошибки первого прохода;Повторная задержка;Ошибка повтора");
            long prev=-1;
            var ru=CultureInfo.GetCultureInfo("ru-RU");
            for(int i=0;i<512;i++){
                var a=FirstBlock(i);var z=LastBlock(i);
                if(a==prev)continue;
                prev=a;
                var r=Cells[i];
                writer.WriteLine(String.Join(";",new object[]{i+1,Plan.At(a)/Disk.Sector,(Plan.At(z)+Plan.Length(z))/Disk.Sector-1,
                  z-a+1,r.Reads,r.Bytes,r.Reads>0?(r.Bytes/1e6/r.Seconds).ToString("0.00",ru):"",
                  r.Reads>0?r.Max.ToString("0.00",ru):"",r.Delays,r.Errors,Persistent[i]?1:0,Map[i]==4&&r.Errors==0?1:0}));
            }
        }
        CsvPath=path;
    }
}
static class SurfaceKey {
    public static readonly Color[] Colors={Theme.Tile,Theme.C("9ED6CC"),Theme.C("51BCA0"),Theme.C("14917B"),Theme.C("5488CB"),Theme.C("EAAF27"),Theme.C("EC763B"),Theme.C("8551CA"),Theme.C("D53950")};
    public static readonly string[] Names={"Ожидание","< 10 мс","10–25 мс","25–50 мс","50–150 мс","150–500 мс","≥ 500 мс","Повторная задержка","Ошибка чтения"};
    public static void Draw(Graphics g,int x,int y,int width){
        string[] labels={"<10","10–25","25–50","50–150","150–500","≥500 мс","Повтор","Ошибка"};
        int[] positions={0,65,136,208,295,390,483,577};
        for(int i=0;i<8;i++){
            int left=x+positions[i]*width/675;
            Theme.Rect(g,Colors[i+1],left,y+7,10,10,3);Theme.T(g,labels[i],13,Theme.Muted,left+15,y,89,24);
        }
    }
}
