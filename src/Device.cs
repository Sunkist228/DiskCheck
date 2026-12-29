using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.ComponentModel;
using Microsoft.Win32.SafeHandles;
using System.Management;
using System.Linq;
using System.IO;

sealed class Disk {
    public string Model,Serial,Path,Unique;
    public string UsbModel,BridgeId,Link;
    public bool WindowsSsd;
    public string Connection{get{return (Link??"USB")+(UsbModel==null?"":"   /   "+UsbModel);}}
    public long Size;
    public int Number,Sector,PhysicalSector;
    public string Firmware;
    public Smart Health=new Smart();
    public override string ToString(){return Model+"    ·    "+Fmt.Size(Size)+"    ·    Диск "+Number;}
    public bool Same(Disk other) {
        return other!=null&&other.Number==Number&&other.Path==Path&&other.Serial==Serial&&
            other.Unique==Unique&&other.Model==Model&&other.Size==Size&&other.Sector==Sector;
    }
    public static List<Disk> List(){
        var disks=new List<Disk>();
        using(var query=new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
           "SELECT * FROM MSFT_Disk WHERE BusType = 7 AND IsBoot = FALSE AND IsSystem = FALSE"))
        using(var result=query.Get()){
            foreach(ManagementObject obj in result)using(obj){
                long n=Convert.ToInt64(obj["Size"]);
                int sector=Convert.ToInt32(obj["LogicalSectorSize"]);
                if(n<=0||sector<512||n%sector!=0||obj["Number"]==null||obj["Path"]==null)continue;
                disks.Add(new Disk{Number=Convert.ToInt32(obj["Number"]),Size=n,Sector=sector,
                   PhysicalSector=Convert.ToInt32(obj["PhysicalSectorSize"]),Firmware=Convert.ToString(obj["FirmwareVersion"]).Trim(),
                   Model=Convert.ToString(obj["FriendlyName"]).Trim(),Serial=Convert.ToString(obj["SerialNumber"]).Trim(),
                   Path=Convert.ToString(obj["Path"]),Unique=Convert.ToString(obj["UniqueId"])});
            }
        }
        foreach(var d in disks)UsbLink.Detect(d);
        if(disks.Count>0)try{
            using(var query=new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, SerialNumber, Size FROM MSFT_PhysicalDisk WHERE BusType = 7 AND MediaType = 4"))
            using(var list=query.Get())foreach(ManagementObject row in list)using(row){
                string serial=Convert.ToString(row["SerialNumber"]).Trim();
                if(serial.Length==0)continue;
                foreach(var d in disks)if(d.Number.ToString()==Convert.ToString(row["DeviceId"])&&d.Size==Convert.ToInt64(row["Size"])&&
                    String.Equals(d.Serial,serial,StringComparison.OrdinalIgnoreCase))d.WindowsSsd=true;
            }
        }catch(Exception){}
        return disks.OrderBy(x=>x.Number).ToList();
    }
}

sealed partial class Smart {
    public bool Prediction,Warning,Conflict,PartialTool,PastThreshold,SmartDisabled;
    public string WindowsHours,ToolSerial,Source;
    public bool FullEvidence{get{return Prediction&&!Conflict&&!PartialTool&&(Ssd?SolidEvidence:Rotating&&Attr.ContainsKey(5)&&Attr.ContainsKey(197)&&Attr.ContainsKey(198));}}
    public string Hours,Temp,Wear,ReadErrors,WriteErrors;
    public readonly Dictionary<string,string> Extra=new Dictionary<string,string>();
    public readonly Dictionary<int,string> Normal=new Dictionary<int,string>();
    public bool Worn{get{int n;return Used>=100||(Used<0&&Int32.TryParse(Wear,out n)&&n>=100&&n<=254);}}
    public bool BadWrites{get{return WriteErrors!=null&&WriteErrors!="0";}}
    public Dictionary<int,long> Attr=new Dictionary<int,long>();
    public bool Counters{get{return Hours!=null||Temp!=null||Wear!=null||ReadErrors!=null||WriteErrors!=null||Extra.Count>0;}}
    public bool Available{get{return Prediction||Attr.Count>0||Counters||NvWarning>=0||Used>=0||MediaErrors>=0;}}
    public bool ActiveRisk{get{return FlashCritical||MediaErrors>0||Warning||Worn||BadWrites||(ReadErrors!=null&&ReadErrors!="0")||new[]{5,197,198}.Any(id=>Typical(id)&&Attr.ContainsKey(id)&&Attr[id]>0);}}
    public bool Risk{get{return PastThreshold||ActiveRisk;}}
    public void ReadCounters(Disk d){
        try{
            using(var query=new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT * FROM MSFT_Disk WHERE Number = "+d.Number+" AND BusType = 7"))
            using(var drives=query.Get()){
                foreach(ManagementObject disk in drives)using(disk){
                    if(Convert.ToString(disk["Path"])!=d.Path||Convert.ToString(disk["UniqueId"])!=d.Unique)continue;
                    using(var rows=disk.GetRelated("MSFT_StorageReliabilityCounter","MSFT_DiskToStorageReliabilityCounter",null,null,null,null,false,null)){
                        foreach(ManagementObject row in rows)using(row){
                            if(row["Temperature"]!=null&&Convert.ToInt32(row["Temperature"])>0&&Convert.ToInt32(row["Temperature"])<=125)Temp=row["Temperature"].ToString();
                            if(row["PowerOnHours"]!=null)Hours=row["PowerOnHours"].ToString();
                            if(row["Wear"]!=null&&Convert.ToInt32(row["Wear"])<255)Wear=row["Wear"].ToString();
                            if(row["ReadErrorsUncorrected"]!=null)ReadErrors=row["ReadErrorsUncorrected"].ToString();
                            if(row["WriteErrorsUncorrected"]!=null)WriteErrors=row["WriteErrorsUncorrected"].ToString();
                            foreach(var property in new Dictionary<string,string>{
                                {"ReadErrorsTotal","Ошибок чтения всего"},{"ReadErrorsCorrected","Исправлено при чтении"},
                                {"WriteErrorsTotal","Ошибок записи всего"},{"WriteErrorsCorrected","Исправлено при записи"},
                                {"ReadLatencyMax","Макс. задержка чтения, мс"},{"WriteLatencyMax","Макс. задержка записи, мс"},
                                {"StartStopCycleCount","Запуски и остановки"},{"LoadUnloadCycleCount","Циклы парковки головок"}
                            }){
                                var val=row.Properties[property.Key];if(val!=null&&val.Value!=null)Extra[property.Value]=val.Value.ToString();
                            }
                            return;
                        }
                    }
                }
            }
        }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(COMException){}catch(NotSupportedException){}catch(InvalidOperationException){}
    }
    public static Smart Parse(byte[] b){
        Smart s=new Smart();
        if(b==null || b.Length!=512 || b.Sum(v=>(int)v)%256!=0 || BitConverter.ToUInt16(b,0)==0 || BitConverter.ToUInt16(b,0)==65535)return s;
        for(int p=2;p<362;p+=12){
            int id=b[p];if(id==0||id==255)continue;
            if(s.Attr.ContainsKey(id))return new Smart();
            long value=0;
            for(int j=5;j>=0;j--)value=value*256+b[p+5+j];
            s.Attr[id]=value;
            s.Normal[id]=b[p+3].ToString().PadLeft(6)+"    "+b[p+4].ToString().PadLeft(6);
        }
        return s;
    }
    public string Val(int n,string suffix=""){
        if(n==194&&Temp!=null)return Temp+suffix;
        if(n==9&&Hours!=null)return Hours+suffix;
        long v;if(!Attr.TryGetValue(n,out v))return "—";
        if(n==194){v&=255;if(v==0||v>125)return "—";}
        return v.ToString("N0")+suffix;
    }
    public string Status {get{return OnlyPastHeat?"Нагрев в прошлом":Risk?"Есть риск":SmartDisabled?"Выключен":!Available?"Недоступен":FullEvidence?"Нет тревоги":"Частично";}}
    public string Details(){
        string txt="SMART   /   "+Status+Environment.NewLine+Environment.NewLine;
        txt+=(Source??"Источник Windows")+"\r\n";
        txt+=MediaDetails();
        if(Conflict)txt+="Источники расходятся. Нужна отдельная проверка.\r\n";
        if(PartialTool)txt+="Неполный ответ smartctl или ошибка контрольной суммы.\r\n";
        if(PastThreshold)txt+="Ранее достигнут порог SMART    "+(PastAttribute??"атрибут не указан")+"\r\n";
        if(WindowsHours!=null&&WindowsHours!=Hours)txt+="Наработка Windows    "+WindowsHours+" ч\r\n";
        if(SmartDisabled)return txt+"По данным smartctl накопитель поддерживает SMART, но он выключен. Температура и состояние по SMART неизвестны. DiskCheck не меняет настройки диска.";
        if(!Available)return txt+"Не удалось получить SMART через этот USB-контроллер.\r\nСостояние по SMART неизвестно. Тест чтения доступен.";
        if(Prediction)txt+="Прогноз отказа     "+(Warning?"Есть предупреждение":"Предупреждений нет")+"\r\n";
        if(Counters)txt+="\r\nПоказатели накопителя\r\nТемпература     "+Val(194," °C")+"\r\nНаработка     "+Val(9," ч")+
            (Ssd?"":"\r\nИзнос Windows     "+(Wear==null?"—":Wear+" %"))+"\r\nНеисправленные ошибки чтения Windows     "+(ReadErrors??"—")+"\r\n";
        if(WriteErrors!=null)txt+="Неисправленные ошибки записи     "+WriteErrors+"\r\n";
        foreach(var counter in Extra)txt+=counter.Key+"     "+counter.Value+"\r\n";
        if(Nvme)return txt;
        if(Attr.Count==0)return txt+"\r\nОтдельные атрибуты ATA недоступны.";
        if(!Ssd)txt+="\r\n05   Переназначенные секторы     "+Val(5)+"\r\n09   Наработка     "+Val(9," ч")+
            "\r\nC2   Температура     "+Val(194," °C")+"\r\nC5   Ожидают переназначения     "+Val(197)+
            "\r\nC6   Неисправимые ошибки     "+Val(198)+"\r\nC7   Ошибки интерфейса     "+Val(199)+
            "\r\n0C   Включения     "+Val(12)+"\r\nBB   Ошибки, сообщённые хосту     "+Val(187)+
            "\r\nBC   Тайм-ауты команд     "+Val(188)+"\r\nC0   Аварийные парковки     "+Val(192)+
            "\r\nC1   Циклы парковки     "+Val(193)+"\r\nC4   События переназначения     "+Val(196)+
            "\r\n\r\nТиповые значения ATA. Назначение и единицы зависят от модели, особенно у SSD.\r\n\r\nID     Текущее   Худшее     RAW\r\n";
        if(Ssd)txt+="\r\nID     Текущее   Худшее     RAW     Атрибут поставщика\r\n";
        foreach(var x in Attr.OrderBy(k=>k.Key))txt+=x.Key.ToString("X2")+"     "+(Normal.ContainsKey(x.Key)?Normal[x.Key]:"—               ")+"     "+(RawText.ContainsKey(x.Key)?RawText[x.Key]:x.Value.ToString())+(Names.ContainsKey(x.Key)?"     "+Names[x.Key]:"")+"\r\n";
        return txt;
    }
}

sealed class Raw : ISource {
    readonly SafeFileHandle handle;
    IntPtr memory;
    readonly Disk disk;
    const uint GENERIC_READ=0x80000000, OPEN_EXISTING=3, SHARE_READ_WRITE=3, NO_BUFFERING=0x20000000;
    const uint GET_LENGTH=0x7405c, PREDICT_FAILURE=0x2d1100, QUERY_PROPERTY=0x2d1400;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool ReadFile(SafeFileHandle h, IntPtr buf,int size,out int read,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFilePointerEx(SafeFileHandle h,long offset,out long current,uint from);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint control,byte[] input,int insize,[Out] byte[] output,int outsize,out int returned,IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern IntPtr VirtualAlloc(IntPtr start,int size,int type,int protect);
    [DllImport("kernel32.dll")]
    static extern bool VirtualFree(IntPtr start,int size,int type);

#if TEST
    public Raw(Disk d,string file){
        disk=d;
        handle=CreateFile(file,GENERIC_READ,SHARE_READ_WRITE,IntPtr.Zero,OPEN_EXISTING,NO_BUFFERING,IntPtr.Zero);
        if(handle.IsInvalid)throw new Win32Exception();
        memory=VirtualAlloc(IntPtr.Zero,Plan.Block,0x3000,4);
        if(memory==IntPtr.Zero)throw new Win32Exception();
    }
#endif
    public Raw(Disk d){
        disk=d;
        handle=CreateFile(@"\\.\PhysicalDrive"+d.Number,GENERIC_READ,SHARE_READ_WRITE,IntPtr.Zero,OPEN_EXISTING,NO_BUFFERING,IntPtr.Zero);
        if(handle.IsInvalid){int e=Marshal.GetLastWin32Error();handle.Dispose();throw new Win32Exception(e);}
        try{
            int count;byte[] len=new byte[8],desc=new byte[4096];
            if(!DeviceIoControl(handle,GET_LENGTH,null,0,len,len.Length,out count,IntPtr.Zero)||count<8||
               BitConverter.ToInt64(len,0)!=d.Size||
               !DeviceIoControl(handle,QUERY_PROPERTY,new byte[12],12,desc,desc.Length,out count,IntPtr.Zero)||count<32||
               BitConverter.ToInt32(desc,28)!=7 || !Disk.List().Any(x=>d.Same(x)))
                throw new IOException("USB-диск изменился или его параметры недоступны. Обновите список.");
            memory=VirtualAlloc(IntPtr.Zero,Plan.Block,0x3000,4);
            if(memory==IntPtr.Zero)throw new Win32Exception();
        }catch{Dispose();throw;}
    }
    public Smart Query(){
        byte[] response=new byte[516];int returned;
        Smart s=new Smart();
        if(DeviceIoControl(handle,PREDICT_FAILURE,null,0,response,response.Length,out returned,IntPtr.Zero)&&returned>=516){
            s=Smart.Parse(response.Skip(4).ToArray());
            s.Prediction=true;s.Warning=BitConverter.ToUInt32(response,0)!=0;
        }
        s.ReadCounters(disk);
        var result=SmartTool.Read(disk,s);
        if(!result.Rotating&&disk.WindowsSsd)result.Ssd=true;
        return result;
    }
    public void Read(long position,int length){
        long current;int got;
        if(position<0||length<=0||length>Plan.Block||position>disk.Size-length||position%disk.Sector!=0||length%disk.Sector!=0)
            throw new ArgumentOutOfRangeException();
        if(!SetFilePointerEx(handle,position,out current,0))throw new Win32Exception();
        if(current!=position)throw new IOException("Ошибка позиционирования.");
        if(!ReadFile(handle,memory,length,out got,IntPtr.Zero))throw new Win32Exception();
        if(got!=length)throw new IOException("Неполное чтение с позиции "+position+". Проверьте подключение.");
    }
    public void Dispose(){
        if(memory!=IntPtr.Zero){VirtualFree(memory,0,0x8000);memory=IntPtr.Zero;}
        handle.Dispose();
    }
}
