using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
sealed class ReportReader:Form {
    readonly SmoothPanel canvas;
    public ReportReader(Form owner,string title,string[] items){
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterParent;
        Text=title+"   ·   DiskCheck";Icon=owner.Icon;BackColor=Theme.Bg;
        float z;
        using(var g=CreateGraphics())z=Math.Min(g.DpiX/96f,Math.Min((Screen.PrimaryScreen.WorkingArea.Width-36)/938f,(Screen.PrimaryScreen.WorkingArea.Height-68)/658f));
        Func<int,int> px=i=>(int)Math.Round(i*z);
        ClientSize=new Size(px(938),px(658));MinimumSize=Size;
        canvas=new SmoothPanel{Dock=DockStyle.Fill,BackColor=Theme.Bg};Controls.Add(canvas);
        canvas.Paint+=delegate(object sender,PaintEventArgs e){
            var g=e.Graphics;Theme.Begin(g,z);Theme.Mark(g,"report",Theme.Blue,24,24,24);
            Theme.T(g,title,22,Theme.Ink,60,12,712,45,true);
            int top=71;Theme.Card(g,24,top,(int)(canvas.Width/z)-48,(int)(canvas.Height/z)-top-85);
        };
        var body=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=Theme.Panel,ForeColor=Theme.Ink,
            BorderStyle=BorderStyle.None,Font=new Font("Consolas",15*z,GraphicsUnit.Pixel)};
        int y=91;
        body.SetBounds(px(44),px(y),px(853),px(555-y));body.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;canvas.Controls.Add(body);
        var copy=new ActionButton{Text="Скопировать",Glyph="copy",Kind=0,ScaleFactor=z,BackColor=Theme.Bg};
        copy.SetBounds(px(23),px(590),px(192),px(46));copy.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;canvas.Controls.Add(copy);
        var close=new ActionButton{Text="Закрыть",Kind=2,ScaleFactor=z,BackColor=Theme.Bg};
        close.SetBounds(px(757),px(590),px(158),px(46));close.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;canvas.Controls.Add(close);
        close.Click+=delegate{Close();};CancelButton=close;
        copy.Click+=delegate{try{Clipboard.SetText(body.Text);copy.Text="Скопировано";}catch{copy.Text="Повторить";}};
        if(items.Length==0){body.Text="Здесь появятся отчёты после первой проверки.";copy.Enabled=false;}
        else body.Text=items[0];
        Shown+=delegate{close.Focus();};
    }
#if TEST
    public void Snapshot(){using(var image=new Bitmap(ClientSize.Width,ClientSize.Height)){canvas.DrawToBitmap(image,ClientRectangle);image.Save("archive.png");}}
#endif
}
