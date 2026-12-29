using System;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text.RegularExpressions;

// Read negotiated USB link information from the hub. Do not infer it from the disk's throughput.
static class UsbLink {
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint node,string id,uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out uint parent,uint node,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern int CM_Get_Device_IDW(uint node,StringBuilder id,int length,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern int CM_Get_DevNode_Registry_PropertyW(uint node,uint property,out uint type,out int value,ref uint length,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint control,byte[] input,int insize,[Out] byte[] output,int outsize,out int returned,IntPtr overlapped);
    static string DeviceId(uint node){
        var b=new StringBuilder(512);
        return CM_Get_Device_IDW(node,b,b.Capacity,0)==0?b.ToString():"";
    }
    public static void Detect(Disk d){
        try{
            string path=d.Path;
            if(path.StartsWith(@"\\?\"))path=path.Substring(4);
            int end=path.IndexOf("#{",StringComparison.Ordinal);
            if(end<0)return;
            uint node,parent;
            if(CM_Locate_DevNodeW(out node,path.Substring(0,end).Replace('#','\\'),0)!=0)return;
            for(int i=0;i<8;i++){
                string id=DeviceId(node);
                if(CM_Get_Parent(out parent,node,0)!=0)return;
                var m=Regex.Match(id,@"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})\\",RegexOptions.IgnoreCase);
                if(m.Success){
                    d.BridgeId=id;
                    d.UsbModel=m.Groups[1].Value.ToUpperInvariant()+":"+m.Groups[2].Value.ToUpperInvariant();
                    uint type,len=4;int port;
                    // CM_DRP_ADDRESS
                    if(CM_Get_DevNode_Registry_PropertyW(node,0x1d,out type,out port,ref len,0)!=0||port<1||port>255)return;
                    d.Link=Query(DeviceId(parent),port,d.UsbModel);
                    return;
                }
                node=parent;
            }
        }catch(Exception){}
    }
    static string Query(string id,int port,string expected){
        if(!id.StartsWith("USB\\",StringComparison.OrdinalIgnoreCase))return null;
        string hub=@"\\?\"+id.Replace('\\','#')+"#{f18a0e88-c30c-11d0-8815-00a0c906bed8}";
        using(var h=CreateFile(hub,0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
            if(h.IsInvalid)return null;
            byte[] b=new byte[4096],input=new byte[4096];int n;
            Buffer.BlockCopy(BitConverter.GetBytes(port),0,input,0,4);
            if(!DeviceIoControl(h,0x220448,input,input.Length,b,b.Length,out n,IntPtr.Zero)||n<35)return null;
            if(BitConverter.ToInt32(b,31)!=1||String.Format("{0:X4}:{1:X4}",BitConverter.ToUInt16(b,12),BitConverter.ToUInt16(b,14))!=expected)return null;
            byte speed=b[23];input[4]=16;input[8]=4;
            if(DeviceIoControl(h,0x22045c,input,16,b,16,out n,IntPtr.Zero)&&n>=16){
                uint flags=BitConverter.ToUInt32(b,12);
                if((flags&4)!=0)return "USB SuperSpeed+";
                if((flags&1)!=0)return "USB SuperSpeed";
            }
            return speed==2?"USB 2.0 High-Speed":speed==3?"USB SuperSpeed":null;
        }
    }
}
