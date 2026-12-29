using System;
using System.Drawing;
using System.Drawing.Drawing2D;

static class Hardware {
    static readonly Lazy<Bitmap> Drive=new Lazy<Bitmap>(Render);
    public static void Draw(Graphics g,int x,int y,int width){
        var s=g.Save();g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(Drive.Value,x,y,width,width*176/236);g.Restore(s);
    }
    static void Disc(Graphics g,float x,float y,float r,Color color){
        using(var b=new SolidBrush(color))g.FillEllipse(b,x-r,y-r,2*r,2*r);
    }
    static void Rim(Graphics g,float x,float y,float r,Color c,float width){
        using(var p=new Pen(c,width))g.DrawEllipse(p,x-r,y-r,r*2,r*2);
    }
    static void Bolt(Graphics g,int x,int y){
        Disc(g,x,y,4,Theme.C("526885"));Disc(g,x,y-.7f,3.2f,Theme.C("D7E0ED"));
        using(var p=new Pen(Theme.C("5C6E8A"),1)){
            g.DrawLine(p,x-1.6f,y-2,x+1.6f,y+1);g.DrawLine(p,x-1.6f,y+1,x+1.6f,y-2);
        }
    }
    static Bitmap Render(){
        Bitmap image=new Bitmap(944,704);
        using(Graphics g=Graphics.FromImage(image)){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(4,4);
            g.TranslateTransform(118,81);g.ScaleTransform(1,.795f);g.RotateTransform(-20);
            for(int i=14;i>0;i--)Theme.Rect(g,Color.FromArgb(5,19,45,91),-93-i, -64+17-i,186+2*i,128+2*i,14+i);
            for(int i=12;i>0;i--)Theme.Rect(g,Theme.C(i==12?"122445":i==7?"53688A":i<3?"92A6BF":"253955"),-93,-65+i,186,130,13);
            for(int i=0;i<6;i++)Theme.Rect(g,Theme.C("0D1D32"),-50+5*i,68,3,7,1);
            Theme.Rect(g,Theme.C("07192B"),31,68,43,6,2);
            for(int i=0;i<10;i++)Theme.Fill(g,Theme.C("F1B95A"),35+i*3.7f,69,2,3);
            Theme.Rect(g,Theme.C("B4C3D7"),-93,-65,186,130,13,Theme.C("7992B3"));
            Theme.Rect(g,Theme.C("EDF3FA"),-91,-64,182,126,12,Color.White);
            Theme.Rect(g,Theme.C("526B90"),-86,-59,172,116,10);
            Theme.Rect(g,Theme.C("1E3553"),-84,-56,168,112,10);
            Theme.Rect(g,Theme.C("35537B"),19,-50,60,101,12);
            Theme.Rect(g,Theme.C("1D3D7E"),33,-46,42,37,8);
            for(int j=0;j<7;j++)Theme.Rect(g,Theme.C("FCBA55"),47,-42+j*4,24,1.8f,.8f);
            int cx=-23,cy=-1;
            Disc(g,cx,cy,62,Theme.C("102340"));Disc(g,cx,cy-1,60,Theme.C("96AACA"));Disc(g,cx,cy-3,59,Color.White);
            cy-=3;
            Color[] shades=new[]{"A3B5D3","F7FBFF","ADC1DF","879FCB","B4D3FE","FCFDFF","DCE6F3","91AAD2","D1E0F5","FFFFFF","D6E4FC","758DB2"}.SelectColor();
            g.SmoothingMode=SmoothingMode.None;
            using(var brush=new SolidBrush(Color.White))for(int i=0;i<720;i++){
                Color c=shades[i/60],d=shades[(i/60+1)%12];float a=(i%60)/60f;
                brush.Color=Color.FromArgb((int)(c.R+(d.R-c.R)*a),(int)(c.G+(d.G-c.G)*a),(int)(c.B+(d.B-c.B)*a));
                g.FillPie(brush,cx-58,cy-58,116,116,i/2f,1.3f);
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;
            for(int r=22;r<57;r+=2)Rim(g,cx,cy,r,Color.FromArgb(75,255,255,255),.35f);
            Rim(g,cx,cy,57.5f,Color.White,1);Rim(g,cx,cy,55,Color.FromArgb(100,77,123,195),.5f);
            Disc(g,cx,cy,21,Theme.C("647DAD"));Disc(g,cx,cy-1,20,Color.White);Disc(g,cx,cy-1,18,Theme.C("AEC2DA"));
            Disc(g,cx,cy-1,12,Theme.C("304569"));Disc(g,cx,cy-2,10,Theme.Blue);Rim(g,cx,cy-2,8,Theme.C("85AEFF"),.8f);
            for(int k=0;k<6;k++){double a=Math.PI*k/3;Disc(g,cx+(float)Math.Cos(a)*15f,cy-1+(float)Math.Sin(a)*15f,1.7f,Theme.C("395375"));}
            using(var p=new Pen(Theme.C("E59436"),4))g.DrawArc(p,40,-20,32,55,-70,153);
            var arm=new[]{new Point(55,10),new Point(64,28),new Point(51,41),new Point(4,14),new Point(-1,7)};
            using(var b=new SolidBrush(Color.FromArgb(108,11,36,81))){g.TranslateTransform(1,4);g.FillPolygon(b,arm);g.TranslateTransform(-1,-4);}
            using(var b=new LinearGradientBrush(new Point(18,9),new Point(12,27),Color.White,Theme.C("8CA3C3")))g.FillPolygon(b,arm);
            using(var p=new Pen(Color.White,1))g.DrawPolygon(p,arm);
            using(var p=new Pen(Theme.C("617798"),3))g.DrawLine(p,15,12,36,20);
            Disc(g,52,25,17,Theme.C("142A4B"));Disc(g,52,23,16,Color.White);Disc(g,52,23,13,Theme.C("9DB5D6"));
            Disc(g,52,23,9,Theme.C("3D5A80"));Bolt(g,52,23);
            Bolt(g,-82,-54);Bolt(g,-82,53);Bolt(g,82,-54);Bolt(g,82,53);
        }
        return image;
    }
    static Color[] SelectColor(this string[] names){return Array.ConvertAll(names,Theme.C);}
}
