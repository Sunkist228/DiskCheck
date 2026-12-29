using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

static class BridgeTests {
    static void Check(bool ok,string msg){if(!ok)throw new Exception("Bridge "+msg);}
    static string Json(string model,int mb,string sn,string extra){
        return "{\"smartctl\":{\"exit_status\":0},\"model_name\":\""+model+"\",\"serial_number\":\""+sn+"\",\"user_capacity\":{\"bytes\":"+(mb*1048576L)+"},\"smart_status\":{\"passed\":true},"+extra+"}";
    }
    const string nv="\"device\":{\"protocol\":\"NVMe\"},\"nvme_smart_health_information_log\":{\"critical_warning\":0,\"available_spare\":97,\"available_spare_threshold\":10,\"percentage_used\":17,\"media_errors\":0}";
    const string sata="\"rotation_rate\":0,\"ata_smart_attributes\":{\"table\":[{\"id\":5,\"name\":\"Reallocated_Sector_Ct\",\"raw\":{\"value\":0}},{\"id\":197,\"name\":\"Vendor_Defined\",\"raw\":{\"value\":1}},{\"id\":231,\"name\":\"SSD_Life_Left\",\"value\":82,\"raw\":{\"value\":4567}}]}";
    static Smart Parse(Disk d,string extra){
        var s=new Smart();Check(SmartTool.Merge(d,s,Json(d.Model,64,"DRIVE123",extra),"auto"),"SMART");return s;
    }
    static Run Done(Disk d,Smart s){
        var r=new Run(d,false){Health=s,After=s,Complete=true,Done=d.Size};r.Processed=r.Plan.Count;return r;
    }
    public static void RunAll(){
        var d=new Disk{Model="TestDrive",Number=8,Size=64*1048576,Sector=512,Serial="Bridge1",Path="A"};
        var s=Parse(d,nv);var r=Done(d,s);
        Check(s.Nvme&&s.Used==17&&s.Spare==97&&r.Category=="A"&&r.Report().Contains("Износ SSD    17 %"),"nvme");
        var card=LabelCard.Parse(r.Report());
        Check(card.Model.StartsWith("SSD NVMe")&&card.Finding.Contains("17 %")&&card.Serial=="DRIVE123","label");
        r.After=Parse(d,nv);r.After.MediaErrors=1;Check(r.Category=="Брак","media increase");
        r.Health=r.After;Check(r.Category=="D","prior media");
        r.After.Spare=8;Check(r.Category=="Брак","spare");
        r.After.Spare=98;r.After.NvWarning=4;Check(r.Category=="Брак","warning");
        var a=Parse(d,sata);Check(a.Ssd&&!a.Nvme&&a.Used==18&&!a.Risk&&a.FullEvidence,"sata life");
        var unknown=Parse(d,sata.Replace("SSD_Life_Left","Manufacturer_Unknown"));
        Check(!unknown.FullEvidence&&unknown.Used==-1&&Done(d,unknown).Category=="B","unknown wear");
        var high=Parse(d,nv.Replace(":17",":103"));Check(Done(d,high).Category=="Брак","worn");
        var m=Json(d.Model,64,"DRIVE123",sata);var n=Json("OtherModel",32,"DRIVE345",sata);
        var selected=SmartTool.Ports(d,p=>p.EndsWith("0")?n:m);
        Check(selected.PortVerified&&selected.Protocol=="usbjmicron,1"&&selected.ToolSerial=="DRIVE123","reverse ports");
        Check(SmartTool.Ports(d,p=>m).Conflict,"duplicate");
        string off=m.Substring(0,m.IndexOf("\"smart_status\""))+
            "\"rotation_rate\":7200,\"smart_support\":{\"available\":true,\"enabled\":false}}";
        var disabled=SmartTool.Ports(d,p=>p.EndsWith("0")?n:off);
        Check(disabled.PortVerified&&disabled.SmartDisabled&&disabled.Rotating&&!disabled.Conflict&&
            !disabled.Available&&!disabled.FullEvidence&&disabled.ToolSerial=="DRIVE123"&&
            disabled.Status=="Выключен"&&Done(d,disabled).Category=="B","disabled SMART preserves identity only");
        Check(SmartTool.Ports(d,p=>p.EndsWith("0")?n:off.Replace("false","true")).Conflict,"missing data is not disabled");
        Check(SmartTool.Ports(d,p=>p.EndsWith("0")?n:off.Replace("exit_status\":0","exit_status\":2")).Conflict,"failed request is not disabled");
        Check(SmartTool.Ports(d,p=>off).Conflict,"disabled SMART cannot bypass duplicate guard");
        Check(SmartTool.Ports(d,p=>p.EndsWith("1")?m:m.Replace("DRIVE123","OTHER123")).Conflict,"identical model and capacity");
        var hot=Parse(d,@"""ata_smart_attributes"":{""table"":[{""id"":190,""name"":""Airflow_Temperature_Cel"",""when_failed"":""past"",""raw"":{""value"":42}},{""id"":196,""name"":""Reallocated_Event_Count"",""raw"":{""value"":22442244,""string"":""4258 (6734 0)""}}]}");
        Check(hot.OnlyPastHeat&&hot.Attr[196]==4258&&Done(d,hot).Grade==Grade.Check,"historic temperature and packed attributes");
        hot.Warning=true;Check(!hot.OnlyPastHeat&&Done(d,hot).Grade==Grade.Danger,"current warning overrides heat");
        Check(SmartTool.Dual("{\"smartctl\":{\"exit_status\":2,\"messages\":[{\"string\":\"Two devices connected, try '-d usbjmicron,[01]'\"}]}}")&&!SmartTool.Dual(m),"auto gate");
        long hz=System.Diagnostics.Stopwatch.Frequency;
        var adaptive=new AutoBalance();
        Check(!adaptive.Observe(0,40*Plan.Block,0)&&!adaptive.Observe(1,40*Plan.Block,4*hz),"equal pair stays unrestricted");
        Check(!adaptive.Observe(0,24*Plan.Block,5*hz)&&adaptive.Observe(1,16*Plan.Block,8*hz),"60/40 activates");
        Check(adaptive.Observe(0,Plan.Block,27*hz)&&!adaptive.Observe(1,Plan.Block,28*hz),"automatic trial after 20 s");
        adaptive.Reset();Check(!adaptive.Observe(0,Plan.Block,50*hz),"reset");
        var dock=new Dock{Automatic=false};var left=new Run(d,false);var right=new Run(d,false);
        left.Health.PortVerified=right.Health.PortVerified=true;
        dock.Attach(0,left);dock.Attach(1,right);dock.BeginRead(left);dock.BeginRead(right);
        for(int i=0;i<dock.Burst/Plan.Block;i++)dock.Pace(left,Plan.Block);
        var hand=Task.Run(()=>dock.Pace(left,Plan.Block));
        dock.Pace(right,Plan.Block);Check(!hand.IsCompleted,"turn waits");
        right.Paused=true;Check(hand.Wait(1000)&&left.Batched&&right.Batched,"pause releases");
        dock.EndRead(right);dock.Pace(left,Plan.Block);
        var usb2=new Disk{UsbModel="152D:2352",BridgeId="one",Link="USB 2.0 High-Speed",Size=64*Plan.Block,Sector=512};
        var usb3=new Disk{UsbModel="152D:2352",BridgeId="one",Link="USB SuperSpeed",Size=64*Plan.Block,Sector=512};
        Check(!Dock.BatchImmediately(usb2,usb3)&&!Dock.BatchImmediately(usb3,usb3),"no forcing on SuperSpeed");
        usb3.Link=usb2.Link;usb3.BridgeId="two";
        Check(!Dock.BatchImmediately(usb2,usb3),"separate USB bridges");
        usb3.BridgeId="one";
        var calibrated=new Dock();left=new Run(usb2,false);right=new Run(usb3,false);
        calibrated.Attach(0,left);calibrated.Attach(1,right);calibrated.BeginRead(left);calibrated.BeginRead(right);
        calibrated.Pace(left,Plan.Block);
        Check(left.Batched&&left.BalanceApplied&&left.BalanceText.Contains("сразу"),"shared USB2 bridge batches from first burst");
        calibrated.Balanced=false;calibrated.Pace(right,Plan.Block);
        Check(!right.Batched,"user can still disable balancing");
        Console.WriteLine("JMicron routing, identity ambiguity, USB balance, SATA and NVMe wear, warnings and labels OK");
    }
}
