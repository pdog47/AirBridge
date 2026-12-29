using System;
using System.Globalization;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;

// Each target waits for a deliberate Space release and fresh tracker samples.
sealed class DesktopGuide:Form {
 readonly Rectangle[] screens=Screen.AllScreens.Select(s=>s.Bounds).ToArray();
 readonly string[] names={"CENTER","FAR LEFT","FAR RIGHT","TOP","BOTTOM","LEFT • TOP","LEFT • BOTTOM","RIGHT • TOP","RIGHT • BOTTOM"};
 readonly Label prompt=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter};
 readonly Stopwatch clock=Stopwatch.StartNew();
 readonly Queue<Tuple<long,double,double>> recent=new Queue<Tuple<long,double,double>>();
 public readonly double[] Values;
 int step;
 public bool Voice;
 public DesktopGuide(){
  Values=new double[screens.Length>1?20:8];
  FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  TopMost=true;ShowInTaskbar=false;Size=new Size(304,146);
  BackColor=Color.FromArgb(15,37,62);ForeColor=Color.White;
  Font=new Font("Segoe UI",11);Controls.Add(prompt);
  KeyUp+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();else if(e.KeyCode==Keys.Space)CapturePoint();};
  Shown+=(s,e)=>PlaceTarget();
 }
 void PlaceTarget(){
  var p=Screen.PrimaryScreen.Bounds;
  Values[6]=p.Left+p.Width/2;Values[7]=p.Top+p.Height/2;
  bool left=step==1||step==5||step==6,right=step==2||step==7||step==8;
  var b=step==0?p:left?screens.OrderBy(r=>r.Left).First():
   right?screens.OrderByDescending(r=>r.Right).First():
   step==3?screens.OrderBy(r=>r.Top).First():screens.OrderByDescending(r=>r.Bottom).First();
  if(Values.Length==20&&(left||right)){
   int i=left?8:14;
   Values[i+3]=b.Top;Values[i+4]=b.Bottom-1;Values[i+5]=b.Left+b.Width/2;
  }
  Location=new Point(left?b.Left:right?b.Right-Width:b.Left+(b.Width-Width)/2,
    step==3||step==5||step==7?b.Top:step==4||step==6||step==8?b.Bottom-Height:b.Top+(b.Height-Height)/2);
  recent.Clear();
  prompt.Text=(step+1)+" / "+(Values.Length==20?9:5)+"     "+names[step]+"\n\nTurn your head toward this target.\n"+
   (Voice?"Say “next point” or press Space.\nSay “cancel calibration” or press Esc.":"Hold steady, then press Space.\nEsc cancels");
 }
 void Trim(){
  while(recent.Count>0&&clock.ElapsedMilliseconds-recent.Peek().Item1>240)recent.Dequeue();
 }
 public void Sample(double turn,double pitch){
  Trim();recent.Enqueue(Tuple.Create(clock.ElapsedMilliseconds,turn,pitch));
 }
 public void CapturePoint(){
  Trim();
  if(recent.Count<4||clock.ElapsedMilliseconds-recent.Peek().Item1<120){
   prompt.Text=names[step]+"\nWaiting for AirPods motion.\n"+(Voice?"Say “next point” again.":"Press Space again.")+"\nEsc cancels";return;
  }
  double x=recent.Select(v=>v.Item2).OrderBy(v=>v).ElementAt(recent.Count/2);
  double y=recent.Select(v=>v.Item3).OrderBy(v=>v).ElementAt(recent.Count/2);
  if(step==0){Values[0]=x;Values[1]=y;}
  else if(step<=4)Values[step+1]=step<=2?x:y;
  else Values[step<=6?step+4:step+8]=y;
  if(Values.Length==20&&(step==1||step==2))Values[step==1?8:14]=y;
  if(++step==(Values.Length==20?9:5))DialogResult=DialogResult.OK;
  else PlaceTarget();
 }
}
struct Slot{public string prior,assigned;}
static class Copy{
 public const string Status="AirPods Pro   ·   Staying off this PC";
 public const string Held="This PC will not grab AirPods again until you choose Connect. Your iPhone may need AirPods selected by hand. Pairing is unchanged.";
 public const string Failed="Could not disconnect from this PC. Use Bluetooth settings if audio stays here. Pairing was not removed.";
 public const string Restored="Previous output or mic was not restored. Check Sound settings. Your iPhone may need AirPods selected by hand. Pairing is unchanged.";
 public static bool Claims(string s){
 string t=s.ToLower();
 foreach(string b in new[]{"success","handed","handoff","now on your","iphone has","back on your"})if(t.Contains(b))return true;
 return false;}}
static class Routing{
 public static bool MotionAvailable(bool blocked,string pods){return !blocked&&pods!=null;}
 public static bool PreserveDefaults(bool initialized,string pods,bool force){return !initialized&&pods!=null&&!force;}
 public static bool Blocked(bool stayOff){return stayOff;}
 // null want restores prior only while that role is still our assignment and prior is still listed.
 public static string Step(ref Slot slot,string current,string want,bool priorListed){
 if(want==null){
 string back=current==slot.assigned&&slot.prior!=null&&priorListed?slot.prior:null;
 slot.assigned=slot.prior=null;return back;}
 if(current==want)return null;
 if(current!=slot.assigned)slot.prior=current;
 slot.assigned=want;return want;}
#if AIRBRIDGE_TEST
 public static int SelfCheck(){
 int bad=0;
 var slot=new Slot{prior="speakers",assigned="pods"};
 if(Step(ref slot,"pods",null,true)!="speakers"||slot.prior!=null||slot.assigned!=null)UiFit.Miss(ref bad,"restore prior");
 slot=new Slot{prior="speakers",assigned="pods"};
 if(Step(ref slot,"yeti",null,true)!=null||slot.prior!=null||slot.assigned!=null)UiFit.Miss(ref bad,"leave a device the user already changed");
 slot=new Slot{prior="gone",assigned="pods"};
 if(Step(ref slot,"pods",null,false)!=null||slot.prior!=null||slot.assigned!=null)UiFit.Miss(ref bad,"skip a missing prior");
 slot=new Slot{prior=null,assigned=null};
 if(Step(ref slot,"pods",null,false)!=null)UiFit.Miss(ref bad,"no prior to restore");
 slot=new Slot{prior=null,assigned=null};
 if(Step(ref slot,"speakers","pods",false)!="pods"||slot.prior!="speakers"||slot.assigned!="pods")UiFit.Miss(ref bad,"remember displaced device");
 slot=new Slot{prior="speakers",assigned="pods"};
 if(Step(ref slot,"pods","pods",true)!=null||slot.prior!="speakers"||slot.assigned!="pods")UiFit.Miss(ref bad,"already on target");
 slot=new Slot{prior="speakers",assigned="pods"};
 if(Step(ref slot,"pods","yeti",true)!="yeti"||slot.prior!="speakers"||slot.assigned!="yeti")UiFit.Miss(ref bad,"keep original prior");
 if(!Blocked(true)||Blocked(false))UiFit.Miss(ref bad,"hold blocks routing");
 if(ConnectAudio.Reconnect!=0||ConnectAudio.Disconnect!=1||ConnectAudio.GetFlag!=1)UiFit.Miss(ref bad,"property ids");
 foreach(string s in new[]{Copy.Held,Copy.Failed,Copy.Restored,Copy.Status})if(Copy.Claims(s))UiFit.Miss(ref bad,"claims "+s);
 if(Copy.Held.IndexOf("iPhone")<0||Copy.Restored.IndexOf("iPhone")<0||Copy.Held.IndexOf("Pairing")<0||Copy.Failed.IndexOf("Pairing")<0)UiFit.Miss(ref bad,"guidance");
 if(Copy.Failed.IndexOf("Bluetooth")<0||Copy.Status.IndexOf("Staying off")<0)UiFit.Miss(ref bad,"status");
 return bad;}
#endif
}
#if AIRBRIDGE_TEST
static class UiFit{
 public static string Log=Path.Combine(Path.GetTempPath(),"airbridge-disconnect-test.txt");
 public static void Note(string s){File.AppendAllText(Log,s+"\r\n");}
 public static void Miss(ref int bad,string why){bad++;Note(why);}
 public static int Check(Control item){
 int n=0;var parent=item.Parent;
 if(item.Left<0||item.Top<0||item.Right>parent.ClientSize.Width+1||item.Bottom>parent.ClientSize.Height+1){n++;Note(item.Text+" outside "+item.Bounds+" parent "+parent.ClientSize);}
 foreach(Control other in parent.Controls){
 if(other==item||!other.Visible)continue;
 var r=Rectangle.Intersect(item.Bounds,other.Bounds);
 if(r.Width>1&&r.Height>1){n++;Note(item.Text+" hits "+other.GetType().Name+" '"+other.Text+"' "+other.Bounds);}}
 if(!(item is Label)&&item.PreferredSize.Width>item.Width+1){n++;Note(item.Text+" pref "+item.PreferredSize+" width "+item.Width);}
 var wrapped=TextRenderer.MeasureText(item.Text,item.Font,new Size(Math.Max(1,item.Width-8),int.MaxValue),TextFormatFlags.WordBreak);
 if(item is Label&&wrapped.Height>item.Height+2){n++;Note("text height "+wrapped.Height+" box "+item.Height+" "+item.Text);}
 return n;}}
#endif

class Bridge:Form { Home home; Macros macros;bool warned;int lastWear=-1;DateTime nextAttempt;
 void OpenMacros(){macros.Show();macros.WindowState=FormWindowState.Normal;macros.Activate();} Button connect;
 void OpenHome(){home.Show();home.WindowState=FormWindowState.Normal;home.Activate();}
 CheckBox automatic;
 Label sensor;
 Wear wear=new Wear();
 Popup popup;
 DateTime deadline,changed;
 bool routed;
 string routeSaved="",routeExplicit="";
 string routePath=Path.Combine(Application.StartupPath,"AirBridge.routing.txt");
 string budsPath=Path.Combine(Application.StartupPath,"AirBridge.buds.txt");
 StremioSessionGuard stremioGuard=new StremioSessionGuard();
 BudState budState=new BudState();
 bool routeBoot=true,hadSpeakers;
 int lastAppCount;
 Timer guardPoll=new Timer{Interval=StremioSessionGuard.PollMs};
 AppAudioRouting.Plan lastPlan;
 void OpenSettings(){Process.Start(offerBluetooth?"ms-settings:bluetooth":"ms-settings:sound");}
 void LoadRoutePrefs(){
 try{if(File.Exists(routePath)){var lines=File.ReadAllLines(routePath);if(lines.Length>0)routeSaved=lines[0]??"";if(lines.Length>1)routeExplicit=lines[1]??"";}}catch{}
 try{if(File.Exists(budsPath)){int m;if(int.TryParse(File.ReadAllText(budsPath).Trim(),out m)&&m>=0&&m<=2)budState.Mode=(BudListen)m;budState.Ready=true;if(budState.Mode==BudListen.SoloLeft||budState.Mode==BudListen.SoloRight){budState.ChosenSolo=budState.Mode;budState.HasSolo=true;}}}catch{}
 }
 void LoadMouseRange(){
 savedCalib=false;
 try{if(File.Exists(headMouseCalibPath)){var parts=File.ReadAllText(headMouseCalibPath).Split(',');double a,b,c,d;if(parts.Length>=4&&double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out a)&&double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out b)&&double.TryParse(parts[2],NumberStyles.Float,CultureInfo.InvariantCulture,out c)&&double.TryParse(parts[3],NumberStyles.Float,CultureInfo.InvariantCulture,out d)){savedCalib=true;savedRightMin=a;savedRightMax=b;savedPitchMin=c;savedPitchMax=d;}}}catch{}
 }
 void SaveRoutePrefs(){
 try{File.WriteAllLines(routePath,new[]{routeSaved??"",routeExplicit??""});}catch{}
 try{File.WriteAllText(budsPath,((int)budState.Mode).ToString());}catch{}
 }
 string RoutePhase(bool blocked,bool speakersActive,int appCount){
 if(routeBoot){routeBoot=false;hadSpeakers=speakersActive;lastAppCount=appCount;return AppAudioRouting.Startup;}
 if(blocked)return AppAudioRouting.Fallback;
 if(hadSpeakers&&!speakersActive){hadSpeakers=false;return AppAudioRouting.Loss;}
 if(!hadSpeakers&&speakersActive){hadSpeakers=true;return AppAudioRouting.Reconnect;}
 if(appCount>lastAppCount){lastAppCount=appCount;return AppAudioRouting.Appear;}
 lastAppCount=appCount;
 return AppAudioRouting.Change;
 }
 static int[] Pids(System.Collections.Generic.List<AppAudioRouting.AppProcess> list,string kind){
 if(list==null)return new int[0];
 var ids=new System.Collections.Generic.List<int>();
 foreach(var p in list)if(p!=null&&p.Pid>0&&(kind==null||string.Equals(p.Name,kind,StringComparison.OrdinalIgnoreCase)))ids.Add(p.Pid);
 return ids.ToArray();
 }
 void ApplyAppChoice(AppAudioRouting.Choice choice,int[] pids){
 if(choice==null||!choice.CanApply||pids==null||pids.Length==0)return;
 if(choice.LeaksToDefault)return;
 AppAudioRouting.Apply(choice,pids,AppAudioRouting.Confirm);
 }
 void ApplyAppRouting(){
 try{
 bool blocked=Routing.Blocked(stayOff);
 var devices=AppAudioRouting.Devices();
 var speakers=AppAudioRouting.ResolveSpeakers(devices);
 var stremio=AppAudioRouting.StremioProcesses();
 var browsers=AppAudioRouting.BrowserProcesses();
 int apps=stremio.Count+browsers.Count;
 string phase=RoutePhase(blocked,speakers!=null&&speakers.Active,apps);
 string sys="";try{sys=Audio.Current(0,0);}catch{}
 var plan=AppAudioRouting.Coordinate(phase,blocked,routeSaved,routeExplicit,devices,sys);
 lastPlan=plan;
 routeSaved=plan.RetainId??"";
 if(plan.Stremio!=null&&plan.Stremio.ExplicitOverride)routeExplicit=plan.RetainId??routeExplicit;
 ApplyAppChoice(plan.Stremio,Pids(stremio,null));
 if(plan.Browsers!=null)foreach(var b in plan.Browsers)if(b!=null)ApplyAppChoice(b,Pids(browsers,b.App));
 SaveRoutePrefs();
 GuardStremio(plan,devices);
 }catch{}}
 void GuardStremio(AppAudioRouting.Plan plan,System.Collections.Generic.List<AppAudioRouting.Endpoint> devices){
 try{
 var pods=AppAudioRouting.AirPods(devices);
 if(pods==null)return;
 bool allow=false;
 if(plan!=null&&plan.Stremio!=null)allow=StremioSessionGuard.AllowAirPods(plan.Stremio.Event,!plan.Stremio.Clear&&!string.IsNullOrEmpty(plan.Stremio.EndpointId)&&string.Equals(plan.Stremio.EndpointId,pods.FullId,StringComparison.OrdinalIgnoreCase));
 var sessions=stremioGuard.Capture(pods.FullId);
 var steps=stremioGuard.Evaluate(allow,pods.FullId,sessions);
 stremioGuard.Apply(steps,StremioSessionGuard.Confirm,new StremioSessionGuard.LiveSink(stremioGuard,pods.FullId));
 }catch{}}
 BudDevice[] BudDeviceList(Dictionary<string,string> outputs,Dictionary<string,string> inputs){
 var list=new System.Collections.Generic.List<BudDevice>();
 foreach(var kv in outputs){
 string n=kv.Value??"";
 list.Add(new BudDevice{Id=kv.Key,Name=n,Playback=true,Active=true,AirPods=n.IndexOf("airpod",StringComparison.OrdinalIgnoreCase)>=0,HandsFree=n.IndexOf("hands-free",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("hands free",StringComparison.OrdinalIgnoreCase)>=0});
 }
 foreach(var kv in inputs){
 string n=kv.Value??"";
 list.Add(new BudDevice{Id=kv.Key,Name=n,Playback=false,Active=true,AirPods=n.IndexOf("airpod",StringComparison.OrdinalIgnoreCase)>=0,HandsFree=n.IndexOf("hands-free",StringComparison.OrdinalIgnoreCase)>=0||n.IndexOf("hands free",StringComparison.OrdinalIgnoreCase)>=0});
 }
 return list.ToArray();
 }
 void ApplyBudPlan(BudPlan plan){
 if(plan==null||Routing.Blocked(stayOff))return;
 try{
 if(plan.Render==BudRender.UseStereo&&!string.IsNullOrEmpty(plan.RenderId)){
 var o=Audio.List(0);if(o.ContainsKey(plan.RenderId))Route(0,plan.RenderId,o);
 }
 if(plan.Capture==BudCapture.UseAirPods&&!string.IsNullOrEmpty(plan.CaptureId)){
 external=false;
 var i=Audio.List(1);if(i.ContainsKey(plan.CaptureId))Route(1,plan.CaptureId,i);
 }
 }catch{}
 }
 void SetListen(BudListen mode){
 try{
 var o=Audio.List(0);var i=Audio.List(1);
 var input=new BudInput{
  SetMode=true,Mode=mode,SessionActive=!Routing.Blocked(stayOff)&&routed,
  Devices=BudDeviceList(o,i),RenderNow=Audio.Current(0,0),CaptureNow=Audio.Current(1,0),
  Wear=battery.Count,WearKnown=battery.Count>=0,WearStable=BudModes.Settled(changed,DateTime.UtcNow),
  Auto=false
 };
 var plan=BudModes.Decide(budState,input);
 ApplyBudPlan(plan);
 SaveRoutePrefs();
 home.SyncListen(plan.Mode,plan.Note);
 }catch{
 home.SyncListen(mode,BudModes.Label(mode));
 }
 }
 async void DisconnectPc(){
 if(leaving)return;
 leaving=true;stayOff=true;offerBluetooth=false;
 try{
 bool restoreFailed=false;
 var o=Audio.List(0);var i=Audio.List(1);
 try{Route(0,null,o);}catch(Exception){restoreFailed=true;}
 try{Route(1,null,i);}catch(Exception){restoreFailed=true;}
 lastOut=null;lastMic=null;
 try{await System.Threading.Tasks.Task.Run(()=>ConnectAudio.Release());}
 catch(Exception ex){offerBluetooth=true;hint.Text=Copy.Failed+" ("+ex.HResult.ToString("X")+")";return;}
 hint.Text=restoreFailed?Copy.Restored:Copy.Held;
 ApplyAppRouting();
 }catch(Exception ex){offerBluetooth=true;hint.Text=Copy.Failed+" ("+ex.HResult.ToString("X")+")";}
 finally{leaving=false;try{RefreshAudio(false);}catch(Exception){}}
 }
 async void Connect(){
 if(leaving)return;
 stayOff=false;offerBluetooth=false;
 if(Audio.List(0).Values.Any(x=>x.ToLower().Contains("airpods"))){RefreshAudio(true);return;}
 if(DateTime.UtcNow<deadline)return;
 deadline=DateTime.UtcNow.AddSeconds(15);connect.Text="Connecting…";connect.Enabled=false;
 try{await System.Threading.Tasks.Task.Run(()=>ConnectAudio.Request(false));}
 catch(Exception ex){deadline=DateTime.MinValue;connect.Enabled=true;connect.Text="Retry connection";hint.Text="Could not connect. Check pairing and try again. ("+ex.HResult.ToString("X")+")";}
 }
 void Observe(int count,string text){
 if(battery.Count!=count)changed=DateTime.UtcNow;
 battery.Accept(count,text);
 if(routed&&count>0){string buds=text.Split(new[]{"Case"},StringSplitOptions.None)[0];
 if(System.Text.RegularExpressions.Regex.IsMatch(buds,@"\b(0|10)%")&&!warned){warned=true;tray.ShowBalloonTip(4000,"AirPods battery low",text,ToolTipIcon.Warning);}
 else if(!buds.Contains("–")&&!System.Text.RegularExpressions.Regex.IsMatch(buds,@"\b(0|10|20)%"))warned=false;}levels.Text=text;if(popup.Visible)popup.UpdateText(text);
 }
 void SensorTick(){
 macros.routed=routed;
 bool suspend=airGuide!=null||(macros.Handheld&&macros.HeadMouseOn);
 automatic.Enabled=!suspend;
 if(suspend){
  wear.Reset();macros.Wear(-1);lastWear=battery.Count;
  sensor.Text="Wear actions paused for Air Mouse";
  return;
 }
 if(battery.Count<0){lastWear=-1;macros.Wear(-1);}
 else if((DateTime.UtcNow-changed).TotalMilliseconds>=1200){
 if(!Routing.Blocked(stayOff)&&macros.reconnect.Checked&&battery.Count==2&&lastWear!=2&&lastOut==null&&DateTime.UtcNow>=nextAttempt){nextAttempt=DateTime.UtcNow.AddSeconds(45);Connect();}
 lastWear=battery.Count;macros.Wear(lastWear);}
 if(!automatic.Checked||!routed||battery.Count<0||macros.OwnWear)wear.Reset();
 else if((DateTime.UtcNow-changed).TotalMilliseconds>=1200)wear.Change(battery.Count);
 sensor.Text=macros.OwnWear?"Controlled by wear macros":!automatic.Checked?"Off":battery.Count<0?"Waiting for AirPods":new[]{"Both out","One in","Both in"}[battery.Count];
 if(wear.Note!="")sensor.Text+="  ·  "+wear.Note;
 }

 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint flags,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [STAThread]static void Main(){
#if AIRBRIDGE_TEST
 SetProcessDPIAware();Application.EnableVisualStyles();Environment.Exit(Probe());
#else
 if(UpdateInstaller.HandleHelper(Environment.GetCommandLineArgs()))return;
 using(var showHome=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\AirBridgeShowHome"))
 using(var single=new System.Threading.Mutex(false,@"Local\AirBridgeTray",out created)){
  if(!created){
   if(!Environment.GetCommandLineArgs().Contains("--tray"))showHome.Set();
   return;
  }
  UpdateInstaller.ShowPendingError();
  UpdateInstaller.Quiesce=QuiesceForUpdate;
  SetProcessDPIAware();Application.EnableVisualStyles();
  var app=new Bridge();
  using(var activation=new Timer{Interval=250}){
   activation.Tick+=(s,e)=>{if(!app.calibrating&&showHome.WaitOne(0))app.OpenHome();};
   activation.Start();
   Application.Run(app);
  }
 }
#endif
 }
 static void QuiesceForUpdate(){
  Bridge live=null;
  try{foreach(Form f in Application.OpenForms){var b=f as Bridge;if(b!=null)live=b;}}catch(Exception){}
  if(live!=null)live.Quiesce();
  else UpdateInstaller.StopBundledTracker();
 }
 void Quiesce(){
  try{poll.Stop();}catch(Exception){}
  try{guardPoll.Stop();}catch(Exception){}
  try{UnregisterDialHotkey();}catch(Exception){}
  try{UnregisterHeadMouseHotkey();}catch(Exception){}
  try{if(macros!=null)macros.StopHeadMouseQuiet();}catch(Exception){}
  try{SaveRoutePrefs();}catch(Exception){}
  try{if(headDial!=null){headDial.Dispose();headDial=null;}}catch(Exception){}
  try{if(macros!=null){macros.Dispose();macros=null;}}catch(Exception){}
  try{battery.Stop();}catch(Exception){}
  try{UpdateInstaller.StopBundledTracker();}catch(Exception){}
 }
 static bool created;
 const int dialHotId=782;
 const uint dialHotMods=0x0001|0x0002|0x4000;
 const int headMouseHotId=783;
 const uint headMouseHotMods=0x0001|0x0002|0x4000;
 HeadDialController headDial;
 bool headDialLive,dialHotkeyOn;
 IntPtr dialHwnd;
 bool headMouseHotkeyOn;
#if AIRBRIDGE_TEST
 Func<bool> headMouseHotkeyProbe;
#endif
 IntPtr headMouseHwnd;
 ToolStripMenuItem headMouseItem,airMouseItem,calibrateAirItem;
 ToolStripMenuItem calibrateItem;
 Timer calibrateTimer=new Timer{Interval=6000};
 bool calibrating;
 bool savedCalib;
 double savedRightMin,savedRightMax,savedPitchMin,savedPitchMax;
 string headMouseCalibPath {get{return Path.Combine(Application.StartupPath,"AirBridge.headmouse."+macros.MouseProfile+".txt");}}
 string trayBase="";
 NotifyIcon tray=new NotifyIcon();
 Timer poll=new Timer{Interval=1500};
 Battery battery=new Battery();
 Label status,levels,output,input,hint;
 Button pods,yeti,leave,sound;
 bool external=true,stayOff,offerBluetooth,leaving;
 string lastOut,lastMic;
 bool audioInitialized;
 string[,] prior=new string[2,3], assigned=new string[2,3];
 Color ink=Brand.Ink,blue=Brand.Accent;
 Label TextAt(string s,int y,int h,float size,bool bold){
 var l=new Label{Text=s,Bounds=new Rectangle(22,y,340,h),Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=ink,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};Controls.Add(l);return l;}
 Button Action(string text,int x,int y,int w,Action click){
 var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,37),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(218,242,231),ForeColor=ink,Cursor=Cursors.Hand};
 Brand.Round(b,18);b.FlatAppearance.BorderSize=0;b.FlatAppearance.BorderColor=Color.FromArgb(202,221,211);b.Click+=(s,e)=>click();Controls.Add(b);return b;}
 static Icon MakeIcon(){return new Icon(typeof(Brand).Assembly.GetManifestResourceStream("Pup.ico"));}
 public Bridge(){
 Text="AirBridge";Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.None;
 BackColor=Brand.Mist;FormBorderStyle=FormBorderStyle.None;
 ClientSize=new Size(384,518);StartPosition=FormStartPosition.Manual;TopMost=true;ShowInTaskbar=false;
 Brand.Title(this,22,2,159);Action("Home",213,14,94,OpenHome).BringToFront();popup=new Popup(ShowPanel);
 Action("×",320,14,42,Hide);
 status=TextAt("",58,28,11,true);levels=TextAt("",87,26,9,false);
 output=TextAt("",121,26,10,false);input=TextAt("",148,26,10,false);
 TextAt("Microphone",196,23,9,true);
 pods=Action("AirPods Pro",22,226,165,()=>{external=false;RefreshAudio(true);});
 yeti=Action("Yeti Orb",197,226,165,()=>{external=true;RefreshAudio(true);});
 hint=TextAt("",272,64,9,false);hint.AutoEllipsis=false;
 leave=Action("Disconnect from this PC",22,420,340,DisconnectPc);
 connect=Action("Connect",22,464,165,Connect);
 automatic=new SlideSwitch{Text="Automatic ear detection",Checked=true,Bounds=new Rectangle(22,344,330,30)};
 Controls.Add(automatic);sensor=TextAt("",376,36,9,false);
 var tick=new Timer{Interval=150};tick.Tick+=(s,e)=>SensorTick();
#if !AIRBRIDGE_TEST
 tick.Start();
#endif
 FormClosed+=(s,e)=>{tick.Stop();popup.Dispose();};
 sound=Action("Sound settings",197,464,165,OpenSettings);
 Icon=MakeIcon();LoadRoutePrefs();macros=new Macros(Icon,OpenHome);dialHwnd=Handle;headDial=new HeadDialController(this);macros.BindDial(headDial);macros.HeadMouseState=OnHeadMouseNotice;macros.HeadMouseHotkey=RegisterHeadMouseHotkey;home=new Home(Icon,Connect,DisconnectPc,()=>{external=true;RefreshAudio(true);},()=>{external=false;RefreshAudio(true);},automatic,OpenMacros,SetListen);home.SyncListen(budState.Mode,BudModes.Label(budState.Mode));tray.Icon=Icon;tray.Text=Text;
 home.StartTracking=macros.ToggleTracker;home.ToggleMouse=ToggleHeadMouse;
 home.SelectMode=SelectPointer;
 home.VoiceCommand=VoiceCommand;
 home.TapChanged=macros.SetTap;
 home.Calibrate=StartHeadMouseCalibration;home.OpenDial=ToggleHeadDial;
 home.Configure=macros.ConfigureMouse;home.ApplyPointer();
 home.RefreshMouse=()=>home.SyncMouse(macros.Tracking,macros.TrackerReady,macros.HeadMouseOn,calibrating,PointerNote());
 tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)ShowPanel();};
 var menu=new ContextMenuStrip();menu.Items.Add("Home",null,(s,e)=>OpenHome());menu.Items.Add("Gestures && macros",null,(s,e)=>OpenMacros());
 menu.Items.Add("Head Dial (Ctrl+Alt+D)",null,(s,e)=>ToggleHeadDial());menu.Items.Add("Head Dial demo",null,(s,e)=>OpenHeadDialDemo());
 headMouseItem=new ToolStripMenuItem("Head Mouse (off)");headMouseItem.ToolTipText="Opt-in for this run only. Ctrl+Alt+H stops Head Mouse.";headMouseItem.Click+=(s,e)=>ToggleMode(false);menu.Items.Add(headMouseItem);
 calibrateItem=new ToolStripMenuItem("Calibrate Head Mouse");calibrateItem.ToolTipText="Look all around your screen for a few seconds so Head Mouse learns your head range.";calibrateItem.Click+=(s,e)=>CalibrateMode(false);calibrateItem.Enabled=false;menu.Items.Add(calibrateItem);
 airMouseItem=new ToolStripMenuItem("Air Mouse (off)",null,(s,e)=>ToggleMode(true));menu.Items.Add(airMouseItem);
 calibrateAirItem=new ToolStripMenuItem("Calibrate Air Mouse",null,(s,e)=>CalibrateMode(true));menu.Items.Add(calibrateAirItem);
 calibrateTimer.Tick+=(s,e)=>FinishHeadMouseCalibration();
 menu.Items.Add("Connect AirPods",null,(s,e)=>{ShowPanel();Connect();});menu.Items.Add("Disconnect from this PC",null,(s,e)=>{ShowPanel();DisconnectPc();});menu.Items.Add("Preview connection popup",null,(s,e)=>{if(lastOut!=null)popup.ShowStatus(battery.Count<0?"Ready for audio":battery.Read());else ShowPanel();});menu.Items.Add("Check for updates",null,(s,e)=>Updates.Show(this));menu.Items.Add("Exit AirBridge",null,(s,e)=>Close());tray.ContextMenuStrip=menu;
 Brand.Round(this,24);Deactivate+=(s,e)=>Hide();Shown+=(s,e)=>{WindowTint.Attach(this,false);int v=2;DwmSetWindowAttribute(Handle,33,ref v,4);Position();};
 FormClosed+=(s,e)=>{poll.Stop();guardPoll.Stop();calibrateTimer.Stop();UnregisterDialHotkey();UnregisterHeadMouseHotkey();if(macros!=null){macros.StopHeadMouseQuiet();macros.Dispose();macros=null;}if(headDial!=null){headDial.Dispose();headDial=null;}home.Dispose();battery.Stop();tray.Visible=false;tray.Dispose();};
 using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
#if AIRBRIDGE_TEST
 return;
#endif
 tray.Visible=true;RegisterDialHotkey();battery.Update=(n,t)=>{try{BeginInvoke(new Action(()=>Observe(n,t)));}catch(InvalidOperationException){}};battery.Start();RefreshAudio(false);Position();Shown+=(s,e)=>BeginInvoke(new Action(()=>{Hide();if(!Environment.GetCommandLineArgs().Contains("--tray"))OpenHome();}));poll.Tick+=(s,e)=>RefreshAudio(false);poll.Start();
 guardPoll.Tick+=(s,e)=>{try{if(lastPlan!=null)GuardStremio(lastPlan,AppAudioRouting.Devices());}catch{}};guardPoll.Start();
 }
 protected override bool ProcessCmdKey(ref Message m,Keys key){if(key==Keys.Escape){Hide();return true;}return base.ProcessCmdKey(ref m,key);}
 protected override void WndProc(ref Message m){
  if(m.Msg==0x312&&m.WParam.ToInt32()==dialHotId){if(dialHotkeyOn)ToggleHeadDial();return;}
  if(m.Msg==0x312&&m.WParam.ToInt32()==headMouseHotId){if(headMouseHotkeyOn)StopHeadMouseAndRecenter();return;}
  base.WndProc(ref m);}
 protected override void OnHandleDestroyed(EventArgs e){UnregisterDialHotkey();UnregisterHeadMouseHotkey();base.OnHandleDestroyed(e);}
 void RegisterDialHotkey(){
  if(dialHotkeyOn)return;
  dialHwnd=Handle;
  dialHotkeyOn=RegisterHotKey(dialHwnd,dialHotId,dialHotMods,(uint)Keys.D);
  if(!dialHotkeyOn)ExplainDial("Ctrl+Alt+D is already in use. Open Head Dial from the tray menu.");}
 void UnregisterDialHotkey(){if(!dialHotkeyOn)return;UnregisterHotKey(dialHwnd,dialHotId);dialHotkeyOn=false;}
 bool RegisterHeadMouseHotkey(){
  if(headMouseHotkeyOn)return true;
#if AIRBRIDGE_TEST
  if(headMouseHotkeyProbe!=null)return headMouseHotkeyProbe();
#endif
  headMouseHwnd=Handle;
  headMouseHotkeyOn=RegisterHotKey(headMouseHwnd,headMouseHotId,headMouseHotMods,(uint)Keys.H);
  return headMouseHotkeyOn;}
 void UnregisterHeadMouseHotkey(){if(!headMouseHotkeyOn)return;UnregisterHotKey(headMouseHwnd,headMouseHotId);headMouseHotkeyOn=false;}
 bool airAudioGuard;
 void SelectPointer(bool air){
  if(calibrating||air==macros.Handheld)return;
  // Snapshot the default output before AirPods connection can claim it,
  // so calibrating or steering never steals the TV's audio.
  if(air&&!airAudioGuard){AudioGuard.Start();airAudioGuard=true;}
  if(!air&&airAudioGuard){AudioGuard.Stop();airAudioGuard=false;}
  macros.SelectPointer(air);
  notice=null;home.ShowMode(air);SyncHeadMouseUi();
 }
 void ToggleMode(bool air){
  if(calibrating)return;
  SelectPointer(air);ToggleHeadMouse();
 }
 void CalibrateMode(bool air){
  if(calibrating)return;
  SelectPointer(air);StartHeadMouseCalibration();
 }
 void ToggleHeadMouse(){
  if(macros==null||calibrating)return;
  if(macros.HeadMouseOn){macros.ToggleHeadMouse();SyncHeadMouseUi();return;}
  AirMouseMap air=null;
  if(macros.Handheld){
   if(!macros.LiveAirPods){ExplainHeadMouse("Start the WPods tracker for Air Mouse first.");return;}
   air=LoadAirMouse();
   if(air==null){ExplainHeadMouse("Calibrate Air Mouse first and choose the Left or Right AirPod. No saved bud profile matches this screen layout.");return;}
  }
  if(!RegisterHeadMouseHotkey()){ExplainHeadMouse("Ctrl+Alt+H is already in use. "+macros.PointerName+" stays off.");return;}
  if(headDial!=null&&headDial.IsOpen){headDial.Close();headDialLive=false;}
  if(macros.ToggleHeadMouse(air)){
   if(macros.AirPodsTracker){
    if(air==null)LoadGuide();
   }
   else{
    LoadMouseRange();
    if(savedCalib)macros.SetHeadMouseCalibration(savedRightMin,savedRightMax,savedPitchMin,savedPitchMax);
   }
  }else UnregisterHeadMouseHotkey();
  SyncHeadMouseUi();}
 string GuidePath {get{return Path.Combine(Application.StartupPath,"AirBridge.headmouse.desktop.txt");}}
 void LoadGuide(){
  try{
   var lines=File.ReadAllLines(GuidePath);
   if(lines.Length==2&&lines[0]==macros.LayoutKey&&macros.ApplyGuide(
    Array.ConvertAll(lines[1].Split(','),v=>double.Parse(v,CultureInfo.InvariantCulture))))return;
  }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}
  ExplainHeadMouse("Relative mode. Choose Calibrate Head Mouse to reach all screens.");
 }
 DesktopGuide activeGuide;
 AirMouseGuide airGuide;
 string AirPath {get{return Path.Combine(Application.StartupPath,"AirBridge.airmouse.txt");}}
 // Profile file: layout, desktop, active bud, then one line per bud
 // (L=... / R=...). A pre-0.17.1 profile never named its bud, so it is
 // ignored and calibration asks. The other bud's profile never applies.
 string[] AirLines(){
  try{
   var lines=File.ReadAllLines(AirPath);
   if(lines.Length>=3&&lines[0]==macros.LayoutKey&&
      lines[1]==SystemInformation.VirtualScreen.ToString())return lines;
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return null;
 }
 AirMouseMap LoadAirMouse(){
  var lines=AirLines();
  if(lines==null)return null;
  string active=lines[2].StartsWith("active=")?lines[2].Substring(7):"";
  if(active!="L"&&active!="R")return null;
  foreach(var line in lines)
   if(line.StartsWith(active+"=")){
    var map=AirMouseMap.Load(SystemInformation.VirtualScreen,line.Substring(2));
    if(map!=null)map.Origin=AirMouseMap.Target(Screen.PrimaryScreen.Bounds,0);
    return map!=null&&map.Bud==active[0]?map:null;
   }
  return null;
 }
 void SaveAirMouse(AirMouseGuide guide,string layout,Rectangle desktop){
  var kept=new System.Collections.Generic.List<string>();
  var old=AirLines();
  if(old!=null)foreach(var line in old)
   if((line.StartsWith("L=")||line.StartsWith("R="))&&!line.StartsWith(guide.Bud+"="))kept.Add(line);
  kept.Insert(0,"active="+guide.Bud);
  kept.Insert(0,desktop.ToString());
  kept.Insert(0,layout);
  kept.Add(guide.Bud+"="+guide.Data);
  File.WriteAllLines(AirPath,kept.ToArray());
 }
 void GuideAirMouse(){
  if(macros.HeadMouseOn)macros.StopHeadMouseAndRecenter();
  string layout=macros.LayoutKey;
  var desktop=SystemInformation.VirtualScreen;
  var monitors=Array.ConvertAll(Screen.AllScreens,display=>display.Bounds);
  char selected;
  calibrating=true;SyncHeadMouseUi();
  try{
   using(var picker=new BudPicker()){
    if(picker.ShowDialog(home.Visible?home:(Form)null)!=DialogResult.OK)return;
    selected=picker.Choice;
   }
  }finally{calibrating=false;SyncHeadMouseUi();}
  if(!macros.LiveAirPods||layout!=macros.LayoutKey)return;
  Func<bool> ready=()=>macros!=null&&macros.LiveAirPods&&layout==macros.LayoutKey;
  AudioGuard.Start();
  try{
  using(var guide=new AirMouseGuide(desktop,monitors,Screen.PrimaryScreen.Bounds,selected,ready)){
   calibrating=true;airGuide=guide;SyncHeadMouseUi();
   macros.SetGuideSample(guide.Sample);
   try{
    if(guide.ShowDialog()!=DialogResult.OK||!ready()){
     ExplainHeadMouse("Air Mouse calibration cancelled. Your previous profile is unchanged.");return;
    }
    try{
     SaveAirMouse(guide,layout,desktop);
     ExplainHeadMouse("Air Mouse calibrated for the "+guide.BudName+". Choose Enable Air Mouse and hold that bud to start pointing.");
    }catch(IOException){ExplainHeadMouse("Could not save Air Mouse calibration. Check folder permissions.");}
     catch(UnauthorizedAccessException){ExplainHeadMouse("Could not save Air Mouse calibration. Check folder permissions.");}
   }finally{
    airGuide=null;calibrating=false;
    if(macros!=null)macros.SetGuideSample(null);
    SyncHeadMouseUi();
   }
  }
  }finally{AudioGuard.Stop();}
 }
 void VoiceCommand(string word){
  if(!home.Listening)return;
  if(word=="stop listening"){
   if(airGuide!=null)airGuide.Close();
   if(activeGuide!=null)activeGuide.Close();
   home.StopListening();ApplyTrayText();return;
  }
  if(airGuide!=null){
   if(word=="next point")airGuide.CapturePoint();
   if(word=="cancel calibration")airGuide.Close();
   return;
  }
  if(activeGuide!=null){
   if(word=="next point")activeGuide.CapturePoint();
   if(word=="cancel calibration")activeGuide.Close();
   return;
  }
  if(calibrating)return;
  switch(word){
   case "click":macros.SayClick();break;
   case "start tracker":if(!macros.Tracking&&macros.TrackerReady)macros.ToggleTracker();break;
   case "calibrate screens":if(macros.AirPodsTracker)StartHeadMouseCalibration();break;
   case "start mouse":if(!macros.HeadMouseOn)ToggleHeadMouse();break;
   case "stop mouse":StopHeadMouseAndRecenter();break;
  }
 }
 void GuideDesktop(){
  if(macros.HeadMouseOn)macros.StopHeadMouseAndRecenter();
  calibrating=true;SyncHeadMouseUi();
  string layout=macros.LayoutKey;
  using(var guide=new DesktopGuide{Voice=home.Listening}){
   activeGuide=guide;
   macros.SetGuideSample((yaw,pitch,roll)=>guide.Sample(roll-yaw,pitch));
   try{
    if(guide.ShowDialog()!=DialogResult.OK)return;
    if(layout!=macros.LayoutKey||!macros.AirPodsTracker||!macros.ApplyGuide(guide.Values)){
     MessageBox.Show("Calibration was not applied. Turn your head distinctly to both sides and look up and down. Retry with the tracker connected.","AirBridge");return;
    }
    try{
     File.WriteAllLines(GuidePath,new[]{layout,string.Join(",",Array.ConvertAll(guide.Values,v=>v.ToString("R",CultureInfo.InvariantCulture)))});
     ExplainHeadMouse("Desktop calibrated. Enable Head Mouse on Home.");
    }catch(Exception){ExplainHeadMouse("Calibration could not be saved. Check folder permissions.");}
   }finally{activeGuide=null;macros.SetGuideSample(null);calibrating=false;SyncHeadMouseUi();}
  }
 }
 void StartHeadMouseCalibration(){
  if(macros==null)return;
  if(calibrating)return;
  string why;
  if(macros.Handheld&&macros.LiveAirPods&&!macros.HasFreshMotion){
   ExplainHeadMouse("Waiting for motion. Check whether the AirPod is still tracking out of your ear.");return;
  }
  if(!macros.CanStartHeadMouse(out why)){ExplainHeadMouse(why);return;}
  if(macros.Handheld){
   if(!macros.LiveAirPods){ExplainHeadMouse("Use the live WPods tracker to calibrate Air Mouse.");return;}
   GuideAirMouse();return;
  }
  if(macros.AirPodsTracker){GuideDesktop();return;}
  if(!macros.BeginHeadMouseCalibration()){ExplainHeadMouse("Calibration could not start.");return;}
  calibrating=true;SyncHeadMouseUi();
  ExplainHeadMouse("Look all around your screen now - left edge, right edge, top, bottom. The result arrives in a few seconds.");
  calibrateTimer.Stop();calibrateTimer.Start();}
 void FinishHeadMouseCalibration(){
  calibrateTimer.Stop();
  if(!calibrating)return;
  calibrating=false;
  bool ok;
  try{ok=macros.EndHeadMouseCalibration();}catch{ok=false;}
  if(ok){
   double rMin,rMax,pMin,pMax;
   if(macros.GetHeadMouseCalibration(out rMin,out rMax,out pMin,out pMax)){
    savedCalib=true;savedRightMin=rMin;savedRightMax=rMax;savedPitchMin=pMin;savedPitchMax=pMax;
    try{File.WriteAllText(headMouseCalibPath,string.Format(CultureInfo.InvariantCulture,"{0:R},{1:R},{2:R},{3:R}",rMin,rMax,pMin,pMax));}catch{}
   }
   ExplainHeadMouse("Calibrated. Edge-to-edge head travel now reaches the whole screen.");
  }else{
   ExplainHeadMouse("Not enough travel captured. Look wider across your screen, then calibrate again.");
  }
  SyncHeadMouseUi();}
 void StopHeadMouseAndRecenter(){
  if(macros==null)return;
  macros.StopHeadMouseAndRecenter();SyncHeadMouseUi();}
 void OnHeadMouseNotice(bool on,string note){
  if(!on)UnregisterHeadMouseHotkey();
  SyncHeadMouseUi();
  if(!string.IsNullOrEmpty(note))ExplainHeadMouse(note);}
 void SyncHeadMouseUi(){
  bool on=macros!=null&&macros.HeadMouseOn;
  bool air=on&&macros.Handheld;
  if(airMouseItem!=null){airMouseItem.Enabled=!calibrating;airMouseItem.Checked=air;airMouseItem.Text=air?"Air Mouse (on)":"Air Mouse (off)";}
  if(calibrateAirItem!=null)calibrateAirItem.Enabled=!calibrating;
  if(headMouseItem!=null){headMouseItem.Enabled=!calibrating;headMouseItem.Checked=on&&!air;headMouseItem.Text=on&&!air?"Head Mouse (on)":"Head Mouse (off)";}
  if(calibrateItem!=null)calibrateItem.Enabled=!calibrating;
  ApplyTrayText();}
 void ApplyTrayText(){
  if(tray==null)return;
  string text=trayBase??"";if(macros!=null&&macros.HeadMouseOn)text+=" • "+macros.PointerName+" on";
  if(text.Length>63)text=text.Substring(0,63);
  if(home!=null&&home.Listening)text="Mic on • "+text.Substring(0,Math.Min(54,text.Length));
  tray.Text=text;}
 string notice;
 DateTime noticeUntil;
 string PointerNote(){
  return notice!=null&&DateTime.UtcNow<noticeUntil?notice:macros.TrackerNote;
 }
 void ExplainHeadMouse(string text){
  if(macros!=null&&macros.Handheld){text=text.Replace("Head Mouse","Air Mouse");notice=text;noticeUntil=DateTime.UtcNow.AddSeconds(5);}
  try{if(tray!=null&&tray.Visible)tray.ShowBalloonTip(4500,macros==null?"AirBridge":macros.PointerName,text,ToolTipIcon.Info);}catch(Exception){}
  if(macros!=null)macros.ShowDialNote(text);}
 void ToggleHeadDial(){
  if(!ToggleHeadDialCore())return;
  string note=macros==null?null:macros.LiveDialStatus();
  if(note!=null)ExplainDial(note);}
 internal bool ToggleHeadDialCore(){
  if(headDial==null||calibrating)return false;
  if(macros!=null&&macros.HeadMouseOn){ExplainDial("Turn off "+macros.PointerName+" before opening Head Dial.");return false;}
  bool wasLive=headDialLive&&headDial.IsOpen;
  headDial.ToggleLive();
  if(wasLive&&!headDial.IsOpen){headDialLive=false;return false;}
  headDialLive=headDial.IsOpen;
  return headDialLive;}
 void OpenHeadDialDemo(){
  if(headDial==null||calibrating)return;
  if(macros!=null&&macros.HeadMouseOn){ExplainDial("Turn off "+macros.PointerName+" before opening Head Dial demo.");return;}
  headDial.OpenDemo();headDialLive=false;}
 void ExplainDial(string text){
  try{if(tray!=null&&tray.Visible)tray.ShowBalloonTip(4500,"Head Dial",text,ToolTipIcon.Info);}catch(Exception){}
  if(macros!=null)macros.ShowDialNote(text);}
 void Position(){var a=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(a.Right-Width-12,a.Bottom-Height-12);}
 void ShowPanel(){Position();Show();Activate();}
 static string Find(Dictionary<string,string> list,string pattern){
 return list.Where(p=>p.Value.IndexOf(pattern,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(p=>p.Value.Length).Select(p=>p.Key).FirstOrDefault();}
 void Route(int f,string id,Dictionary<string,string> list){
 for(int r=0;r<3;r++){
 string current=Audio.Current(f,r);
 var slot=new Slot{prior=prior[f,r],assigned=assigned[f,r]};
 string set=Routing.Step(ref slot,current,id,slot.prior!=null&&list.ContainsKey(slot.prior));
 prior[f,r]=slot.prior;assigned[f,r]=slot.assigned;
 if(set!=null)Audio.Set(set,r);
 }}
 static string EndpointName(Dictionary<string,string> list,int f){string name;return list.TryGetValue(Audio.Current(f,0),out name)?name:"Unavailable";}
 void RefreshAudio(bool force){
 try{
 var o=Audio.List(0);var i=Audio.List(1);
 string a=Find(o,"airpods"),m=Find(i,"airpods"),y=Find(i,"yeti orb");
 if(a==null)external=true;
 string target=external?y:m;
 bool blocked=Routing.Blocked(stayOff);
 bool connected=!blocked&&a!=null&&lastOut==null;
 macros.AirPodsConnected=Routing.MotionAvailable(blocked,a);
 // Opening the pointer with an existing connection must respect the user's mixer.
 bool preserve=Routing.PreserveDefaults(audioInitialized,a,force);
 audioInitialized=true;
 if(!blocked&&!preserve&&(force||lastOut!=a))Route(0,a,o);
 if(!blocked&&!preserve&&(force||connected||target!=lastMic))Route(1,target,i);
 if(!blocked){lastOut=a;lastMic=target;}
 if(blocked){status.Text=Copy.Status;status.ForeColor=ink;connect.Enabled=!leaving;connect.Text="Connect";}
 else{
 status.Text=a==null?"AirPods Pro   ·   Disconnected":"AirPods Pro   ·   Connected";
 status.ForeColor=a==null?ink:Color.SeaGreen;
 if(a!=null){connect.Enabled=true;connect.Text="Use AirPods";deadline=DateTime.MinValue;}
 else if(DateTime.UtcNow>=deadline){connect.Enabled=true;connect.Text=deadline==DateTime.MinValue?"Connect":"Try again";}
 hint.Text=a==null?"Put your AirPods in, then choose Connect.":external?"Yeti preferred for stereo. AirPods mic is optional for this connection.":"Playback switches to mono when an app uses the AirPods microphone.";}
 if(leaving)connect.Enabled=false;
 battery.Check();levels.Text=battery.Read();routed=a!=null&&Audio.Current(0,0)==a;
 leave.Enabled=a!=null&&!leaving;leave.Text="Disconnect from this PC";output.Text="Output    "+EndpointName(o,0);input.Text="Input        "+EndpointName(i,1);
 pods.Enabled=!blocked&&a!=null&&m!=null;yeti.Enabled=!blocked&&y!=null;
 string actual=Audio.Current(1,0);
 pods.BackColor=actual==m?blue:Color.White;pods.ForeColor=actual==m?Color.White:ink;
 yeti.BackColor=actual==y?blue:Color.White;yeti.ForeColor=actual==y?Color.White:ink;
 sound.Text=offerBluetooth?"Bluetooth settings":"Sound settings";
 trayBase="AirBridge • "+(blocked?"Staying off":a==null?"Disconnected":actual==m?"AirPods mic":actual==y?"Yeti Orb":"Connected");SyncHeadMouseUi();
 home.Sync(status.Text,levels.Text,output.Text,input.Text,sensor.Text,Audio.Current(0,0),blocked?hint.Text:"",connect,leave,yeti,pods,offerBluetooth);if(!routed)wear.Reset();if(connected)popup.ShowStatus(battery.Count<0?"Ready for audio":battery.Read());
 ApplyAppRouting();
 }catch(Exception ex){hint.Text="Audio unavailable ("+ex.HResult.ToString("X")+"). Check Sound settings.";}}
#if AIRBRIDGE_TEST
 static int ModuleChecks(){
 int bad=0;
 string ar=AppAudioRouting.Check();
 if(ar==null||!ar.StartsWith("ok ")){bad++;UiFit.Note("AppAudioRouting "+ar);}
 string sg=StremioSessionGuard.Check();
 if(sg==null||!sg.StartsWith("ok ")){bad++;UiFit.Note("StremioSessionGuard "+sg);}
 bad+=BudModes.SelfCheck();
 var nods=new DirectionalNods();
 if(nods.Push(0,0,0,0)!=-1){bad++;UiFit.Note("DirectionalNods center");}
 if(nods.Push(300,0,-25,0)!=-1){bad++;UiFit.Note("DirectionalNods peak hold");}
 if(nods.Push(600,0,0,0)!=-1){bad++;UiFit.Note("DirectionalNods return");}
 int down=nods.Push(2000,0,0,0);
 if(down!=DirectionalNods.Down){bad++;UiFit.Note("DirectionalNods down got "+down);}
 return bad;}
#if AIRBRIDGE_TEST
 internal int CheckHeadMouseHotkey(){
  int bad=0;
  headMouseHotkeyProbe=()=>false;
  try{
   if(headMouseHotkeyOn)UiFit.Miss(ref bad,"ctrl alt h registered before head mouse is on");
   bool dialOpen=headDial!=null&&headDial.IsOpen;
   ToggleHeadMouse();
   if(macros!=null&&macros.HeadMouseOn)UiFit.Miss(ref bad,"head mouse enabled when ctrl alt h failed");
   if(headMouseHotkeyOn)UiFit.Miss(ref bad,"failed ctrl alt h left the hotkey armed");
   if(headDial!=null&&headDial.IsOpen!=dialOpen)UiFit.Miss(ref bad,"failed ctrl alt h changed head dial");
  }finally{headMouseHotkeyProbe=null;UnregisterHeadMouseHotkey();}
  try{
   if(!RegisterHeadMouseHotkey()||!headMouseHotkeyOn)UiFit.Miss(ref bad,"ctrl alt h did not register for head mouse");
  }finally{UnregisterHeadMouseHotkey();}
  if(headMouseHotkeyOn)UiFit.Miss(ref bad,"ctrl alt h stayed registered while head mouse is off");
  return bad;}
#endif
 static int Probe(){
 File.WriteAllText(UiFit.Log,"");
 int bad=Routing.SelfCheck()+Updates.SelfCheck()+ModuleChecks();
 var bridge=new Bridge();
 try{
 bad+=UiFit.Check(bridge.leave);
 bad+=UiFit.Check(bridge.connect);
 bad+=UiFit.Check(bridge.sound);
 bridge.sound.Text="Bluetooth settings";bad+=UiFit.Check(bridge.sound);
 bridge.hint.Text=Copy.Held;bad+=UiFit.Check(bridge.hint);
 bridge.hint.Text=Copy.Failed+" (0x80070057)";bad+=UiFit.Check(bridge.hint);
 bridge.hint.Text=Copy.Restored;bad+=UiFit.Check(bridge.hint);
 bad+=bridge.home.CheckLayout();
 bad+=bridge.macros.CheckLayout();
 if(bridge.leave.Text!="Disconnect from this PC")UiFit.Miss(ref bad,"button text");
 if(Updates.Current!="0.17.16")UiFit.Miss(ref bad,"version");
 bad+=UpdateInstaller.SelfCheck();
 bad+=DirectionalNodsTests.Run();
 bad+=HeadMouseMotionTests.Run();
 bad+=HeadMouseTiltTests.Run();
 bad+=HeadMouseControllerTests.Run();
 bad+=AirMouseTests.Run();
 if(!Routing.MotionAvailable(false,"pods")||Routing.MotionAvailable(true,"pods")||Routing.MotionAvailable(false,null))
  UiFit.Miss(ref bad,"tracker availability follows connection");
 if(!Routing.PreserveDefaults(false,"pods",false)||Routing.PreserveDefaults(false,"pods",true)||Routing.PreserveDefaults(true,"pods",false))
  UiFit.Miss(ref bad,"preserve audio defaults on startup only");
 bad+=HeadDialLive.CheckHotkey(bridge);
 bad+=bridge.CheckHeadMouseHotkey();
 if(bridge.macros!=null)bad+=bridge.macros.CheckHeadMouseSafety();
 }finally{
 try{bridge.tray.Visible=false;}catch(Exception){}
 try{bridge.guardPoll.Stop();}catch(Exception){}
 try{bridge.home.Dispose();}catch(Exception){}
 try{bridge.macros.Dispose();}catch(Exception){}
 try{if(bridge.headDial!=null){bridge.headDial.Dispose();bridge.headDial=null;}}catch(Exception){}
 try{bridge.Dispose();}catch(Exception){}}
 UiFit.Note("bad="+bad);
 try{Console.WriteLine(File.ReadAllText(UiFit.Log));}catch(Exception){}
 return bad;}
#endif
}








