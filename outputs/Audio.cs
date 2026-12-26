using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Diagnostics;

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Devices {
 void All(int flow,int state,out Collection c);
 void Default(int flow,int role,out Device d); void Get([MarshalAs(UnmanagedType.LPWStr)]string id,out Device device);
}
[ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Collection {void Count(out uint n); void Item(uint i,out Device d);}
[ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Device {void Activate(ref Guid iid,int ctx,IntPtr param,[MarshalAs(UnmanagedType.IUnknown)]out object obj); void Open(); void Id([MarshalAs(UnmanagedType.LPWStr)]out string s);}
[ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Policy {
 void a();void b();void c();void d();void e();void f();void g();void h();void i();void j();
 void Set([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
}
class Audio {
 static object Create(string id){return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(id)));}
 static Devices api=(Devices)Create("BCDE0395-E52F-467C-8E3D-C4579291692E");
 public static string Current(int f,int role){
 Device d;try{api.Default(f,role,out d);}catch(COMException){return "";}
 string id;d.Id(out id);Marshal.ReleaseComObject(d);return id;}
 public static Dictionary<string,string> List(int f,int mask=1){
 var result=new Dictionary<string,string>();Collection c;api.All(f,mask,out c);
 uint n;c.Count(out n);
 for(uint k=0;k<n;k++){
 Device d;c.Item(k,out d);string id;d.Id(out id);Marshal.ReleaseComObject(d);
 string path=@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\"+(f==0?"Render":"Capture")+@"\"+id.Substring(id.LastIndexOf('{'))+@"\Properties";
 result[id]=(string)Microsoft.Win32.Registry.GetValue(path,"{b3f8fa53-0004-438e-9003-51a46e139bfc},6","")??"";
 }
 Marshal.ReleaseComObject(c);return result;}
 public static void Set(string id,int role){
 var p=(Policy)Create("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
 try{p.Set(id,role);}finally{Marshal.ReleaseComObject(p);}}
 public static string Report(){
 string report="";
 for(int f=0;f<2;f++){var l=List(f); report+=string.Join(", ",l.Values)+"\r\n";
 for(int r=0;r<3;r++){string name;l.TryGetValue(Current(f,r),out name);report+=f+"/"+r+" "+name+"\r\n";}}
 return report;}
}

[ComImport,Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Topology{void Count();void Connector(int n,out Port p);}
[ComImport,Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Port{void a();void b();void c();void d();void e();void f();void g();void Other([MarshalAs(UnmanagedType.LPWStr)]out string id);}
[StructLayout(LayoutKind.Sequential)]struct Property{public Guid set;public int id,flags;}
[ComImport,Guid("28F54685-06FD-11D2-B27A-00A0C9223196"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ControlKs{void Property(ref Property p,int size,IntPtr data,int len,out int count);}
class ConnectAudio{
 public const int Reconnect=0,Disconnect=1,GetFlag=1;
 public static void Request(bool probe){Send(probe,Reconnect);}
 // id 1 is KSPROPERTY_ONESHOT_DISCONNECT GET. Returning does not mean the buds left or the phone took them. Pairing stays.
 public static void Release(){Send(false,Disconnect);}
 static void Send(bool probe,int id){
 var api=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
 string device=Audio.List(0,9).Where(x=>x.Value.ToLower().Contains("airpods")).OrderBy(x=>x.Value.Length).First().Key;
 Device ep;api.Get(device,out ep);object obj;Guid iid=typeof(Topology).GUID;ep.Activate(ref iid,23,IntPtr.Zero,out obj);
 Port port;((Topology)obj).Connector(0,out port);string filter;port.Other(out filter);
 Device dev;api.Get(filter,out dev);iid=typeof(ControlKs).GUID;dev.Activate(ref iid,23,IntPtr.Zero,out obj);
 var ks=(ControlKs)obj;
 if(probe)return;
 var prop=new Property{set=new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"),flags=GetFlag,id=id};
 int result;ks.Property(ref prop,24,IntPtr.Zero,0,out result);
 }}

