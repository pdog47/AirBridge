using System;
using System.Runtime.InteropServices;
[ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Peaks{void Peak(out float value);}
[ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Client{void a();void b();void c();void d();void e();void Mix(out IntPtr fmt);}
class MonitorAudio{
 Peaks meter;
 string last;
 public string format="Waiting";
 public int Read(string id){
 try{
 if(last!=id||meter==null){
 meter=null;format="Unavailable";last=id;if(string.IsNullOrEmpty(id))return 0;
 var api=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
 Device d;api.Get(id,out d);object o;Guid g=typeof(Peaks).GUID;d.Activate(ref g,23,IntPtr.Zero,out o);meter=(Peaks)o;
 g=typeof(Client).GUID;d.Activate(ref g,23,IntPtr.Zero,out o);IntPtr p;((Client)o).Mix(out p);
 int n=Marshal.ReadInt16(p,2);format=(n==2?"Stereo":n==1?"Mono":n+" channels")+"  ·  "+(Marshal.ReadInt32(p,4)/1000.0)+" kHz";
 Marshal.FreeCoTaskMem(p);Marshal.ReleaseComObject(o);Marshal.ReleaseComObject(d);Marshal.ReleaseComObject(api);
 }
 float peak;meter.Peak(out peak);return Math.Min(100,(int)(Math.Sqrt(peak)*100));
 }catch{meter=null;format="Unavailable";return 0;}
 }
}
