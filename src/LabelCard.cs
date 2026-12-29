using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Text.RegularExpressions;

// A saved report is a snapshot. Never ask a possibly replaced USB device for label data.
public sealed class LabelCard {
    public string Id,Tag,Category,Stable;
    public string Model,Capacity,Number,Serial,Date,Test,State,Finding,Cover,Percent,Errors,Finish;
    public bool Warning,Good;
    public static LabelCard Parse(string report){
        if(String.IsNullOrEmpty(report)||!report.StartsWith("DiskCheck "))return null;
        string[] lines=report.Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries);
        if(lines.Length<5||!lines[2].StartsWith("Серийный номер"))return null;
        var drive=Regex.Match(lines[1],@"^(.*?)\s+·\s+([^·]+?)\s+·\s+(Диск \d+)\s+/\s+USB$");
        var mode=Regex.Match(report,@"(?m)^(Быстрый|Подробный|Полный|Глубокий|Автоматический) тест +/ +([^/\r\n]+) +/");
        var stamp=Regex.Match(lines[0],@"(\d\d[./]\d\d[./]\d{4}) +(\d\d:\d\d)");
        var grade=lines.FirstOrDefault(x=>x.StartsWith("ИТОГ"));
        if(!drive.Success||!mode.Success||!stamp.Success||grade==null)return null;
        var c=new LabelCard();
        var code=lines.FirstOrDefault(x=>x.StartsWith("Код проверки    "));
        c.Id=code??String.Join("|",lines.Take(3))+"|"+mode.Value;
        c.Model=drive.Groups[1].Value.Trim();c.Capacity=drive.Groups[2].Value.Trim();c.Number=drive.Groups[3].Value;
        c.Date=stamp.Groups[1].Value+"  "+stamp.Groups[2].Value;
        c.Serial=lines[2].Substring("Серийный номер".Length).Trim();
        if(c.Serial.Length==0||c.Serial=="не передан")c.Serial="не указан";
        c.Test=mode.Groups[1].Value=="Автоматический"?"Авто":mode.Groups[1].Value;c.Finish=mode.Groups[2].Value.Trim();
        string media=Archive.Field(report,"Накопитель");
        if(media.StartsWith("SSD"))c.Model=media+" · "+c.Model;
        c.State=grade.Substring(4).Trim(' ','·').Split('·')[0].Trim();
        c.Percent=Archive.Display(report);
        c.Category=Archive.Field(report,"Категория");c.Stable=Archive.Field(report,"Стабильно");
        var coverage=Regex.Match(report,@"(?m)^Прочитано +([<>\d.,]+ %) диска");
        c.Cover=coverage.Success?coverage.Groups[1].Value:"—";
        var first=Regex.Match(report,@"(?m)^Ошибок чтения блоков +(\d+)");
        var retry=Regex.Match(report,@"ошибок повтора +(\d+)");
        long errors,extra;
        c.Errors=Int64.TryParse(first.Groups[1].Value,out errors)?(errors+(Int64.TryParse(retry.Groups[1].Value,out extra)?extra:0)).ToString():"—";
        var total=Regex.Match(report,@"(?m)^Ошибок чтения с повторами +(\d+)");
        if(total.Success)c.Errors=total.Groups[1].Value;
        string basis=lines.FirstOrDefault(x=>x.StartsWith("Основание    "));
        c.Finding=basis==null?(grade.Contains("SMART ограничен")?"SMART ограничен":"Архивная проверка"):basis.Substring("Основание    ".Length);
        if(c.Finding.StartsWith("Прочитано "))c.Finding="Нужен полный проход";
        if(c.Finding=="Весь диск и прогноз SMART")c.Finding="SMART без предупреждений";
        if(media.StartsWith("SSD"))c.Finding+=" · Износ "+Archive.Field(report,"Износ SSD");
        if(c.Finish!="Завершён"&&c.Finding!=c.Finish)c.Finding=c.Finish+" / "+c.Finding;
        c.Warning=c.State=="Высокий риск"||c.State=="Нужна перепроверка";
        c.Good=c.State=="Чтение в норме"&&Archive.Rank(report)==4;
        return c;
    }
    static void Text(Graphics g,string txt,float size,float x,float y,float width,float height,bool bold=false,bool right=false,bool keepEnd=false){
        if(String.IsNullOrEmpty(txt))return;
        using(var style=new StringFormat(StringFormat.GenericTypographic)){
            style.FormatFlags=StringFormatFlags.NoWrap;
            style.Alignment=right?StringAlignment.Far:StringAlignment.Near;style.LineAlignment=StringAlignment.Center;
            style.Trimming=StringTrimming.EllipsisCharacter;
            for(float points=size;;points-=1){
                using(var font=new Font("Segoe UI",points,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)){
                    if(g.MeasureString(txt,font,5000,style).Width>width-3){
                        if(points>23)continue;
                        if(keepEnd){
                            string suffix=txt.Substring(Math.Max(0,txt.Length-12));
                            string head=txt.Substring(0,Math.Max(0,txt.Length-suffix.Length));
                            while(head.Length>0&&g.MeasureString(head+"…"+suffix,font,5000,style).Width>width-3)head=head.Substring(0,head.Length-1);
                            txt=head+"…"+suffix;
                        }
                    }
                    g.DrawString(txt,font,Brushes.Black,new RectangleF(x,y,width,height),style);return;
                }
            }
        }
    }
    // A single high-resolution master is shared by preview, PDF and printer.
    public Bitmap Render(int mmWidth,int mmHeight,string tag,bool frame){
        var bitmap=new Bitmap(mmWidth*16,mmHeight*16,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(bitmap)){
            g.Clear(Color.White);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(bitmap.Width/700f,bitmap.Height/450f);
            using(var fine=new Pen(Color.Black,1.8f))
            using(var thick=new Pen(Color.Black,4){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
                if(frame)g.DrawRectangle(fine,1,1,698,448);
                if(Warning){
                    g.DrawPolygon(thick,new[]{new Point(24,60),new Point(44,23),new Point(64,60)});
                    g.DrawLine(thick,44,36,44,46);g.FillEllipse(Brushes.Black,41,50,6,6);
                }else{
                    g.DrawEllipse(thick,25,23,37,37);
                    if(Good)g.DrawLines(thick,new[]{new Point(33,41),new Point(41,49),new Point(54,34)});
                    else{g.DrawLine(thick,44,39,44,50);g.FillEllipse(Brushes.Black,41,30,6,6);}
                }
                Text(g,(String.IsNullOrEmpty(Category)||Category=="—"?"":Category+" / ")+State.ToUpperInvariant(),35,78,11,441,60,true);
                Text(g,Capacity,36,522,11,156,60,true,true);
                g.DrawLine(thick,23,80,677,80);
                Text(g,Model,36,22,87,525,52,true,false,true);
                Text(g,Number,27,550,87,128,52,false,true);
                Text(g,"S/N  "+Serial,30,23,134,654,46,true,false,true);
                g.DrawLine(fine,23,188,677,188);
                Text(g,"Прочитано",26,22,193,204,41);
                Text(g,String.IsNullOrEmpty(Stable)?"Без ошибок":"Стабильно",26,253,193,232,41);
                Text(g,"Сбои",26,525,193,154,41,false,true);
                Text(g,Cover,37,22,231,207,54,true);
                Text(g,String.IsNullOrEmpty(Stable)?Percent:Stable,37,253,231,233,54,true);
                Text(g,Errors,37,504,231,175,54,true,true);
                g.DrawLine(fine,23,294,677,294);
                Text(g,Finding,29,22,300,656,45,true);
                Text(g,Test+" тест",27,22,344,312,43);
                Text(g,Date,27,335,344,343,43,false,true);
                Text(g,"DiskCheck",24,22,391,151,41,true);
                if(String.IsNullOrWhiteSpace(tag))g.DrawLine(fine,185,421,676,421);
                else Text(g,tag.Trim(),28,184,389,494,46,true,true,true);
            }
        }
        return bitmap;
    }
}
