using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Linq;

sealed class SmoothPanel:Panel {
    public SmoothPanel(){ DoubleBuffered=true; }
}
static class Theme {
    public static Color C(string s){return ColorTranslator.FromHtml("#"+s);}
    public static readonly Color Bg=C("F3F6FB"),Panel=Color.White,Line=C("DBE3EF"),Ink=C("162340"),Muted=C("536680"),
        Blue=C("2855D9"),Tint=C("E9F0FF"),Green=C("08785D"),Red=C("C12D42"),Amber=C("996004"),
        GoodBg=C("E5F7F1"),WarnBg=C("FFF3D6"),BadBg=C("FFECEF"),Soft=C("F7F9FD"),Tile=C("E3E9F2");
    public static readonly Color[] Levels={Tile,C("26A889"),C("EAAF27"),C("EC763B"),C("D53950")};
    public static Color Pale(Color accent){return accent==Red?BadBg:accent==Green?GoodBg:accent==Amber?WarnBg:Tint;}
    public static void Begin(Graphics g,float z){
        g.ScaleTransform(z,z);g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    }
    public static void Fill(Graphics g,Color c,float x,float y,float w,float h){
        using(var b=new SolidBrush(c))g.FillRectangle(b,x,y,w,h);
    }
    public static void Rect(Graphics g,Color c,float x,float y,float w,float h,float r,Color? border=null){
        if(w<=0||h<=0)return;r=Math.Min(r,Math.Min(w,h)/2);
        using(var path=new GraphicsPath()){
            float a=r*2;path.AddArc(x,y,a,a,180,90);path.AddArc(x+w-a,y,a,a,270,90);
            path.AddArc(x+w-a,y+h-a,a,a,0,90);path.AddArc(x,y+h-a,a,a,90,90);path.CloseFigure();
            using(var b=new SolidBrush(c))g.FillPath(b,path);
            if(border.HasValue)using(var pen=new Pen(border.Value))g.DrawPath(pen,path);
        }
    }
    public static void Card(Graphics g,int x,int y,int w,int h){
        Rect(g,C("E8EDF5"),x,y+2,w,h,15);Rect(g,Panel,x,y,w,h,15,Line);
    }
    public static void T(Graphics g,string txt,float size,Color c,float x,float y,float w,float h,bool bold=false,StringAlignment align=StringAlignment.Near){
        if(String.IsNullOrEmpty(txt))return;
        using(var font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(c))
        using(var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=align,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})
            g.DrawString(txt,font,brush,new RectangleF(x-1,y,w,h),fmt);
    }
    public static void Right(Graphics g,string text,float size,Color color,int x,int y,int w,int h,bool bold=true){
        T(g,text,size,color,x,y,w,h,bold,StringAlignment.Far);
    }
    public static void Rule(Graphics g,int x,int y,int x2,int y2){using(var p=new Pen(Line))g.DrawLine(p,x,y,x2,y2);}
    public static void Mark(Graphics g,string name,Color c,float x,float y,float size=20){
        if(String.IsNullOrEmpty(name))return;
        var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24f,size/24f);
        using(var p=new Pen(c,1.9f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
        using(var b=new SolidBrush(c)){
            Action<int[]> line=z=>{Point[] pts=new Point[z.Length/2];for(int i=0;i<pts.Length;i++)pts[i]=new Point(z[i*2],z[i*2+1]);g.DrawLines(p,pts);};
            switch(name){
            case "print":line(new[]{6,8,6,3,18,3,18,8});line(new[]{6,17,2,17,2,8,22,8,22,17,18,17});line(new[]{6,14,18,14,18,22,6,22,6,14});g.DrawLine(p,17,11,18,11);break;
            case "play":g.FillPolygon(b,new[]{new Point(6,3),new Point(21,12),new Point(6,21)});break;
            case "pause":Rect(g,c,5,4,5,16,1);Rect(g,c,14,4,5,16,1);break;
            case "stop":Rect(g,c,4,4,16,16,3);break;
            case "disk":g.DrawEllipse(p,2,2,20,20);g.DrawEllipse(p,9,9,6,6);g.DrawArc(p,5,5,14,14,200,65);break;
            case "dual":foreach(int i in new[]{3,14}){Rect(g,Color.Transparent,i,4,8,16,2,c);g.DrawLine(p,i+3,16,i+5,16);g.DrawEllipse(p,i+2,7,4,4);}break;
            case "time":g.DrawEllipse(p,2,2,20,20);line(new[]{12,6,12,12,16,14});break;
            case "history":g.DrawArc(p,3,3,18,18,208,300);line(new[]{2,3,2,9,8,9});line(new[]{12,7,12,12,15,14});break;
            case "refresh":g.DrawArc(p,3,3,18,18,16,130);g.DrawArc(p,3,3,18,18,196,130);line(new[]{15,8,21,8,21,2});line(new[]{3,16,3,22});g.DrawLine(p,3,16,9,16);break;
            case "shield":line(new[]{12,2,21,6,20,14,17,19,12,22,7,19,4,14,3,6,12,2});line(new[]{8,12,11,15,16,9});break;
            case "temp":g.DrawArc(p,7,12,10,10,-55,290);g.DrawArc(p,9,2,6,6,180,180);g.DrawLine(p,9,5,9,13);g.DrawLine(p,15,5,15,13);g.DrawLine(p,12,10,12,17);g.FillEllipse(b,10,15,4,4);break;
            case "pulse":line(new[]{1,12,6,12,10,4,14,20,18,12,23,12});break;
            case "down":line(new[]{6,9,12,15,18,9});break;
            case "quick":line(new[]{14,2,4,14,11,14,10,22,20,10,13,10,14,2});break;
            case "detail":g.DrawEllipse(p,3,3,14,14);g.DrawLine(p,15,15,21,21);g.DrawLine(p,7,10,13,10);g.DrawLine(p,10,7,10,13);break;
            case "grid":for(int i=0;i<4;i++)Rect(g,Color.Transparent,3+i%2*11,3+i/2*11,7,7,1.5f,c);break;
            case "report":line(new[]{5,2,15,2,20,7,20,22,5,22,5,2});line(new[]{14,3,14,8,19,8});g.DrawLine(p,9,12,16,12);g.DrawLine(p,9,16,14,16);break;
            case "folder":line(new[]{2,5,9,5,12,8,22,8,22,20,2,20,2,5});g.DrawLine(p,2,11,21,11);break;
            case "copy":Rect(g,Color.Transparent,8,8,13,13,2,c);line(new[]{4,16,3,16,3,3,16,3,16,4});break;
            case "check":line(new[]{4,12,10,18,21,6});break;
            case "warn":g.DrawEllipse(p,2,2,20,20);g.DrawLine(p,12,7,12,13);g.FillEllipse(b,10.6f,15.5f,2.8f,2.8f);break;
            case "chart":line(new[]{2,16,7,10,12,14,21,5});line(new[]{15,5,21,5,21,11});break;
            case "swap":line(new[]{3,8,20,8,15,3});line(new[]{21,16,4,16,9,21});break;
            case "back":line(new[]{11,5,4,12,11,19});g.DrawLine(p,5,12,21,12);break;
            }
        }
        g.Restore(state);
    }
    public static void Logo(Graphics g,int x,int y){
        Rect(g,Blue,x,y,36,36,10);
        using(var p=new Pen(Color.White,2.5f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
            g.DrawArc(p,x+7,y+7,22,22,99,240);g.DrawEllipse(p,x+15,y+15,6,6);
            g.DrawLines(p,new[]{new Point(x+20,y+26),new Point(x+23,y+29),new Point(x+30,y+21)});
        }
        T(g,"DiskCheck",23,Ink,x+46,y-2,130,38,true);
    }
    public static void Meter(Graphics g,int x,int y,int w,double value,Color color){
        Rect(g,Tile,x,y,w,6,3);if(value>0)Rect(g,color,x,y,(float)(w*Math.Min(1,value)),6,3);
    }
    public static void Map(Graphics g,Run run,int x,int y,int width,int height,int cols){
        int rows=512/cols;float z;using(var matrix=g.Transform)z=matrix.Elements[0];var state=g.Save();
        g.ResetTransform();g.SmoothingMode=SmoothingMode.None;g.PixelOffsetMode=PixelOffsetMode.Default;
        int gutter=Math.Max(1,(int)Math.Round(z*(width>550?3:2)));
        using(var brush=new SolidBrush(Tile)){
            for(int i=0;i<512;i++){
                int c=i%cols,r=i/cols;
                int left=(int)Math.Round((x+c*width/(double)cols)*z),top=(int)Math.Round((y+r*height/(double)rows)*z);
                int right=(int)Math.Round((x+(c+1)*width/(double)cols)*z),bottom=(int)Math.Round((y+(r+1)*height/(double)rows)*z);
                brush.Color=run!=null&&run.Deep?SurfaceKey.Colors[run.DetailLevel(i)]:Levels[run==null?0:run.Map[i]];g.FillRectangle(brush,left,top,right-left-gutter,bottom-top-gutter);
            }
        }
        g.Restore(state);
    }
    public static void Legend(Graphics g,int x,int y,int w){
        string[] labels={"Ожидание","< 150 мс","150–499 мс","≥ 500 мс","Ошибка"};
        int[] stops={0,22,41,65,84};
        for(int i=0;i<5;i++){
            int left=x+w*stops[i]/100;
            Rect(g,i==0?C("CBD5E5"):Levels[i],left,y+7,10,10,3);
            T(g,labels[i],13,Muted,left+16,y,119,24);
        }
    }
    public static void Plot(Graphics g,Run t,int x,int y,int w,int h){
        for(int i=0;i<3;i++)Rule(g,x,y+i*h/2,x+w,y+i*h/2);
        if(t==null||t.Done==0){
            using(var p=new Pen(C("A8BFEF"),2){DashPattern=new float[]{2,3}})g.DrawLine(p,x,y+h,x+w,y+h);
            return;
        }
        double peak=Math.Max(1,t.Speed.Max());
        var points=new System.Collections.Generic.List<PointF>();
        for(int i=0;i<=t.Speed.Length;i++){
            if(i<t.Speed.Length&&t.Speed[i]>0){
                points.Add(new PointF(x+i*w/127f,y+h-(float)(t.Speed[i]*(h-3)/peak)));continue;
            }
            if(points.Count==0)continue;
            PointF end=points.Last();
            if(points.Count>1){
                using(var fill=new LinearGradientBrush(new Rectangle(x,y-1,w,h+2),Color.FromArgb(62,Blue),Color.FromArgb(4,Blue),90f))
                    g.FillPolygon(fill,points.Concat(new[]{new PointF(end.X,y+h),new PointF(points[0].X,y+h)}).ToArray());
                using(var p=new Pen(Blue,2){LineJoin=LineJoin.Round})g.DrawLines(p,points.ToArray());
            }
            using(var b=new SolidBrush(Blue))g.FillEllipse(b,end.X-3,end.Y-3,6,6);points.Clear();
        }
    }
}
class ActionButton:Button{
    public float ScaleFactor=1;
    public bool Arrow,AlignLeft;
    public string Glyph="";
    public int Kind;
    bool hover,held;
    public ActionButton(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
        UseVisualStyleBackColor=false;BackColor=Theme.Bg;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
                 ControlStyles.Opaque|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;held=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);held=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);held=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
        Graphics g=e.Graphics;
        var saved=g.Save();
        try{
            // BufferedGraphics can reuse pixels left by an unrelated control.
            // Paint the entire client area, including the corners outside the rounded face.
            Color surface=BackColor.A==255?BackColor:Theme.Bg;
            using(var baseBrush=new SolidBrush(surface))g.FillRectangle(baseBrush,ClientRectangle);
            Theme.Begin(g,ScaleFactor);
            DrawFace(g,surface);
        }finally{g.Restore(saved);}
    }
    void DrawFace(Graphics g,Color surface){
        float w=Width/ScaleFactor,h=Height/ScaleFactor;
        Color bg=Theme.Panel,fg=Theme.Ink;Color? stroke=Theme.Line;
        bool tab=Kind==5||Kind==6;
        switch(Kind){
            case 1:bg=Theme.Tint;fg=Theme.Blue;stroke=null;break;
            case 2:bg=Theme.Blue;fg=Color.White;stroke=null;break;
            case 3:bg=Theme.BadBg;fg=Theme.Red;stroke=null;break;
            case 4:case 7:bg=surface;stroke=null;break;
            case 5:bg=surface;fg=Theme.Muted;stroke=null;break;
            case 6:bg=Theme.Panel;fg=Theme.Blue;stroke=Theme.C("CDD8EE");break;
        }
        if(!Enabled){
            if(Kind==2){fg=Theme.Muted;bg=Theme.Tile;}
            else if(!tab&&Kind!=7)fg=Theme.C("8292AA");
        }else if(hover){
            bg=Kind==2?Theme.C(held?"183990":"1C46C3"):Kind==3?Theme.C("FFDFE2"):Theme.C(held?"D5E4FD":"E2ECFF");
            if(Kind!=2&&Kind!=3)fg=Theme.Blue;
        }
        if(Focused&&ShowFocusCues)stroke=Kind==2?Theme.Ink:Theme.Blue;
        Theme.Rect(g,bg,1,1,w-2,h-2,tab?8:10,stroke);
        float font=Kind==7?18:Kind==2?16:15;
        if(AlignLeft){
            Theme.T(g,Text,font,fg,Kind==7?5:12,0,w-(Arrow?36:14),h,true);
            if(Arrow)Theme.Mark(g,"down",fg,w-27,(h-18)/2,18);
        }else{
            float gap=0;
            if(Glyph!=""){
                using(var f=new Font("Segoe UI Semibold",font,GraphicsUnit.Pixel)){
                    float tx=g.MeasureString(Text,f).Width;
                    gap=25;Theme.Mark(g,Glyph,fg,Math.Max(5,(w-tx-gap)/2),(h-19)/2,19);
                }
            }
            Theme.T(g,Text,font,fg,gap,0,w-gap,h,true,StringAlignment.Center);
        }
    }
}
