using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;
using System.Windows.Forms;

public sealed class LabelQueue {
    public List<LabelCard> Cards=new List<LabelCard>();
    public bool Auto=true,Compact=true;
    public int First;
    static LabelQueue current;
    static string path;
    static DateTime modified;
    static bool readable;
    internal static string Error;
    internal static LabelQueue Current{get{
        if(current!=null)return current;
        current=new LabelQueue();
        try{
            path=Path.Combine(History.DirectoryPath(true),"labels.xml");
            if(File.Exists(path)){
                modified=File.GetLastWriteTimeUtc(path);
                using(var reader=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})){
                    var state=(LabelQueue)new XmlSerializer(typeof(LabelQueue)).Deserialize(reader);
                    if(state.Cards==null||state.Cards.Any(c=>c==null||String.IsNullOrEmpty(c.Id)))throw new IOException("Повреждён список ярлыков.");
                    if(state.First<0||state.First>=LabelSheet.Capacity(state.Compact))state.First=0;
                    current=state;
                }
            }
            readable=true;
        }catch(Exception e){Error=e.Message;}
        return current;
    }}
    internal void Save(){
        if(!readable)return;
        try{
            if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)!=modified)throw new IOException("Файл очереди изменён другой копией программы.");
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                new XmlSerializer(typeof(LabelQueue)).Serialize(output,this);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            modified=File.GetLastWriteTimeUtc(path);Error=null;
        }catch(Exception e){Error=e.Message;}
    }
    internal int Add(IEnumerable<LabelCard> records){
        int n=0;
        foreach(var c in records){
            if(c==null||Cards.Any(t=>t.Id==c.Id))continue;
            Cards.Add(c);n++;
        }
        if(n>0)Save();
        return n;
    }
    internal static void Collect(params Run[] runs){
        var queue=Current;
        if(!queue.Auto)return;
        queue.Add(runs.Where(t=>t!=null&&t.Processed>0&&(t.Complete||t.Errors+t.RecheckErrors>0)).Select(t=>LabelCard.Parse(t.Report())));
    }
    internal static string Title{get{return "Очередь  "+Current.Cards.Count+(Error==null?"":" !");}}
    internal static void Open(Form owner){
        using(var form=new QueueForm(owner,Current))form.ShowDialog(owner);
    }
    internal int Take(bool whole,int limit=Int32.MaxValue){
        int count=Math.Min(Cards.Count,limit);
        if(!whole||count==0)return count;
        return Math.Max(0,count-(First+count)%LabelSheet.Capacity(Compact));
    }
    internal LabelSheet Make(int count){
        var rows=Cards.Take(count).ToArray();
        return new LabelSheet(rows,rows.Select(c=>c.Tag).ToArray(),Compact,false,First);
    }
    internal void Printed(int count,bool nextSlot){
        First=nextSlot?(First+count)%LabelSheet.Capacity(Compact):0;
        Cards.RemoveRange(0,count);Save();
    }
#if TEST
    internal static void Reload(){current=null;readable=false;modified=default(DateTime);Error=null;}
#endif
}
