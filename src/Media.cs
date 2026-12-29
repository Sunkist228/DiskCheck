using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

sealed partial class Smart {
    public bool Ssd,Nvme,Rotating,PortVerified;
    public string PastAttribute,Protocol;
    public bool OnlyPastHeat{get{return PastThreshold&&PastAttribute!=null&&PastAttribute.StartsWith("ATA BE · Airflow_Temperature")&&!ActiveRisk;}}
    public long Used=-1,Spare=-1,SpareLimit=-1,MediaErrors=-1,NvWarning=-1;
    public string WearSource;
    public readonly Dictionary<int,string> Names=new Dictionary<int,string>();
    public readonly Dictionary<int,string> RawText=new Dictionary<int,string>();
    public string Kind{get{return Nvme?"SSD NVMe":Ssd?Names.Count>0?"SSD SATA":"SSD":Rotating?"HDD":"Тип неизвестен";}}
    public bool SpareLow{get{return Spare>=0&&SpareLimit>=0&&Spare<SpareLimit;}}
    public bool FlashCritical{get{return NvWarning>0||SpareLow;}}
    public bool SolidEvidence{get{return Nvme?Used>=0&&Spare>=0&&SpareLimit>=0&&MediaErrors>=0&&NvWarning>=0:
        Used>=0&&Attr.ContainsKey(5)&&Names.ContainsKey(5)&&Names[5].StartsWith("Reallocated",StringComparison.OrdinalIgnoreCase);}}
    public bool Typical(int id){
        if(!Ssd)return true;
        string name;if(!Names.TryGetValue(id,out name))return false;
        if(id==5)return name.StartsWith("Reallocated",StringComparison.OrdinalIgnoreCase);
        if(id==197)return name=="Current_Pending_Sector";
        if(id==198)return name=="Offline_Uncorrectable";
        if(id==199)return name=="UDMA_CRC_Error_Count";
        if(id==187)return name=="Reported_Uncorrect";
        if(id==188)return name=="Command_Timeout";
        if(id==196)return name=="Reallocated_Event_Count";
        return false;
    }
    public string WearText{get{return Used>=0?Used+" %":Wear!=null?Wear+" % (Windows)":"нет данных";}}
    public string MediaDetails(){
        string text="Тип накопителя    "+Kind+"\r\n";
        if(PortVerified)text+="Оба порта JMicron опрошены. Ответ выбран по идентификаторам и ёмкости. Общие счётчики Windows исключены.\r\n";
        if(!Ssd)return text;
        text+="Записано хостом    "+WritesText+"\r\n";
        text+="Израсходовано ресурса    "+WearText+"    "+(WearSource??"")+"\r\n";
        if(Nvme)text+="Резерв    "+Field(Spare," %")+"    /    порог    "+Field(SpareLimit," %")+
            "\r\nОшибки носителя    "+Field(MediaErrors,"")+"    /    маска предупреждений    "+Field(NvWarning,"")+"\r\n";
        return text+"Оценка износа зависит от прошивки. Неизвестный износ не считается нулевым.\r\n";
    }
    static string Field(long n,string suffix){return n<0?"—":n+suffix;}
}
static partial class SmartTool {
    static object ParseJson(string json){return new JavaScriptSerializer{MaxJsonLength=1024*1024,RecursionLimit=30}.DeserializeObject(json);}
    internal static bool Dual(string json){
        object data=ParseJson(json);
        var messages=At(data,"smartctl","messages") as object[];
        return Number(data,"smartctl","exit_status")==2&&messages!=null&&messages.Any(m=>{
            string msg=Str(m,"string")??"";
            return msg.Contains("Two devices connected")&&msg.Contains("usbjmicron,[01]");
        });
    }
    // A logical disk number is not a bridge port. Try both only if auto reported both present.
    internal static Smart Ports(Disk d,Func<string,string> probe){
        var matches=new List<Smart>();
        var units=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int possible=0;
        foreach(string proto in new[]{"usbjmicron,0","usbjmicron,1"}){
            string response=probe(proto);
            var device=ParseJson(response);
            string serial=Str(device,"serial_number");
            if(Id(serial).Length<3||Number(device,"user_capacity","bytes")<=0||String.IsNullOrEmpty(Str(device,"model_name")))continue;
            units.Add(Id(serial));
            if(Matches(d,device))possible++;
            var candidate=new Smart();
            if(Merge(d,candidate,response,proto))matches.Add(candidate);
            // IDENTIFY still identifies the port when SMART is explicitly off.
            // Do not infer this from an empty table or a failed command.
            else if(Matches(d,device)&&Number(device,"smartctl","exit_status")==0&&
                Object.Equals(At(device,"smart_support","available"),true)&&
                Object.Equals(At(device,"smart_support","enabled"),false)){
                var identity=new Smart{ToolSerial=Str(device,"serial_number"),ToolModel=Str(device,"model_name"),
                    SmartDisabled=true,Protocol=proto};
                identity.Source="smartctl 7.5 / "+proto+" / "+identity.ToolModel+" / S/N "+identity.ToolSerial;
                Media(identity,device,null);
                matches.Add(identity);
            }
        }
        if(possible!=1||matches.Count!=1||units.Count!=2)return new Smart{Conflict=true,Source="JMicron — не удалось однозначно сопоставить два порта. Показания исключены. Подключите диски по одному."};
        var chosen=matches[0];chosen.PortVerified=true;
        return chosen;
    }
    static void Media(Smart s,object data,object[] table){
        var log=At(data,"nvme_smart_health_information_log");
        s.Nvme=log!=null||Str(data,"device","protocol")=="NVMe";
        long rpm=Number(data,"rotation_rate");
        s.Rotating=rpm>0;
        s.Ssd=s.Nvme||rpm==0||(!s.Rotating&&((Str(data,"model_name")??"")+" "+Str(data,"model_family")).IndexOf("SSD",StringComparison.OrdinalIgnoreCase)>=0);
        if(log!=null){
            s.Used=Number(log,"percentage_used");
            if(s.Used>255)s.Used=-1;
            if(s.Used>=0)s.WearSource="NVMe Percentage Used";
            s.Spare=Number(log,"available_spare");s.SpareLimit=Number(log,"available_spare_threshold");
            if(s.Spare>100)s.Spare=-1;if(s.SpareLimit>100)s.SpareLimit=-1;
            s.MediaErrors=Number(log,"media_errors");s.NvWarning=Number(log,"critical_warning");
            s.SetWrites(Number(log,"data_units_written"),512000,"NVMe Data Units Written");
        }
        if(table!=null)foreach(var row in table){
            int id=(int)Number(row,"id");
            string name=Str(row,"name")??"";
            if(id<1||id>254)continue;
            s.Names[id]=name;
            string formatted=Str(row,"raw","string");
            if(!String.IsNullOrEmpty(formatted))s.RawText[id]=formatted;
            if(Str(row,"when_failed")=="past"){s.PastThreshold=true;s.PastAttribute="ATA "+id.ToString("X2")+" · "+name;}
            if(!s.Ssd||s.Nvme)continue;
            long raw=Number(row,"raw","value"),value=Number(row,"value");
            // Only use explicit units. The meaning of ATA F1 varies by manufacturer.
            if(name=="Host_Writes_32MiB")s.SetWrites(raw,32*1048576,name);
            if(name=="Host_Writes_GiB"||name=="Host_Writes_1GiB")s.SetWrites(raw,1073741824,name);
            if((name=="Percent_Lifetime_Remain"||name=="SSD_Life_Left"||name=="Percent_Lifetime_Remaining")&&value>=0&&value<=100){
                s.Used=100-value;s.WearSource=name+" (нормированное значение)";
            }else if((name=="Percent_Lifetime_Used"||name=="Percentage_Used")&&raw>=0&&raw<=255){
                s.Used=raw;s.WearSource=name+" (RAW)";
            }
        }
        if(!s.Ssd&&!s.Rotating&&s.Names.Values.Contains("Spin_Retry_Count")&&s.Names.Values.Contains("Spin_Up_Time"))s.Rotating=true;
    }
}
