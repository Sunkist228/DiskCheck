using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

sealed class LabelSheet:IDisposable {
    public readonly Bitmap[] Cards;
    public readonly int Width,Height;
    public readonly bool Separate;
    readonly LabelCard[] items;
    readonly string[] tags;
    readonly int offset;
    public bool Batch{get{return offset>=0;}}
    public static int Capacity(bool compact){return compact?21:18;}
    int PerPage{get{return Capacity(Width==58);}}
    int Page(int i){return Batch?(offset+i)/PerPage:Separate?i:0;}
    public int Pages{get{return Page(Cards.Length-1)+1;}}
    public LabelSheet(LabelCard[] items,string[] tags,bool small,bool separate,int first=-1){
        this.items=items;this.tags=tags;offset=first;
        if(items.Length<1||(!Batch&&items.Length>2)||first>=Capacity(small)||items.Length!=tags.Length)throw new ArgumentException();
        Width=small?58:Batch?65:70;Height=small?40:45;Separate=separate;
        Cards=new Bitmap[items.Length];
        if(!Batch)for(int i=0;i<items.Length;i++)Cards[i]=items[i].Render(Width,Height,tags[i],!Separate);
    }
    public void Dispose(){foreach(var image in Cards)if(image!=null)image.Dispose();}
    public RectangleF Slot(int i){
        if(Batch||(!Separate&&Width==58)){
            int index=(i+Math.Max(0,offset))%PerPage;
            return new RectangleF((210-Width*3)/2f+(index%3)*Width,(297-Height*(PerPage/3))/2f+(index/3)*Height,Width,Height);
        }
        return new RectangleF(Separate?0:12+i*(Width+5),Separate?0:12,Width,Height);
    }
    public bool Fits(float pageW,float pageH,RectangleF area){
        if(Separate&& (Math.Abs(pageW-Width)>1||Math.Abs(pageH-Height)>1))return false;
        for(int i=0;i<Cards.Length;i++){
            var rect=Slot(i);
            if(Separate)rect.Inflate(-1.5f,-1.5f);
            if(!area.Contains(rect))return false;
        }
        return true;
    }
    public void DrawPage(Graphics g,int page,float fromX,float fromY){
        for(int i=0;i<Cards.Length;i++){
            if(Page(i)!=page)continue;
            var target=Slot(i);target.Offset(-fromX,-fromY);
            if(Batch){using(var card=items[i].Render(Width,Height,tags[i],true))g.DrawImage(card,target);}
            else g.DrawImage(Cards[i],target);
        }
    }
    public bool Print(Form parent){
        using(var doc=new PrintDocument())
        using(var dlg=new PrintDialog()){
            doc.DocumentName="DiskCheck - "+Cards.Length+" шт.";
            dlg.UseEXDialog=true;dlg.Document=doc;dlg.AllowSomePages=false;dlg.AllowSelection=false;dlg.AllowPrintToFile=false;
            if(dlg.ShowDialog(parent)!=DialogResult.OK)return false;
            var p=doc.DefaultPageSettings;
            RectangleF a=p.PrintableArea;
            const float inch=.254f;
            if(!Fits(p.Bounds.Width*inch,p.Bounds.Height*inch,new RectangleF(a.X*inch,a.Y*inch,a.Width*inch,a.Height*inch)))
                throw new InvalidOperationException(Separate?"Проверьте размер и ориентацию этикетки в свойствах принтера. Можно сохранить PDF или выбрать лист A4.":"Ярлыки не помещаются в область печати. Выберите бумагу A4.");
            if(doc.PrinterSettings.CanDuplex)doc.PrinterSettings.Duplex=Duplex.Simplex;
            int page=0;
            doc.PrintPage+=delegate(object o,PrintPageEventArgs e){
                e.Graphics.PageUnit=GraphicsUnit.Millimeter;
                DrawPage(e.Graphics,page,e.PageSettings.PrintableArea.X*inch,e.PageSettings.PrintableArea.Y*inch);
                e.HasMorePages=++page<Pages;
            };
            doc.Print();
            return page==Pages;
        }
    }

    // Reuse lossless PNG scanlines. The PDF contains only the visible labels, no raw report or drive data.
    static byte[] Scanlines(Bitmap card){
        using(var png=new MemoryStream())
        using(var data=new MemoryStream()){
            card.Save(png,ImageFormat.Png);
            byte[] buf=png.ToArray();
            if(buf[24]!=8||buf[25]!=2||buf[28]!=0)throw new IOException("Ожидалось изображение RGB.");
            for(int pos=8;pos+12<=buf.Length;){
                int n=(buf[pos]<<24)|(buf[pos+1]<<16)|(buf[pos+2]<<8)|buf[pos+3];
                if(n<0||n>buf.Length-pos-12)throw new IOException("Не удалось прочитать изображение.");
                if(Encoding.ASCII.GetString(buf,pos+4,4)=="IDAT")data.Write(buf,pos+8,n);
                pos+=12+n;
            }
            if(data.Length==0)throw new IOException("Изображение пустое.");
            return data.ToArray();
        }
    }
    static string Pt(float mm){return (mm*72.0/25.4).ToString("0.####",CultureInfo.InvariantCulture);}
    public byte[] Pdf(){
        using(var file=new MemoryStream()){
            var offsets=new List<long>();
            Action<string> write=s=>{var b=Encoding.ASCII.GetBytes(s);file.Write(b,0,b.Length);};
            Action start=()=>{offsets.Add(file.Position);write(offsets.Count+" 0 obj\n");};
            write("%PDF-1.4\n");
            start();write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            start();write("<< /Type /Pages /Count "+Pages+" /Kids [3 0 R "+(Pages==2?"5 0 R":"")+"] >>\nendobj\n");
            int imageBase=3+2*Pages;
            int w=Separate?Width:210,h=Separate?Height:297;
            for(int page=0;page<Pages;page++){
                string refs="",content="";
                for(int i=0;i<Cards.Length;i++){
                    if(Page(i)!=page)continue;
                    var r=Slot(i);
                    refs+="/L"+i+" "+(imageBase+i)+" 0 R ";
                    content+="q "+Pt(r.Width)+" 0 0 "+Pt(r.Height)+" "+Pt(r.X)+" "+Pt(h-r.Bottom)+" cm /L"+i+" Do Q\n";
                }
                start();write("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 "+Pt(w)+" "+Pt(h)+"] /Resources << /XObject << "+refs+">> >> /Contents "+(4+page*2)+" 0 R >>\nendobj\n");
                start();write("<< /Length "+content.Length+" >>\nstream\n"+content+"endstream\nendobj\n");
            }
            for(int i=0;i<Cards.Length;i++){
                using(var generated=Batch?items[i].Render(Width,Height,tags[i],true):null){
                Bitmap card=generated??Cards[i];
                byte[] data=Scanlines(card);
                start();write("<< /Type /XObject /Subtype /Image /Width "+card.Width+" /Height "+card.Height+
                    " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /Columns "+card.Width+
                    " /BitsPerComponent 8 >> /Length "+data.Length+" >>\nstream\n");
                file.Write(data,0,data.Length);write("\nendstream\nendobj\n");
            }
            }
            long xref=file.Position;
            write("xref\n0 "+(offsets.Count+1)+"\n0000000000 65535 f \n");
            foreach(long off in offsets)write(off.ToString("D10",CultureInfo.InvariantCulture)+" 00000 n \n");
            write("trailer\n<< /Size "+(offsets.Count+1)+" /Root 1 0 R >>\nstartxref\n"+xref+"\n%%EOF\n");
            return file.ToArray();
        }
    }
}
