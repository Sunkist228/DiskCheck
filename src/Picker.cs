using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
// WinForms finishes dispatching item clicks after the drop-down starts closing.
// The menu lives for the lifetime of the button, including every Closed callback.
sealed class Choices:IDisposable {
    readonly Control owner;
    readonly Font font;
    readonly ContextMenuStrip menu;
    public Choices(Control button,float scale){
        owner=button;
        font=new Font("Segoe UI",15*scale,GraphicsUnit.Pixel);
        menu=new ContextMenuStrip{Font=font,BackColor=Theme.Panel,ForeColor=Theme.Ink,
            ShowImageMargin=false,ShowCheckMargin=true};
        owner.Disposed+=OwnerDisposed;
    }
    void OwnerDisposed(object o,EventArgs e){Dispose();}
    public void Dispose(){
        owner.Disposed-=OwnerDisposed;
        menu.Dispose();font.Dispose();
    }
    public void Show(int count,int current,Func<int,string> label,Action<int> picked){
        if(count==0||owner.IsDisposed||!owner.Enabled||menu.Visible)return;
        while(menu.Items.Count>0){
            var old=menu.Items[0];menu.Items.RemoveAt(0);old.Dispose();
        }
        for(int i=0;i<count;i++){
            int ix=i;
            var entry=new ToolStripMenuItem(label(i).Replace("&","&&")){Checked=i==current,Padding=new Padding(8,6,12,6)};
            entry.Click+=delegate{if(!owner.IsDisposed&&owner.Enabled)picked(ix);};
            menu.Items.Add(entry);
        }
        menu.Show(owner,0,owner.Height);
    }
#if TEST
    internal ContextMenuStrip Menu{get{return menu;}}
#endif
}
sealed class Picker:ActionButton {
    Choices choices;
    public readonly List<object> Items=new List<object>();
    int index=-1;
    public Func<object,string> Caption=o=>o.ToString();
    public Func<object,string> Detail=o=>o.ToString();
    public event EventHandler SelectedIndexChanged;
    public object SelectedItem{get{return index<0||index>=Items.Count?null:Items[index];}}
    public int SelectedIndex{get{return index;}set{
        index=value;Text=SelectedItem==null?"Выберите диск":Caption(SelectedItem);AccessibleName=Text;
        if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
    }}
    public Picker(){
        Arrow=AlignLeft=true;
        Click+=delegate{
            if(Items.Count==0)return;
            if(choices==null)choices=new Choices(this,ScaleFactor);
            object[] shown=Items.ToArray();
            choices.Show(shown.Length,index,i=>Detail(shown[i]),i=>{
                if(i<Items.Count&&Object.ReferenceEquals(Items[i],shown[i]))SelectedIndex=i;
            });
        };
        KeyDown+=delegate(object o,KeyEventArgs e){
            if(e.KeyCode==Keys.Down&&index+1<Items.Count){SelectedIndex=index+1;e.Handled=true;}
            if(e.KeyCode==Keys.Up&&index>0){SelectedIndex=index-1;e.Handled=true;}
        };
    }
#if TEST
    public void Exercise(int ix){
        PerformClick();
        var m=choices.Menu;
        if(!m.Visible)throw new Exception("Selector did not open.");
        var entry=m.Items[ix];
        m.Close(ToolStripDropDownCloseReason.ItemClicked);
        if(m.IsDisposed||entry.IsDisposed)throw new Exception("Disposed before item click");
        entry.PerformClick();
        if(SelectedIndex!=ix)throw new Exception("Wrong item selected.");
    }
#endif
}
