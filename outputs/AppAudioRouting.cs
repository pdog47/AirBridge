using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

// Per-app playback. Reads devices and processes. Audio.Set is the system
// default and is never called. The per-app setter runs only when Apply is
// given confirm "change-this-app". Check never passes that confirm.
// Stremio resolves Speakers (Realtek(R) Audio) and keeps that FullId.
// Browsers use connected stereo AirPods, or a cleared preference.
class AppAudioRouting {
 public class Endpoint {
  public string Id="", Name="", Label="";
  public int State, Form=-1;
  public bool Active { get { return (State & 1)==1; } }
  public string FullId { get { return Id.IndexOf('.')>=0?Id:"{0.0.0.00000000}."+Id; } }
  public string Text {
   get {
    bool nameHit=Marked(Name), labelHit=Marked(Label);
    if(nameHit&&!labelHit)return Name;
    if(labelHit&&!nameHit)return Label;
    if(nameHit&&labelHit)return Name.Length>=Label.Length?Name:Label;
    if(Generic(Label)&&Name.Length>0)return Name;
    return Label.Length>0?Label:Name;
   }
  }
  static bool Marked(string value){ return Has(value,"airpod")||Has(value,"soundbar")||Has(value,"sound bar"); }
  static bool Generic(string value){ string text=(value??"").Trim().ToLowerInvariant(); return text=="speakers"||text=="headphones"||text=="headset"||text=="headset earphone"; }
  public bool HasRealtekName { get { return RealtekName(Name); } }
  public bool IsAirPods { get { return Has(Name,"airpod")||Has(Label,"airpod"); } }
  public bool IsHandsFree { get { return Has(Name,"hands-free")||Has(Label,"hands-free")||Has(Name,"hands free")||Has(Label,"hands free")||(IsAirPods&&Form==5); } }
  public bool IsHeadphones { get { return Eq(Label,"Headphones")||Eq(Name,"Headphones")||(HasRealtekName&&Form==3); } }
  // Name Realtek(R) Audio, and Label Speakers or form factor Speakers (1). Never Headphones.
  public bool IsRealtekSpeakers { get { return HasRealtekName&&!IsHeadphones&&!IsHandsFree&&(Eq(Label,"Speakers")||Form==1); } }
 }
 public class AppProcess { public int Pid; public string Name="", Path=""; }
 public class Choice {
  public string App="", EndpointId="", EndpointName="", Reason="", Event="", RetainId="";
  public bool CanApply, LeaksToDefault, Clear, ExplicitOverride;
 }
 public class Plan {
  public Choice Stremio;
  public Choice[] Browsers=new Choice[0];
  public string RetainId { get { return Stremio==null||Stremio.RetainId==null?"":Stremio.RetainId; } }
 }

 public const string Startup="startup", Loss="loss", Reconnect="reconnect", Explicit="explicit";
 public const string Appear="appear", Change="change", Fallback="fallback";
 public const string Confirm="change-this-app";
 // IUnknown 3 + IInspectable 3 + 19 stubs. SoundSwitch reads this slot.
 public const int SetterSlot=25;
 static int comSets, cases;

 public static List<Endpoint> Devices(){
  var list=new List<Endpoint>();
  try{
   using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render")){
    if(key==null)return list;
    foreach(string id in key.GetSubKeyNames()){
     object state=Microsoft.Win32.Registry.GetValue(key.Name+@"\"+id,"DeviceState",0);
     string props=key.Name+@"\"+id+@"\Properties";
     list.Add(new Endpoint{
      Id=id,
      Name=Reg(props,"{b3f8fa53-0004-438e-9003-51a46e139bfc},6"),
      Label=Reg(props,"{a45c254e-df1c-4efd-8020-67d146a850e0},2"),
      State=state is int?(int)state:0,
      Form=RegInt(props,"{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},0")
     });
    }
   }
  }catch(Exception){return new List<Endpoint>();}
  return list;
 }
 static string Reg(string path,string name){ return (Microsoft.Win32.Registry.GetValue(path,name,"") as string)??""; }
 static int RegInt(string path,string name){ object v=Microsoft.Win32.Registry.GetValue(path,name,-1); return v is int?(int)v:-1; }

 public static List<Endpoint> Selectable(List<Endpoint> devices){
  var list=new List<Endpoint>();
  if(devices==null)return list;
  foreach(Endpoint d in devices){
   if(d==null||d.IsHandsFree||(d.Id??"").Length==0)continue;
   list.Add(d);
  }
  return list;
 }
 public static List<Endpoint> Selectable(){ return Selectable(Devices()); }
 public static Endpoint AirPods(List<Endpoint> devices){
  Endpoint best=null;
  if(devices==null)return null;
  foreach(Endpoint d in devices){
   if(d==null||!d.Active||!d.IsAirPods||d.IsHandsFree)continue;
   if(best==null||(d.Form==3&&best.Form!=3)||(d.Form==best.Form&&d.Text.Length<best.Text.Length))best=d;
  }
  return best;
 }
 public static Endpoint AirPods(){ return AirPods(Devices()); }
 public static Endpoint ResolveSpeakers(List<Endpoint> devices){
  Endpoint best=null;
  if(devices==null)return null;
  foreach(Endpoint d in devices){
   if(d==null||!d.Active||!d.IsRealtekSpeakers)continue;
   if(best==null||SpeakerScore(d)>SpeakerScore(best)||(SpeakerScore(d)==SpeakerScore(best)&&string.Compare(d.FullId,best.FullId,StringComparison.Ordinal)<0))best=d;
  }
  return best;
 }
 static int SpeakerScore(Endpoint d){ return (d.Form==1?2:0)+(Eq(d.Label,"Speakers")?1:0); }

 public static bool IsStremioProcess(string name){
  string n=BaseName(name);
  return n.Equals("stremio",StringComparison.OrdinalIgnoreCase)
   ||n.Equals("stremio-shell-ng",StringComparison.OrdinalIgnoreCase)
   ||n.Equals("stremio-runtime",StringComparison.OrdinalIgnoreCase);
 }
 public static string BrowserKind(string processName){
  string n=BaseName(processName);
  if(n.Length==0||n.IndexOf("webview",StringComparison.OrdinalIgnoreCase)>=0)return null;
  if(n.Equals("chrome",StringComparison.OrdinalIgnoreCase))return "chrome";
  if(n.Equals("msedge",StringComparison.OrdinalIgnoreCase))return "msedge";
  if(n.Equals("firefox",StringComparison.OrdinalIgnoreCase))return "firefox";
  return null;
 }
 static string BaseName(string processName){
  if(string.IsNullOrEmpty(processName))return "";
  string n=processName.Trim();
  int slash=n.LastIndexOf('\\');
  int slash2=n.LastIndexOf('/');
  if(slash2>slash)slash=slash2;
  if(slash>=0)n=n.Substring(slash+1);
  if(n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))n=n.Substring(0,n.Length-4);
  return n;
 }
 public static List<AppProcess> StremioProcesses(){ return Processes(true); }
 public static List<AppProcess> BrowserProcesses(){ return Processes(false); }
 static List<AppProcess> Processes(bool stremio){
  var list=new List<AppProcess>();
  Process[] all;
  try{ all=Process.GetProcesses(); }catch{ return list; }
  foreach(Process p in all){
   try{
    string kind=stremio?null:BrowserKind(p.ProcessName);
    if(stremio?!IsStremioProcess(p.ProcessName):kind==null)continue;
    string path="";
    try{ path=p.MainModule.FileName??""; }catch{ path=""; }
    if(stremio&&path.Length>0&&path.IndexOf("stremio",StringComparison.OrdinalIgnoreCase)<0)continue;
    list.Add(new AppProcess{Pid=p.Id,Name=stremio?p.ProcessName:kind,Path=path});
   }catch{ }
   finally{ p.Dispose(); }
  }
  return list;
 }
 public static List<string> InstalledStremio(){
  var found=new List<string>();
  string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  string[] roots=new[]{Path.Combine(local,"Programs","Stremio"),Path.Combine(local,"Programs","LNV","Stremio-4")};
  string[] names=new[]{"stremio-shell-ng.exe","stremio-runtime.exe","stremio.exe"};
  foreach(string root in roots){
   if(!Directory.Exists(root))continue;
   foreach(string name in names){ string file=Path.Combine(root,name); if(File.Exists(file))found.Add(file); }
  }
  return found;
 }

 static bool Known(string when){ return when==Startup||when==Loss||when==Reconnect||when==Explicit||when==Appear||when==Change||when==Fallback; }
 static bool HoldId(string when){ return when==Loss||when==Fallback; }
 static Choice Hold(string app,string reason,string ev,string retain){ return new Choice{App=app??"",Reason=reason,Event=ev??"",RetainId=retain??""}; }
 static bool Same(string a,string b){ return !string.IsNullOrEmpty(a)&&!string.IsNullOrEmpty(b)&&a.Equals(b,StringComparison.OrdinalIgnoreCase); }
 static bool Eq(string value,string expected){ return (value??"").Trim().Equals(expected,StringComparison.OrdinalIgnoreCase); }
 static bool Has(string value,string needle){ return (value??"").IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0; }
 static bool RealtekName(string name){ string t=(name??"").Trim(); return t.Equals("Realtek(R) Audio",StringComparison.OrdinalIgnoreCase)||t.Equals("Realtek\u00AE Audio",StringComparison.OrdinalIgnoreCase); }
 static bool IsSystemDefault(Endpoint d,string systemDefaultId){ return d!=null&&(Same(d.FullId,systemDefaultId)||Same(d.Id,systemDefaultId)); }
 static Endpoint FindId(List<Endpoint> devices,string id){
  if(devices==null||string.IsNullOrEmpty(id))return null;
  foreach(Endpoint d in devices) if(d!=null&&(Same(d.FullId,id)||Same(d.Id,id)))return d;
  return null;
 }
 static bool IsPlaybackAirPods(List<Endpoint> devices,string id){
  Endpoint d=FindId(devices,id);
  return d!=null&&d.IsAirPods&&!d.IsHandsFree;
 }
 static string EndName(Endpoint d){
  if(d.IsRealtekSpeakers&&Eq(d.Label,"Speakers"))return "Speakers ("+(d.Name??"").Trim()+")";
  return d.Text;
 }
 static Choice Pin(string when,Endpoint d,string reason){
  return new Choice{App="stremio",EndpointId=d.FullId,EndpointName=EndName(d),Reason=reason,CanApply=true,Event=when,RetainId=d.FullId};
 }
 static Choice Leak(string when,string reason,string retain,bool explicitOverride){
  return new Choice{App="stremio",Reason=when+": "+reason+" Not assigning the Windows default.",LeaksToDefault=true,Event=when,RetainId=retain??"",ExplicitOverride=explicitOverride};
 }

 public static Choice Protect(string selectedId,string explicitId,string phase,List<Endpoint> devices,string systemDefaultId){
  string when=(phase??"").Trim().ToLowerInvariant();
  if(!Known(when))return Hold("stremio","unknown protection phase",when,selectedId);
  if(devices==null)devices=new List<Endpoint>();
  if(when==Explicit&&string.IsNullOrEmpty(explicitId))return Hold("stremio","explicit endpoint is not an active render device",Explicit,selectedId);
  if(!string.IsNullOrEmpty(explicitId)){
   Endpoint chosen=FindId(devices,explicitId);
   if(chosen==null||!chosen.Active){
    if(when==Explicit)return Hold("stremio","explicit endpoint is not an active render device",Explicit,selectedId);
    return Leak(when,"explicit override is not active; keeping it and not moving Stremio",explicitId,true);
   }
   if(chosen.IsHandsFree){
    if(when==Explicit)return Hold("stremio","explicit endpoint is hands-free; not a playback target",Explicit,selectedId);
    return Leak(when,"explicit override is hands-free; refusing it and the Windows default",explicitId,true);
   }
   Choice pin=Pin(when,chosen,"explicit override");
   pin.ExplicitOverride=true;
   return pin;
  }
  Endpoint target=ResolveSpeakers(devices);
  Endpoint retained=FindId(devices,selectedId);
  bool retainOk=retained!=null&&retained.Active&&retained.IsRealtekSpeakers;
  if(HoldId(when)){
   if(retainOk)return Pin(when,retained,when+" reported but the selected endpoint is still active; keeping Stremio there");
   return Leak(when,"selected endpoint is not active ("+(selectedId??"")+"); keeping its id. Do not clear the persisted Stremio endpoint.",selectedId,false);
  }
  if(retainOk){
   bool same=IsSystemDefault(retained,systemDefaultId);
   string reason=when==Reconnect?"reconnect: pin Stremio to the retained Realtek speakers endpoint":when==Appear?"process appeared: pin Stremio to the retained Realtek speakers endpoint":when==Change?"device change: pin Stremio to the retained Realtek speakers endpoint":"startup: pin Stremio to the retained Realtek speakers endpoint";
   if(same)reason+="; pinning it even though it is the current Windows default";
   return Pin(when,retained,reason);
  }
  if(target!=null){
   bool same=IsSystemDefault(target,systemDefaultId);
   return Pin(when,target,same?"resolved Speakers (Realtek(R) Audio); pinning it even though it is the current Windows default":"resolved Speakers (Realtek(R) Audio)");
  }
  return Leak(when,"no active Realtek speakers endpoint; not assigning AirPods or another device",selectedId,false);
 }
 public static Choice ChooseStremio(bool explicitChange,string id,List<Endpoint> devices){
  if(explicitChange)return Protect("",id,Explicit,devices,null);
  return Protect(id??"","",Startup,devices,null);
 }
 public static Choice ChooseStremio(bool explicitChange,string id){ return ChooseStremio(explicitChange,id,Devices()); }

 static Choice BrowserChoice(string kind,bool stayOff,List<Endpoint> devices,string ev){
  if(stayOff)return new Choice{App=kind,Clear=true,CanApply=true,Reason="intentional PC disconnect; clear app preference so the browser follows the Windows default",Event=string.IsNullOrEmpty(ev)?Fallback:ev};
  Endpoint pods=AirPods(devices);
  if(pods==null)return new Choice{App=kind,Clear=true,CanApply=true,Reason="AirPods playback is not connected; clear app preference so the browser follows the Windows default",Event=ev??""};
  return new Choice{App=kind,EndpointId=pods.FullId,EndpointName=pods.Text,CanApply=true,Reason="connected AirPods for browser audio",Event=ev??""};
 }
 public static Plan Coordinate(string phase,bool stayOff,string selectedId,string explicitId,List<Endpoint> devices,string systemDefaultId){
  if(devices==null)devices=new List<Endpoint>();
  var plan=new Plan();
  plan.Stremio=Protect(selectedId,explicitId,phase,devices,systemDefaultId);
  if(stayOff&&plan.Stremio.ExplicitOverride&&IsPlaybackAirPods(devices,plan.Stremio.RetainId)){
   plan.Stremio.Clear=true;
   plan.Stremio.CanApply=true;
   plan.Stremio.LeaksToDefault=false;
   plan.Stremio.EndpointId="";
   plan.Stremio.EndpointName="";
   plan.Stremio.Reason="intentional PC disconnect; clear the AirPods pin and keep the explicit override";
   plan.Stremio.Event=Fallback;
  }
  string ev=plan.Stremio.Event??"";
  plan.Browsers=new[]{BrowserChoice("chrome",stayOff,devices,ev),BrowserChoice("msedge",stayOff,devices,ev),BrowserChoice("firefox",stayOff,devices,ev)};
  return plan;
 }
 public static Choice ForProcess(Plan plan,string processName){
  if(plan==null||string.IsNullOrEmpty(processName))return null;
  if(IsStremioProcess(processName))return plan.Stremio;
  string kind=BrowserKind(processName);
  if(kind==null||plan.Browsers==null)return null;
  for(int i=0;i<plan.Browsers.Length;i++) if(plan.Browsers[i]!=null&&plan.Browsers[i].App==kind)return plan.Browsers[i];
  return null;
 }

 public static string Limits(){
  return "Call Plan p = AppAudioRouting.Coordinate(phase, stayOff, savedId, explicitId, AppAudioRouting.Devices(), Audio.Current(0, 0)) on startup, appear, change, reconnect, fallback, and loss. stayOff is Routing.Blocked after Disconnect from this PC. Save savedId = p.RetainId after every call. When p.Stremio.ExplicitOverride, save explicitId = p.RetainId. Pass an empty explicitId to return to automatic Realtek speakers. An explicit event updates explicitId only when CanApply is true and Clear is false. Apply(choice, pids, AppAudioRouting.Confirm) only when CanApply is true. Never Apply a Stremio choice whose LeaksToDefault is true, and never clear that pin: new Stremio audio can leak to the Windows default until reconnect. A browser Clear, and a stay-off explicit AirPods Clear, pass IntPtr.Zero for that process only. For one new process, Apply(ForProcess(p, name), new[]{pid}, Confirm). Match stremio-shell-ng, stremio-runtime, and stremio. ffmpeg, ffprobe, and QtWebEngineProcess are not Stremio. Browsers are chrome, msedge, and firefox for the whole process. msedgewebview2 and any WebView2 name are excluded. Windows cannot pin a tab or a URL. Automatic Stremio needs an active render endpoint whose Name is Realtek(R) Audio or Realtek\u00AE Audio, and whose Label is Speakers or whose form factor is 1, and which is not Headphones. No machine endpoint id is hardcoded. The retained FullId wins while it is active. Loss and fallback keep that id when it is gone and do not adopt a different endpoint. Startup, appear, change, and reconnect adopt the current Realtek speakers endpoint when the retained id is inactive. Explicit overrides win, including AirPods, except hands-free. While stayOff is true, browsers are cleared and an explicit AirPods pin is cleared without forgetting RetainId. Other Stremio targets still apply. If that AirPods endpoint is already absent, the saved id cannot be recognized as AirPods. SetPersistedDefaultAudioEndpoint(uint processId, int flow, int role, IntPtr deviceId) is vtable slot 25 on IID ab3d4648-e242-459f-b02f-541c70306324: IUnknown 3, IInspectable 3, then the 19 EarTrumpet 21H2 stubs. GetPersistedDefaultAudioEndpoint is slot 26. ClearAllPersistedApplicationDefaultEndpoints is slot 27 and is not declared. Flow is 0. Roles are 0 and 1, not 2. The null clear and the setter were not executed here. Audio.Set(string id, int role) changes the system default and is never called. Apply does nothing unless confirm is change-this-app. outputs\\Build.ps1 does not compile this file.";
 }

 public static string Apply(Choice choice,int[] pids,string confirm){
  if(choice==null)return "not applied: no choice";
  if(choice.Clear){
   if(!choice.CanApply)return "not applied: "+choice.Reason;
   if(!Usable(pids))return "not applied: no process";
   string clearPlan="planned clear: "+choice.App+" follows Windows default";
   if(confirm!=Confirm)return clearPlan;
   if(!Win11())return "not applied: per-app routing factory is only used on Windows 11";
   return SetProcesses(pids,null,clearPlan,true);
  }
  if(choice.LeaksToDefault)return "not applied: refusing system default; "+choice.Reason;
  if(!choice.CanApply||string.IsNullOrEmpty(choice.EndpointId))return "not applied: "+choice.Reason;
  if(!Usable(pids))return "not applied: no process";
  string plan="planned: "+choice.App+" -> "+choice.EndpointName+" ("+choice.EndpointId+")";
  if(confirm!=Confirm)return plan;
  if(!Win11())return "not applied: per-app routing factory is only used on Windows 11";
  return SetProcesses(pids,choice.EndpointId,plan,false);
 }
 static bool Usable(int[] pids){
  if(pids==null)return false;
  foreach(int pid in pids)if(pid>0)return true;
  return false;
 }
 static bool Win11(){
  object build=Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuild","");
  int n; return int.TryParse(build as string,out n)&&n>=22000;
 }
 static string SetProcesses(int[] pids,string endpointId,string plan,bool clear){
  IntPtr className,factoryPtr;
  int hr=WindowsCreateString("Windows.Media.Internal.AudioPolicyConfig","Windows.Media.Internal.AudioPolicyConfig".Length,out className);
  if(hr<0)return "not applied: "+hr.ToString("X");
  Guid iid=typeof(PolicyFactory11).GUID;
  hr=RoGetActivationFactory(className,ref iid,out factoryPtr);
  WindowsDeleteString(className);
  if(hr<0||factoryPtr==IntPtr.Zero)return "not applied: factory "+hr.ToString("X");
  object unknown=Marshal.GetObjectForIUnknown(factoryPtr);
  Marshal.Release(factoryPtr);
  var factory=unknown as PolicyFactory11;
  if(factory==null)return "not applied: factory type";
  try{
   foreach(int pid in pids){
    if(pid<=0)continue;
    IntPtr endpoint=IntPtr.Zero;
    if(!clear){
     hr=WindowsCreateString(endpointId,endpointId.Length,out endpoint);
     if(hr<0)return "not applied: "+hr.ToString("X");
    }
    try{
     for(int role=0;role<=1;role++){
      comSets++;
      int set=factory.SetPersistedDefaultAudioEndpoint((uint)pid,0,role,endpoint);
      if(set<0)return "not applied: set "+set.ToString("X")+" after "+plan;
     }
    }finally{ if(endpoint!=IntPtr.Zero)WindowsDeleteString(endpoint); }
   }
  }finally{ Marshal.ReleaseComObject(factory); }
  return "applied: "+plan;
 }

 public static string Report(){
  List<Endpoint> devices=Devices();
  string currentId="", current="";
  try{
   currentId=Audio.Current(0,0);
   Endpoint match=FindId(devices,currentId);
   current=match==null?currentId:match.Text+" "+match.FullId;
  }catch(Exception ex){ current="unreadable "+ex.HResult.ToString("X"); }
  Plan plan=Coordinate(Startup,false,"","",devices,currentId);
  var lines=new List<string>();
  bool any=false;
  foreach(Endpoint d in devices){
   if(d.HasRealtekName&&d.IsRealtekSpeakers){ any=true; lines.Add((d.Active?"realtek speakers: ":"inactive realtek speakers: ")+EndName(d)+" "+d.FullId); }
   else if(d.HasRealtekName)lines.Add("realtek skipped: "+d.Label+" form "+d.Form+" "+d.FullId);
  }
  if(!any)lines.Add("realtek speakers: none");
  lines.Add("system output: "+current);
  lines.Add("stremio: "+plan.Stremio.Reason+(plan.Stremio.LeaksToDefault?" leak":""));
  lines.Add("retain: "+plan.RetainId);
  foreach(Choice b in plan.Browsers)lines.Add(b.App+": "+(b.Clear?"clear":b.EndpointId)+" "+b.Reason);
  lines.Add("stremio processes: "+StremioProcesses().Count);
  foreach(AppProcess p in StremioProcesses())lines.Add("pid "+p.Pid+" "+p.Name+" "+p.Path);
  foreach(string file in InstalledStremio())lines.Add("installed "+file);
  lines.Add("browser processes: "+BrowserProcesses().Count);
  return string.Join("\r\n",lines.ToArray());
 }

 public static string Check(){
  cases=0;
  var fail=new List<string>();
  int before=comSets;
  Endpoint speakers=Mk("spk","Realtek(R) Audio","Speakers",1,1);
  Endpoint second=Mk("b-spk","Realtek(R) Audio","Speakers",1,1);
  Endpoint first=Mk("a-spk","Realtek(R) Audio","Speakers",1,1);
  Endpoint phones=Mk("hp","Realtek(R) Audio","Headphones",1,3);
  Endpoint formOnly=Mk("form1","Realtek(R) Audio","",1,1);
  Endpoint labelOnly=Mk("lab","Realtek(R) Audio","Speakers",1,-1);
  Endpoint marked=Mk("mark","Realtek\u00AE Audio","Speakers",1,1);
  Endpoint sleepy=Mk("sleep","Realtek(R) Audio","Speakers",4,1);
  Endpoint digital=Mk("dig","Realtek(R) Audio","Digital Output",1,8);
  Endpoint plain=Mk("plain","Realtek Audio","Speakers",1,1);
  Endpoint lie=Mk("lie","Realtek(R) Audio","Speakers",1,3);
  Endpoint jack=Mk("jack","Realtek(R) Audio","Headphones",1,1);
  Endpoint tv=Mk("tv","NVIDIA High Definition Audio","WHD32M-1030",1,9);
  Endpoint pods=Mk("pods","Headset","Prestons Airpods - Find My",1,3);
  Endpoint hfp=Mk("hfp","Headset","Prestons Airpods - Find My Hands-Free",1,5);
  Endpoint bar=Mk("bar","Office Soundbar","Office Soundbar",1,1);
  var room=new List<Endpoint>{speakers,phones,tv,pods,hfp,bar,digital,plain,jack};
  string def=pods.FullId;
  if(!speakers.IsRealtekSpeakers||phones.IsRealtekSpeakers||lie.IsRealtekSpeakers||jack.IsRealtekSpeakers||plain.IsRealtekSpeakers||digital.IsRealtekSpeakers||bar.IsRealtekSpeakers||tv.IsRealtekSpeakers)fail.Add("realtek match");
  cases++;
  Expect(fail,"startup",Protect("","",Startup,room,def),speakers.FullId,true,false);
  Expect(fail,"phones only",Protect("","",Startup,new List<Endpoint>{phones,pods,tv},def),"",false,true);
  Expect(fail,"form 1",Protect("","",Startup,new List<Endpoint>{formOnly,phones,pods},def),formOnly.FullId,true,false);
  Expect(fail,"label speakers",Protect("","",Startup,new List<Endpoint>{labelOnly,digital,pods},def),labelOnly.FullId,true,false);
  Expect(fail,"trademark",Protect("","",Startup,new List<Endpoint>{marked,phones,pods},def),marked.FullId,true,false);
  Expect(fail,"asleep",Protect("","",Startup,new List<Endpoint>{sleepy,pods,tv},def),"",false,true);
  Expect(fail,"prefer label and form",Protect("","",Startup,new List<Endpoint>{formOnly,speakers,pods},def),speakers.FullId,true,false);
  var both=new List<Endpoint>{second,first,phones,pods};
  Expect(fail,"lower id",Protect("","",Startup,both,def),first.FullId,true,false);
  Expect(fail,"retained",Protect(second.FullId,"",Startup,both,def),second.FullId,true,false);
  Choice loss=Protect(second.FullId,"",Loss,new List<Endpoint>{first,pods,phones},def);
  Expect(fail,"loss",loss,"",false,true);
  if(loss.RetainId!=second.FullId||loss.EndpointId==first.FullId||loss.EndpointId.IndexOf("pods",StringComparison.OrdinalIgnoreCase)>=0)fail.Add("loss retain");
  cases++;
  if(loss.Reason.IndexOf("Windows default",StringComparison.Ordinal)<0||loss.Reason.IndexOf("keeping its id",StringComparison.Ordinal)<0)fail.Add("loss reason");
  cases++;
  Expect(fail,"loss still there",Protect(speakers.FullId,"",Loss,room,def),speakers.FullId,true,false);
  Expect(fail,"fallback holds",Protect(second.FullId,"",Fallback,new List<Endpoint>{first,pods},def),"",false,true);
  Expect(fail,"reconnect adopts",Protect(second.FullId,"",Reconnect,new List<Endpoint>{first,pods},def),first.FullId,true,false);
  Expect(fail,"reconnect same",Protect(speakers.FullId,"",Reconnect,room,def),speakers.FullId,true,false);
  Expect(fail,"appear",Protect("","",Appear,room,def),speakers.FullId,true,false);
  Expect(fail,"change retained",Protect(speakers.FullId,"",Change,room,speakers.FullId),speakers.FullId,true,false);
  Choice onDefault=Protect("","",Startup,room,speakers.FullId);
  Expect(fail,"pin current default",onDefault,speakers.FullId,true,false);
  if(onDefault.Reason.IndexOf("current Windows default",StringComparison.Ordinal)<0)fail.Add("default reason");
  cases++;
  Expect(fail,"explicit pods",Protect(speakers.FullId,pods.FullId,Explicit,room,def),pods.FullId,true,false);
  Choice saved=Protect(speakers.FullId,pods.FullId,Startup,room,def);
  Expect(fail,"saved override",saved,pods.FullId,true,false);
  if(!saved.ExplicitOverride||saved.RetainId!=pods.FullId)fail.Add("override flag");
  cases++;
  Expect(fail,"explicit tv",Protect("",tv.FullId,Explicit,room,def),tv.FullId,true,false);
  Expect(fail,"explicit phones",Protect("",phones.FullId,Explicit,room,def),phones.FullId,true,false);
  Expect(fail,"bad explicit",Protect(speakers.FullId,"",Explicit,room,def),"",false,false);
  Expect(fail,"inactive explicit",Protect("",sleepy.FullId,Explicit,new List<Endpoint>{sleepy,pods},def),"",false,false);
  Expect(fail,"hands-free explicit",Protect("",hfp.FullId,Explicit,room,def),"",false,false);
  Choice gone=Protect("",speakers.FullId,Startup,new List<Endpoint>{first,pods},def);
  Expect(fail,"missing override",gone,"",false,true);
  if(!gone.ExplicitOverride||gone.RetainId!=speakers.FullId||gone.EndpointId==first.FullId)fail.Add("missing override retain");
  cases++;
  Expect(fail,"stored pods",Protect(pods.FullId,"",Startup,room,def),speakers.FullId,true,false);
  Expect(fail,"no realtek",Protect(pods.FullId,"",Startup,new List<Endpoint>{pods,hfp,tv,phones},def),"",false,true);
  Choice unknown=Protect(speakers.FullId,"","nope",room,def);
  if(unknown.CanApply||unknown.LeaksToDefault||unknown.RetainId!=speakers.FullId)fail.Add("unknown phase");
  cases++;
  if(AirPods(room)==null||AirPods(room).Id!="pods")fail.Add("airpods pick");
  if(AirPods(new List<Endpoint>{hfp})!=null)fail.Add("hands-free accepted");
  cases++;
  bool sawSpeakers=false, sawHfp=false;
  foreach(Endpoint d in Selectable(room)){ if(d.Id=="spk")sawSpeakers=true; if(d.IsHandsFree)sawHfp=true; }
  if(!sawSpeakers||sawHfp)fail.Add("selectable");
  cases++;
  Plan plan=Coordinate(Startup,false,"","",room,def);
  if(plan.Browsers.Length!=3||plan.Browsers[0].App!="chrome"||plan.Browsers[1].App!="msedge"||plan.Browsers[2].App!="firefox")fail.Add("browser order");
  cases++;
  Expect(fail,"chrome",plan.Browsers[0],pods.FullId,true,false);
  if(plan.Browsers[0].Clear||plan.Browsers[1].EndpointId!=pods.FullId||plan.Browsers[2].EndpointId!=pods.FullId)fail.Add("browser pods");
  cases++;
  Plan away=Coordinate(Fallback,false,"","",new List<Endpoint>{speakers,tv},def);
  if(!away.Browsers[2].Clear||away.Browsers[2].EndpointId.Length>0||!away.Browsers[2].CanApply||away.Browsers[2].Reason.IndexOf("Windows default",StringComparison.Ordinal)<0)fail.Add("browser clear");
  cases++;
  Plan held=Coordinate(Fallback,true,speakers.FullId,"",room,def);
  Expect(fail,"stay off stremio",held.Stremio,speakers.FullId,true,false);
  if(!held.Browsers[0].Clear||held.Browsers[0].EndpointId.Length>0||held.Browsers[0].Reason.IndexOf("intentional",StringComparison.Ordinal)<0||held.Browsers[1].EndpointId.Length>0)fail.Add("stay off browsers");
  cases++;
  Plan budsHeld=Coordinate(Startup,true,"",pods.FullId,room,def);
  if(!budsHeld.Stremio.Clear||!budsHeld.Stremio.CanApply||budsHeld.Stremio.LeaksToDefault||budsHeld.Stremio.EndpointId.Length>0||budsHeld.RetainId!=pods.FullId||!budsHeld.Stremio.ExplicitOverride)fail.Add("stay off explicit");
  cases++;
  if(ForProcess(plan,"stremio-runtime.exe")!=plan.Stremio||ForProcess(plan,"Stremio-Shell-NG")!=plan.Stremio)fail.Add("stremio names");
  if(ForProcess(plan,"ffmpeg")!=null||ForProcess(plan,"QtWebEngineProcess")!=null||ForProcess(plan,"ffprobe.exe")!=null)fail.Add("helpers");
  if(BrowserKind("msedgewebview2")!=null||BrowserKind("MicrosoftEdgeWebView2.exe")!=null||ForProcess(plan,"msedgewebview2")!=null)fail.Add("webview");
  if(BrowserKind("chrome.exe")!="chrome"||BrowserKind(@"C:\Program Files\Mozilla Firefox\firefox.exe")!="firefox"||ForProcess(plan,"msedge")!=plan.Browsers[1])fail.Add("browser names");
  if(!IsStremioProcess("stremio"))fail.Add("legacy name");
  cases++;
  string limits=Limits();
  if(limits.IndexOf("change-this-app",StringComparison.Ordinal)<0||limits.IndexOf("WebView2",StringComparison.Ordinal)<0||limits.IndexOf("Realtek(R) Audio",StringComparison.Ordinal)<0||limits.IndexOf("vtable slot 25",StringComparison.Ordinal)<0||limits.IndexOf("Audio.Set",StringComparison.Ordinal)<0)fail.Add("limits");
  cases++;
  string planned=Apply(Protect(speakers.FullId,"",Startup,room,def),new[]{4242},null);
  if(!planned.StartsWith("planned:")||planned.IndexOf(speakers.FullId,StringComparison.Ordinal)<0)fail.Add("plan");
  cases++;
  string blocked=Apply(loss,new[]{4242},Confirm);
  if(!blocked.StartsWith("not applied:")||blocked.IndexOf("refusing system default",StringComparison.Ordinal)<0||comSets!=before)fail.Add("confirm bypass");
  cases++;
  string quiet=Apply(plan.Browsers[0],new[]{0},"plan");
  if(!quiet.StartsWith("not applied:")||comSets!=before)fail.Add("pid guard");
  cases++;
  string clearPlan=Apply(away.Browsers[0],new[]{4242},null);
  if(!clearPlan.StartsWith("planned clear:")||comSets!=before)fail.Add("clear plan");
  cases++;
  string stayPlan=Apply(budsHeld.Stremio,new[]{4242},"no");
  if(!stayPlan.StartsWith("planned clear:")||comSets!=before)fail.Add("stay plan");
  cases++;
  ExpectSignature(fail);
  if(comSets!=before)fail.Add("com called");
  return fail.Count==0?"ok "+cases:string.Join("; ",fail.ToArray());
 }
 static Endpoint Mk(string id,string name,string label,int state,int form){ return new Endpoint{Id=id,Name=name,Label=label,State=state,Form=form}; }
 static void Expect(List<string> fail,string name,Choice choice,string id,bool canApply,bool leak){
  cases++;
  if(choice==null){ fail.Add(name); return; }
  string got=choice.EndpointId??"";
  if(got!=id||choice.CanApply!=canApply||choice.LeaksToDefault!=leak)fail.Add(name+" got="+got+" can="+choice.CanApply+" leak="+choice.LeaksToDefault);
 }
 static void ExpectSignature(List<string> fail){
  cases++;
  MethodInfo[] methods=typeof(PolicyFactory11).GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly);
  Array.Sort(methods,delegate(MethodInfo a,MethodInfo b){ return a.MetadataToken.CompareTo(b.MetadataToken); });
  int setAt=-1, getAt=-1;
  for(int i=0;i<methods.Length;i++){
   if(methods[i].Name=="SetPersistedDefaultAudioEndpoint")setAt=i;
   if(methods[i].Name=="GetPersistedDefaultAudioEndpoint")getAt=i;
   if(methods[i].Name.IndexOf("ClearAll",StringComparison.OrdinalIgnoreCase)>=0)fail.Add("clear-all declared");
  }
  if(setAt!=22||SetterSlot!=setAt+3)fail.Add("set slot "+setAt);
  if(getAt!=23)fail.Add("get slot "+getAt);
  ParameterInfo[] p=typeof(PolicyFactory11).GetMethod("SetPersistedDefaultAudioEndpoint").GetParameters();
  if(p.Length!=4||p[0].ParameterType!=typeof(uint)||p[1].ParameterType!=typeof(int)||p[2].ParameterType!=typeof(int)||p[3].ParameterType!=typeof(IntPtr))fail.Add("set signature");
  MethodInfo audioSet=typeof(Audio).GetMethod("Set",BindingFlags.Public|BindingFlags.Static);
  ParameterInfo[] ap=audioSet==null?new ParameterInfo[0]:audioSet.GetParameters();
  if(ap.Length!=2||ap[0].ParameterType!=typeof(string)||ap[1].ParameterType!=typeof(int))fail.Add("Audio.Set signature");
 }

 [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr classId,ref Guid iid,out IntPtr factory);
 [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")] static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string source,int length,out IntPtr hstring);
 [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")] static extern int WindowsDeleteString(IntPtr hstring);
}

[ComImport, Guid("ab3d4648-e242-459f-b02f-541c70306324"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface PolicyFactory11 {
 [PreserveSig] int GetIids(out int count,out IntPtr iids);
 [PreserveSig] int GetRuntimeClassName(out IntPtr name);
 [PreserveSig] int GetTrustLevel(out int level);
 // 19 stubs. EarTrumpet IAudioPolicyConfigFactoryVariantFor21H2 lists these before Set.
 // Declared as IUnknown, so Set is C# index 22 and vtable slot 25. Do not insert a stub.
 [PreserveSig] int r0(); [PreserveSig] int r1(); [PreserveSig] int r2(); [PreserveSig] int r3();
 [PreserveSig] int r4(); [PreserveSig] int r5(); [PreserveSig] int r6(); [PreserveSig] int r7();
 [PreserveSig] int r8(); [PreserveSig] int r9(); [PreserveSig] int r10(); [PreserveSig] int r11();
 [PreserveSig] int r12(); [PreserveSig] int r13(); [PreserveSig] int r14(); [PreserveSig] int r15();
 [PreserveSig] int r16(); [PreserveSig] int r17(); [PreserveSig] int r18();
 [PreserveSig] int SetPersistedDefaultAudioEndpoint(uint processId,int flow,int role,IntPtr deviceId);
 [PreserveSig] int GetPersistedDefaultAudioEndpoint(uint processId,int flow,int role,out IntPtr deviceId);
}
