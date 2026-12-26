using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Mutes Stremio sessions that are actually playing on AirPods.
// A persisted Realtek route does not stop Windows from opening a new
// session on the default device while that route is only missing.
// Other processes are never touched. Audio.Set is never called.
public class StremioSessionGuard {
 public const string Confirm="mute-stremio-session";
 public const int PollMs=250;
 public string LastCapture="";

 public class Session {
  public string Id="", Process="", DeviceId="";
  public int Pid, State;
  public bool Muted, SystemSounds;
 }
 public class Step {
  public string SessionId="", Process="", Reason="";
  public int Pid;
  public bool Mute, PriorMute;
 }
 public interface Sink { void Set(string sessionId, bool mute); }

 class Memory {
  public int Pid;
  public bool PriorMute, WeMuted, UserOwned;
 }
 readonly Dictionary<string, Memory> map=new Dictionary<string, Memory>(StringComparer.OrdinalIgnoreCase);

 public static bool StremioProcess(string name){
  if(string.IsNullOrEmpty(name))return false;
  string n=name.Trim();
  if(n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))n=n.Substring(0,n.Length-4);
  return n.Equals("stremio",StringComparison.OrdinalIgnoreCase)
   ||n.Equals("stremio-shell-ng",StringComparison.OrdinalIgnoreCase)
   ||n.Equals("stremio-runtime",StringComparison.OrdinalIgnoreCase);
 }
 public static bool AllowAirPods(string phase,bool endpointIsAirPods){
  if(!endpointIsAirPods||phase==null)return false;
  return phase.Trim().ToLowerInvariant()=="explicit";
 }
 static string Tail(string id){
  if(string.IsNullOrEmpty(id))return "";
  int dot=id.LastIndexOf('.');
  string tail=dot>=0?id.Substring(dot+1):id;
  return tail.Trim().Trim('{','}').ToLowerInvariant();
 }
 static bool SameDevice(string a,string b){
  string ta=Tail(a), tb=Tail(b);
  return ta.Length>0&&ta==tb;
 }
 static Step Make(Session session,bool mute,string reason){
  return new Step{SessionId=session.Id,Pid=session.Pid,Process=session.Process,Mute=mute,PriorMute=false,Reason=reason};
 }

 public List<Step> Evaluate(bool allowAirPods,string airPodsId,IList<Session> sessions){
  var steps=new List<Step>();
  if(string.IsNullOrEmpty(airPodsId)||sessions==null)return steps;
  foreach(Session session in sessions){
   if(session==null)continue;
   if(session.State==2){
    if(!string.IsNullOrEmpty(session.Id))map.Remove(session.Id);
    continue;
   }
   if(session.State!=0&&session.State!=1)continue;
   if(session.SystemSounds||string.IsNullOrEmpty(session.Id)||session.Pid<=0||!StremioProcess(session.Process))continue;
   bool on=SameDevice(session.DeviceId,airPodsId);
   Memory m;
   map.TryGetValue(session.Id,out m);
   if(!on&&!allowAirPods){
    if(m!=null&&m.WeMuted&&!m.UserOwned&&session.Muted)steps.Add(Make(session,false,"unmute stremio after it left airpods"));
    else if(m!=null&&m.WeMuted&&!session.Muted)m.WeMuted=false;
    continue;
   }
   if(allowAirPods){
    if(m!=null&&m.WeMuted&&!m.UserOwned&&session.Muted)steps.Add(Make(session,false,"unmute stremio for explicit airpods"));
    else if(m!=null&&m.WeMuted&&!session.Muted&&on){m.UserOwned=true;m.WeMuted=false;}
    else if(m!=null&&m.WeMuted&&!session.Muted)m.WeMuted=false;
    continue;
   }
   if(m!=null&&m.UserOwned)continue;
   if(m!=null&&m.WeMuted&&session.Muted)continue;
   if(m!=null&&m.WeMuted&&!session.Muted){m.UserOwned=true;m.WeMuted=false;continue;}
   if(session.Muted){
    if(m==null){m=new Memory();m.Pid=session.Pid;map[session.Id]=m;}
    m.UserOwned=true;m.PriorMute=true;continue;
   }
   steps.Add(Make(session,true,"mute stremio session on airpods"));
  }
  return steps;
 }

 void Commit(Step step){
  Memory m;
  if(!map.TryGetValue(step.SessionId,out m)){m=new Memory();map[step.SessionId]=m;}
  m.Pid=step.Pid;m.PriorMute=step.PriorMute;
  if(step.Mute){m.WeMuted=true;m.UserOwned=false;}
  else{m.WeMuted=false;m.UserOwned=false;}
 }
 public string Apply(IList<Step> steps,string confirm,Sink sink){
  if(steps==null||steps.Count==0)return "not applied: no session";
  foreach(Step step in steps){
   if(step==null||step.Pid<=0||string.IsNullOrEmpty(step.SessionId)||!StremioProcess(step.Process))return "not applied: not stremio";
  }
  string plan="planned: "+steps.Count+(steps.Count==1?" stremio session":" stremio sessions");
  if(confirm!=Confirm)return plan;
  if(sink==null)return "not applied: no sink";
  foreach(Step step in steps){sink.Set(step.SessionId,step.Mute);Commit(step);}
  return "applied: "+plan;
 }

 public string Limits(){
  return "Mute is per Stremio session, not per process. Match only stremio, stremio-shell-ng and stremio-runtime. ffmpeg, ffprobe and QtWebEngineProcess are not matched. Other apps are ignored. "
   +"Call Evaluate(AllowAirPods(choice.Event, the chosen endpoint is AirPods), airPodsFullId, sessions) after AppAudioRouting.Protect. AllowAirPods is true only for phase explicit when that endpoint is AirPods. "
   +"Every other phase mutes a Stremio session whose device is the stereo AirPods playback id. Do not pass the hands-free id. Sessions with an empty device id are left alone. "
   +"A new session is a new session id on a later Evaluate. Poll every 250 ms while Stremio is running, and also Evaluate from IAudioSessionNotification.OnSessionCreated. This class does not register that callback. GetProcessId can be 0 on the first callback, so retry on the next poll. "
   +"The guard adds no wait of its own. The extra delay is that poll, 250 ms, plus one driver buffer that can start before the notification. That buffer size is not measured here. "
   +"A session that is already muted when first seen is the user's mute and is never changed, including on explicit allow. If the user unmutes a session this guard muted, it is not muted again. A later new session on AirPods is still muted. "
   +"Unmute a guard-owned session when it leaves AirPods or when AllowAirPods is true. If it is still on AirPods after reconnect, leave it muted until it leaves or the user explicitly allows AirPods. "
   +"Do not call Audio.Set. Do not clear the persisted per-app endpoint. AppAudioRouting.Apply stays on confirm change-this-app. This Apply stays on confirm mute-stremio-session. "
   +"Capture only reads. LiveSink.Set calls ISimpleAudioVolume.SetMute and is reached only through Apply with that confirm. Evaluate is not thread-safe.";
 }

 public List<Session> Capture(string deviceId){
  var list=new List<Session>();
  LastCapture="";
  if(string.IsNullOrEmpty(deviceId)){LastCapture="no device";return list;}
  GuardDevices api=null; GuardDevice device=null; GuardSessionManager mgr=null; GuardSessionEnum en=null;
  try{
   api=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))) as GuardDevices;
   if(api==null){LastCapture="no enumerator";return list;}
   int hr=api.GetDevice(deviceId,out device);
   if(hr<0||device==null){LastCapture="device "+hr.ToString("X");return list;}
   Guid iid=typeof(GuardSessionManager).GUID; object obj;
   hr=device.Activate(ref iid,23,IntPtr.Zero,out obj);
   if(hr<0||obj==null){LastCapture="activate "+hr.ToString("X");return list;}
   mgr=obj as GuardSessionManager;
   if(mgr==null){LastCapture="manager";return list;}
   hr=mgr.GetSessionEnumerator(out en);
   if(hr<0||en==null){LastCapture="enum "+hr.ToString("X");return list;}
   int count; hr=en.GetCount(out count);
   if(hr<0){LastCapture="count "+hr.ToString("X");return list;}
   for(int i=0;i<count;i++){
    GuardSessionControl session=null;
    try{
     hr=en.GetSession(i,out session);
     if(hr<0||session==null)continue;
     Session row=ReadSession(session,deviceId);
     if(row!=null)list.Add(row);
    }finally{Release(session);}
   }
   LastCapture="sessions "+list.Count;
  }catch(Exception ex){LastCapture=ex.GetType().Name;}
  finally{Release(en);Release(mgr);Release(device);Release(api);}
  return list;
 }
 static Session ReadSession(GuardSessionControl session,string deviceId){
  int state, pid, muted=0, sys=session.IsSystemSoundsSession();
  if(session.GetState(out state)<0)return null;
  if(session.GetProcessId(out pid)<0)pid=0;
  IntPtr raw; string id="";
  if(session.GetSessionInstanceIdentifier(out raw)>=0&&raw!=IntPtr.Zero){
   id=Marshal.PtrToStringUni(raw)??"";
   CoTaskMemFree(raw);
  }
  GuardSimpleVolume vol=session as GuardSimpleVolume;
  if(vol==null)return null;
  int muteHr=vol.GetMute(out muted);
  if(!object.ReferenceEquals(vol,session))Release(vol);
  if(muteHr<0)return null;
  return new Session{Id=id??"",Pid=pid,Process=NameOf(pid),DeviceId=deviceId??"",Muted=muted!=0,State=state,SystemSounds=sys==0};
 }
 static string NameOf(int pid){
  if(pid<=0)return "";
  try{using(Process p=Process.GetProcessById(pid))return p.ProcessName??"";}catch{return "";}
 }
 string SetOne(string deviceId,string sessionId,bool mute){
  if(string.IsNullOrEmpty(deviceId)||string.IsNullOrEmpty(sessionId))return "missing";
  GuardDevices api=null; GuardDevice device=null; GuardSessionManager mgr=null; GuardSessionEnum en=null;
  try{
   api=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))) as GuardDevices;
   if(api==null)return "no enumerator";
   int hr=api.GetDevice(deviceId,out device);
   if(hr<0||device==null)return "device "+hr.ToString("X");
   Guid iid=typeof(GuardSessionManager).GUID; object obj;
   hr=device.Activate(ref iid,23,IntPtr.Zero,out obj);
   if(hr<0||obj==null)return "activate "+hr.ToString("X");
   mgr=obj as GuardSessionManager;
   if(mgr==null)return "manager";
   hr=mgr.GetSessionEnumerator(out en);
   if(hr<0||en==null)return "enum "+hr.ToString("X");
   int count; hr=en.GetCount(out count);
   if(hr<0)return "count "+hr.ToString("X");
   for(int i=0;i<count;i++){
    GuardSessionControl session=null;
    try{
     if(en.GetSession(i,out session)<0||session==null)continue;
     Session row=ReadSession(session,deviceId);
     if(row==null||!row.Id.Equals(sessionId,StringComparison.OrdinalIgnoreCase))continue;
     if(row.SystemSounds||row.Pid<=0||!StremioProcess(row.Process))return "not stremio";
     GuardSimpleVolume vol=session as GuardSimpleVolume;
     if(vol==null)return "no volume";
     try{
      hr=vol.SetMute(mute?1:0,IntPtr.Zero);
      return hr<0?"set "+hr.ToString("X"):null;
     }finally{if(!object.ReferenceEquals(vol,session))Release(vol);}
    }finally{Release(session);}
   }
   return "missing";
  }catch(Exception ex){return ex.GetType().Name;}
  finally{Release(en);Release(mgr);Release(device);Release(api);}
 }
 public class LiveSink : Sink {
  readonly StremioSessionGuard guard; readonly string deviceId;
  public LiveSink(StremioSessionGuard guard,string deviceId){this.guard=guard;this.deviceId=deviceId;}
  public void Set(string sessionId,bool mute){
   string error=guard.SetOne(deviceId,sessionId,mute);
   if(error!=null)throw new InvalidOperationException(error);
  }
 }
 public static string Probe(){
  CoInitializeEx(IntPtr.Zero,0);
  GuardDevices api=null; GuardCollection col=null;
  try{
   api=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))) as GuardDevices;
   if(api==null)return "probe: no enumerator";
   int hr=api.EnumAudioEndpoints(0,1,out col);
   if(hr<0||col==null)return "probe: enum "+hr.ToString("X");
   int count; hr=col.GetCount(out count);
   if(hr<0)return "probe: count "+hr.ToString("X");
   int sessions=0, stremio=0, failed=0;
   var guard=new StremioSessionGuard();
   for(int i=0;i<count;i++){
    GuardDevice device=null;
    try{
     if(col.Item(i,out device)<0||device==null){failed++;continue;}
     string id; if(device.GetId(out id)<0||string.IsNullOrEmpty(id)){failed++;continue;}
     List<Session> rows=guard.Capture(id);
     if(guard.LastCapture.StartsWith("sessions")){sessions+=rows.Count;foreach(Session row in rows)if(StremioProcess(row.Process))stremio++;}
     else failed++;
    }catch{failed++;}
    finally{Release(device);}
   }
   return "probe: endpoints "+count+", sessions "+sessions+", stremio "+stremio+", failed "+failed;
  }catch(Exception ex){return "probe: "+ex.GetType().Name;}
  finally{Release(col);Release(api);}
 }
 static void Release(object o){if(o!=null)try{Marshal.ReleaseComObject(o);}catch{}}

 public static string Check(){
  var fail=new List<string>(); int n=0;
  string air="{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
  string bare="{11111111-1111-1111-1111-111111111111}";
  string bar="{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";
  string hfp="{0.0.0.00000000}.{33333333-3333-3333-3333-333333333333}";
  var g=new StremioSessionGuard(); var fake=new Fake();
  Session rt=S("a",10,"stremio-runtime",air,false,1);
  List<Step> steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"mute runtime",steps.Count==1&&steps[0].Mute&&steps[0].SessionId=="a"&&steps[0].Pid==10);
  string planned=g.Apply(steps,"no",fake);
  Expect(fail,ref n,"plan holds",planned.StartsWith("planned:")&&fake.Writes.Count==0);
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"retry before commit",steps.Count==1&&steps[0].Mute);
  string applied=g.Apply(steps,Confirm,fake); rt.Muted=true;
  Expect(fail,ref n,"applied mute",applied.StartsWith("applied:")&&fake.Writes.Count==1&&fake.Writes[0]=="mute a");
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"no duplicate",steps.Count==0);
  Session chrome=S("c",20,"chrome",air,false,1);
  Session onBar=S("r",10,"stremio-runtime",bar,false,1);
  Session fresh=S("b",11,"Stremio",air,false,1);
  steps=g.Evaluate(false,air,new Session[]{rt,chrome,onBar,fresh});
  Expect(fail,ref n,"new session only",steps.Count==1&&steps[0].SessionId=="b"&&steps[0].Mute);
  g.Apply(steps,Confirm,fake); fresh.Muted=true;
  rt.DeviceId=bar;
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"unmute on leave",steps.Count==1&&!steps[0].Mute&&steps[0].SessionId=="a"&&steps[0].Reason.IndexOf("left")>=0);
  g.Apply(steps,Confirm,fake); rt.Muted=false;
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"quiet on bar",steps.Count==0);
  rt.DeviceId=air;
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"remute on return",steps.Count==1&&steps[0].Mute&&steps[0].SessionId=="a");
  g.Apply(steps,Confirm,fake); rt.Muted=true;
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"stay muted on airpods",steps.Count==0);
  rt.Muted=false;
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"user unmute sticks",steps.Count==0);
  steps=g.Evaluate(true,air,new Session[]{rt});
  Expect(fail,ref n,"explicit ignores user unmute",steps.Count==0);
  steps=g.Evaluate(false,air,new Session[]{rt});
  Expect(fail,ref n,"no fight",steps.Count==0);
  Session later=S("later",14,"stremio-runtime",air,false,1);
  steps=g.Evaluate(false,air,new Session[]{rt,later});
  Expect(fail,ref n,"later session",steps.Count==1&&steps[0].SessionId=="later");
  var g2=new StremioSessionGuard();
  Session owned=S("u",12,"stremio",air,true,1);
  steps=g2.Evaluate(false,air,new Session[]{owned});
  Expect(fail,ref n,"keep user mute",steps.Count==0);
  steps=g2.Evaluate(true,air,new Session[]{owned});
  Expect(fail,ref n,"explicit keeps user mute",steps.Count==0);
  var g3=new StremioSessionGuard();
  Session s3=S("e",13,"stremio-shell-ng",air,false,1);
  steps=g3.Evaluate(false,air,new Session[]{s3});
  Expect(fail,ref n,"shell-ng",steps.Count==1&&steps[0].Mute);
  g3.Apply(steps,Confirm,fake); s3.Muted=true;
  steps=g3.Evaluate(true,air,new Session[]{s3});
  Expect(fail,ref n,"explicit unmute",steps.Count==1&&!steps[0].Mute&&steps[0].Reason.IndexOf("explicit")>=0);
  int writes=fake.Writes.Count;
  string bad=g3.Apply(new Step[]{new Step{SessionId="c",Pid=20,Process="chrome",Mute=true}},Confirm,fake);
  Expect(fail,ref n,"refuse other app",bad.StartsWith("not applied:")&&fake.Writes.Count==writes);
  var g4=new StremioSessionGuard();
  steps=g4.Evaluate(false,air,new Session[]{
   S("f",30,"ffmpeg",air,false,1),S("fp",31,"ffprobe",air,false,1),S("q",32,"QtWebEngineProcess",air,false,1),
   S("p",0,"stremio",air,false,1),S("n",33,"",air,false,1),S("x",34,"stremio-runtime",air,false,2),
   S("h",35,"stremio",hfp,false,1),S("z",36,"stremio-shell",air,false,1),S("k",37,"stremio.exe",bare,false,1),
   S("i",38,"stremio-runtime",air,false,0),S("d",39,"stremio","",false,1),chrome,
   S("sys",40,"stremio",air,false,1,true)});
  bool sawK=false,sawI=false,extra=false;
  foreach(Step step in steps){if(step.SessionId=="k")sawK=true;else if(step.SessionId=="i")sawI=true;else extra=true;}
  Expect(fail,ref n,"filter others",steps.Count==2&&sawK&&sawI&&!extra);
  steps=g4.Evaluate(false,"",new Session[]{S("a2",41,"stremio",air,false,1)});
  Expect(fail,ref n,"no airpods id",steps.Count==0);
  steps=g4.Evaluate(false,air,new Session[]{S("a2",41,"stremio",air,false,1)});
  Expect(fail,ref n,"id arrives",steps.Count==1&&steps[0].SessionId=="a2");
  Expect(fail,ref n,"allow helper",AllowAirPods("explicit",true)&&!AllowAirPods("explicit",false)&&!AllowAirPods("loss",true)&&AllowAirPods(" EXPLICIT ",true)&&!AllowAirPods(null,true));
  var g5=new StremioSessionGuard();
  Session dead=S("d1",42,"stremio",air,false,1);
  steps=g5.Evaluate(false,air,new Session[]{dead});
  g5.Apply(steps,Confirm,fake); dead.Muted=true; dead.State=2;
  steps=g5.Evaluate(false,air,new Session[]{dead});
  Expect(fail,ref n,"expired silent",steps.Count==0);
  dead.State=1; dead.Muted=false;
  steps=g5.Evaluate(false,air,new Session[]{dead});
  Expect(fail,ref n,"expired restarts",steps.Count==1&&steps[0].Mute);
  Expect(fail,ref n,"empty apply",g5.Apply(new Step[0],Confirm,fake).StartsWith("not applied:"));
  steps=g5.Evaluate(false,air,new Session[]{S("n1",43,"stremio",air,false,1)});
  Expect(fail,ref n,"no sink",g5.Apply(steps,Confirm,null).IndexOf("no sink")>=0);
  steps=g5.Evaluate(false,air,new Session[]{S("n1",43,"stremio",air,false,1)});
  Expect(fail,ref n,"uncommitted sink",steps.Count==1);
  string limits=g5.Limits();
  Expect(fail,ref n,"limits",limits.IndexOf("250")>=0&&limits.IndexOf("Audio.Set")>=0&&limits.IndexOf("persisted")>=0&&limits.IndexOf("explicit")>=0&&limits.IndexOf("already muted")>=0&&limits.IndexOf("stremio-runtime")>=0&&limits.IndexOf("ffmpeg")>=0&&limits.IndexOf("QtWebEngineProcess")>=0&&limits.IndexOf("hands-free")>=0&&limits.IndexOf("ISimpleAudioVolume")>=0&&limits.IndexOf("new session")>=0&&limits.IndexOf("poll")>=0&&limits.IndexOf(Confirm)>=0&&limits.IndexOf("buffer")>=0);
  var g6=new StremioSessionGuard();
  steps=g6.Evaluate(true,air,new Session[]{S("f1",44,"stremio-runtime",air,false,1)});
  Expect(fail,ref n,"explicit plays",steps.Count==0);
  var g7=new StremioSessionGuard();
  steps=g7.Evaluate(false,air,new Session[]{S("p1",50,"stremio-runtime",air,false,1),S("p2",50,"stremio-runtime",bar,false,1)});
  Expect(fail,ref n,"same pid split",steps.Count==1&&steps[0].SessionId=="p1");
  return fail.Count==0?"ok "+n:string.Join("; ",fail.ToArray());
 }
 static Session S(string id,int pid,string process,string device,bool muted,int state){return S(id,pid,process,device,muted,state,false);}
 static Session S(string id,int pid,string process,string device,bool muted,int state,bool system){
  return new Session{Id=id,Pid=pid,Process=process,DeviceId=device,Muted=muted,State=state,SystemSounds=system};
 }
 static void Expect(List<string> fail,ref int n,string name,bool ok){n++;if(!ok)fail.Add(name);}
 class Fake : Sink {
  public readonly List<string> Writes=new List<string>();
  public void Set(string sessionId,bool mute){Writes.Add((mute?"mute ":"unmute ")+sessionId);}
 }

 [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved,int coinit);
 [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr ptr);
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardDevices {
 [PreserveSig] int EnumAudioEndpoints(int flow,int state,out GuardCollection devices);
 [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out GuardDevice device);
 [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out GuardDevice device);
}
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardCollection {
 [PreserveSig] int GetCount(out int count);
 [PreserveSig] int Item(int index,out GuardDevice device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardDevice {
 [PreserveSig] int Activate(ref Guid iid,int clsCtx,IntPtr param,[MarshalAs(UnmanagedType.IUnknown)] out object instance);
 [PreserveSig] int OpenPropertyStore(int access,out IntPtr store);
 [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
 [PreserveSig] int GetState(out int state);
}
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardSessionManager {
 [PreserveSig] int GetAudioSessionControl(ref Guid guid,int flags,out GuardSessionControl session);
 [PreserveSig] int GetSimpleAudioVolume(ref Guid guid,int flags,out GuardSimpleVolume volume);
 [PreserveSig] int GetSessionEnumerator(out GuardSessionEnum enumerator);
}
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardSessionEnum {
 [PreserveSig] int GetCount(out int count);
 [PreserveSig] int GetSession(int index,out GuardSessionControl session);
}
[ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardSessionControl {
 [PreserveSig] int GetState(out int state);
 [PreserveSig] int GetDisplayName(out IntPtr name);
 [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value,IntPtr context);
 [PreserveSig] int GetIconPath(out IntPtr path);
 [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value,IntPtr context);
 [PreserveSig] int GetGroupingParam(out Guid grouping);
 [PreserveSig] int SetGroupingParam(ref Guid grouping,IntPtr context);
 [PreserveSig] int RegisterAudioSessionNotification(IntPtr handler);
 [PreserveSig] int UnregisterAudioSessionNotification(IntPtr handler);
 [PreserveSig] int GetSessionIdentifier(out IntPtr id);
 [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
 [PreserveSig] int GetProcessId(out int pid);
 [PreserveSig] int IsSystemSoundsSession();
 [PreserveSig] int SetDuckingPreference(int optOut);
}
[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface GuardSimpleVolume {
 [PreserveSig] int SetMasterVolume(float level,IntPtr context);
 [PreserveSig] int GetMasterVolume(out float level);
 [PreserveSig] int SetMute(int mute,IntPtr context);
 [PreserveSig] int GetMute(out int mute);
}
