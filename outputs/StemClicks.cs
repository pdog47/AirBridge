using Windows.Devices.Enumeration;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Media.Core;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Windows may deliver media commands from the stem or other devices.
// During calibration these commands must never synthesize mouse clicks.
enum StemAction { None, Left, Right, Middle }

// Pure decision logic, kept apart from the hook so tests can drive it.
// A keydown counts once: repeats while the key is held and fresh presses
// inside the debounce window are ignored.
sealed class StemDecider {
 public const int PlayPause=0xB3,NextTrack=0xB0,PrevTrack=0xB1;
 public const long DebounceMs=250;
 readonly long[] last={-1000,-1000,-1000};
 readonly bool[] down=new bool[3];
 static int Slot(int vk){
  return vk==PlayPause?0:vk==NextTrack?1:vk==PrevTrack?2:-1;
 }
 public static int AppCommand(long param){
  int code=(int)((param>>16)&0xfff);
  switch(code){
   case 14:case 46:case 47:return PlayPause;
   case 11:return NextTrack;
   case 12:return PrevTrack;
   default:return 0;
  }
 }
 public static bool IsMedia(int vk){return Slot(vk)>=0;}
 public StemAction Push(int vk,bool isDown,long now){
  int slot=Slot(vk);
  if(slot<0)return StemAction.None;
  if(!isDown){down[slot]=false;return StemAction.None;}
  if(down[slot]||now-last[slot]<DebounceMs)return StemAction.None;
  down[slot]=true;
  return Command(vk,now);
 }
 public StemAction Command(int vk,long now){
  int slot=Slot(vk);
  if(slot<0||now-last[slot]<DebounceMs)return StemAction.None;
  last[slot]=now;
  return slot==0?StemAction.Left:slot==1?StemAction.Right:StemAction.Middle;
 }
 public void Reset(){
  for(int i=0;i<3;i++){down[i]=false;last[i]=-1000;}
 }
}

static class StemClicks {
 const int WH_KEYBOARD_LL=13;
 const uint LLKHF_UP=0x80;
 delegate IntPtr HookProc(int code,IntPtr wParam,IntPtr lParam);
 [StructLayout(LayoutKind.Sequential)]
 struct KBDLLHOOKSTRUCT {
  public uint vkCode,scanCode,flags,time;
  public IntPtr dwExtraInfo;
 }
 [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id,HookProc proc,IntPtr module,uint threadId);
 [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
 [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr wParam,IntPtr lParam);
 [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
 [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extraInfo);

 static readonly StemDecider decider=new StemDecider();
 static readonly HookProc proc=OnKey;
 static IntPtr hook;


 static readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
 static StemSession session;
 static Func<bool> ready;
 public static Action<bool> RequestReports;

 internal static void LogTracker(string line){Log(line);}
 internal static int Reports {get;private set;}
 internal static string LastPress {get;private set;}
 internal static string PressName(string line){
  switch(line){
   case "stem:1":return "Single";
   case "stem:2":return "Double";
   case "stem:3":return "Triple";
   case "stem:4":return "Long";
   default:return "";
  }
 }
 internal static int DirectKey(string line){
  return line=="stem:1"?StemDecider.PlayPause:line=="stem:2"?StemDecider.NextTrack:line=="stem:3"?StemDecider.PrevTrack:0;
 }
 public static void Report(string line){
  if(ready==null)return;
  if(line=="stem:on"||line=="stem:off"||line.StartsWith("stem:wear:")||
     line.StartsWith("stem:last-wear:")||line.StartsWith("stem:control:")||
     line.StartsWith("stem:report:")){Log(line);return;}
  string name=PressName(line);
  if(name!=""){Reports++;LastPress=name;}
  if(line=="stem:4"){Log("Direct long press (no mouse action)");return;}
  int key=DirectKey(line);
  if(key==0)return;
  var action=decider.Command(key,clock.ElapsedMilliseconds);
  Log("Direct "+line+" action="+action);
  if(action!=StemAction.None)Click(action);
 }
 #if AIRBRIDGE_TEST
 internal static bool TestDirectCapture(){
  int captured=0;
  ready=()=>true;capture=()=>captured++;decider.Reset();Reports=0;
  try{
   Report("stem:1");Report("stem:2");Report("stem:3");Report("stem:4");
   return captured==1&&Reports==4&&LastPress=="Long";
  }finally{capture=null;ready=null;Reports=0;LastPress="";decider.Reset();}
 }
#endif
 static Action capture;
 public static bool Start(Control owner,Func<bool> active,Action onCapture=null){
#if AIRBRIDGE_TEST
  return true;
#else
  Stop();
  Reports=0;LastPress="";earStatus="";ready=active;capture=onCapture;
  if(RequestReports!=null)RequestReports(true);
  var handle=owner.Handle;
  try{session=new StemSession(owner);Log("Bluetooth session on");}
  catch(Exception e){Log("Bluetooth session failed: "+e.Message);}
  decider.Reset();
  hook=SetWindowsHookEx(WH_KEYBOARD_LL,proc,GetModuleHandle(null),0);
  Log(hook!=IntPtr.Zero?"hook on":"hook failed");
  return session!=null||hook!=IntPtr.Zero;
#endif
 }
 public static void Stop(){
#if !AIRBRIDGE_TEST
  if(ready!=null&&RequestReports!=null)RequestReports(false);
  ready=null;capture=null;
  if(session!=null){session.Dispose();session=null;}
  if(hook==IntPtr.Zero)return;
  UnhookWindowsHookEx(hook);hook=IntPtr.Zero;
  decider.Reset();
  Log("hook off");
#endif
 }
 static IntPtr OnKey(int code,IntPtr wParam,IntPtr lParam){
  try{
  if(code>=0){
   var key=(KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam,typeof(KBDLLHOOKSTRUCT));
   int vk=(int)key.vkCode;
   if(StemDecider.IsMedia(vk)){
    bool isDown=(key.flags&LLKHF_UP)==0;
    var action=decider.Push(vk,isDown,clock.ElapsedMilliseconds);
    Log("vk=0x"+vk.ToString("X2")+(isDown?" down":" up")+" flags=0x"+key.flags.ToString("X2")+
        " action="+action.ToString().ToLowerInvariant());
    if(action!=StemAction.None)Click(action);
    // Swallow down and up so no media app toggles playback behind us.
    return (IntPtr)1;
   }
  }
  }catch{}
  return CallNextHookEx(hook,code,wParam,lParam);
 }
 public static bool GuideCommand(IntPtr param){
  if(capture==null)return false;
  int vk=StemDecider.AppCommand(param.ToInt64());
  if(vk==0)return false;
  var action=decider.Command(vk,clock.ElapsedMilliseconds);
  Log("WM_APPCOMMAND "+vk+" action="+action);
  if(action!=StemAction.None)Click(action);
  return true;
 }
 static void Click(StemAction action){
  if(ready==null||!ready()){Log("ignored: no fresh motion");return;}
  // Never synthesize a mouse event in the guide. Post outside the keyboard hook.
  if(capture!=null){
   if(action==StemAction.Left)capture();
   return;
  }
  uint down=action==StemAction.Left?0x0002u:action==StemAction.Right?0x0008u:0x0020u;
  mouse_event(down,0,0,0,UIntPtr.Zero);
  mouse_event(down<<1,0,0,0,UIntPtr.Zero);
 }
 // Diagnostic trail beside the exe so a squeeze that does nothing can be
 // told apart from one Windows never delivered. Never throws into the hook.
 static volatile string earStatus="";
 internal static string EarStatus {get{return earStatus;}}
 internal static void LogEar(string line){
  earStatus=EarLabel(line);
  Log(line);
 }
 internal static string EarLabel(string line){
  switch(line){
   case "stem:ear:device-off":case "stem:ear:already-off":return "Ear detection reported off";
   case "stem:ear:device-on":return "Ear detection reported on";
   case "stem:ear:off-requested":return "Ear detection off unconfirmed";
   case "stem:ear:off-failed":case "stem:ear:pipe-failed":return "Ear request failed";
   case "stem:ear:restore-pending":return "Ear restore pending";
   default:return "";
  }
 }
 static void Log(string line){
#if AIRBRIDGE_TEST
  System.Diagnostics.Debug.WriteLine(line);
#else
  try{
   File.AppendAllText(Path.Combine(Application.StartupPath,"AirBridge.stem.txt"),
    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+line+"\r\n");
  }catch{}
#endif
 }
 internal static bool StereoAirPods(string name){
  if(string.IsNullOrEmpty(name))return false;
  name=name.ToLowerInvariant();
  return name.Contains("airpods")&&!name.Contains("hands-free")&&!name.Contains("hands free")&&!name.Contains("headset");
 }
sealed class StemSession:IDisposable {
 readonly Control owner;
 MediaPlayer player;
 MemoryStream silence;
 Windows.Storage.Streams.IRandomAccessStream stream;
 MediaSource source;
 SystemMediaTransportControls controls;
 bool disposed;
 public StemSession(Control ui){
  owner=ui;
  try{
   player=new MediaPlayer();
   player.CommandManager.IsEnabled=false;
   controls=player.SystemMediaTransportControls;
   controls.IsEnabled=true;controls.IsPlayEnabled=true;controls.IsPauseEnabled=true;controls.IsNextEnabled=true;
   controls.IsPreviousEnabled=true;controls.ButtonPressed+=OnButton;
   controls.DisplayUpdater.Type=MediaPlaybackType.Music;
   controls.DisplayUpdater.MusicProperties.Title="AirBridge • Stem clicks";
   controls.DisplayUpdater.MusicProperties.Artist="Single squeeze = left • Double squeeze = right";
   controls.DisplayUpdater.Update();
   // A playing session is needed for Bluetooth AVRCP routing. This source
   // contains only zero PCM samples and the player's own volume is zero.
   silence=new MemoryStream();
   using(var writer=new BinaryWriter(silence,System.Text.Encoding.ASCII,true)){
    writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));writer.Write(32036);
    writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);
    writer.Write((short)1);writer.Write((short)1);writer.Write(16000);writer.Write(32000);
    writer.Write((short)2);writer.Write((short)16);
    writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));writer.Write(32000);writer.Write(new byte[32000]);
   }
   silence.Position=0;
   stream=new Windows.Storage.Streams.InMemoryRandomAccessStream();

   player.MediaOpened+=(s,e)=>Log("silent stream opened");
   player.Volume=0;player.IsLoopingEnabled=true;
   player.MediaFailed+=OnFailed;
   PlayOnHeadphones();

  }catch{Dispose();throw;}
 }
 void OnFailed(MediaPlayer sender,MediaPlayerFailedEventArgs args){
  if(!disposed)Log("media session failed: "+args.Error);
 }
 // Keep the silent session on the stereo AirPods endpoint even when TV
 // speakers are the user's default. Never change the Windows default.
 async void PlayOnHeadphones(){
  try{
   var lookup=DeviceInformation.FindAllAsync(DeviceClass.AudioRender);
   long deadline=clock.ElapsedMilliseconds+1500;
   while(lookup.Status==Windows.Foundation.AsyncStatus.Started){
    if(disposed||clock.ElapsedMilliseconds>deadline){lookup.Cancel();throw new TimeoutException();}
    await System.Threading.Tasks.Task.Delay(30);
   }
   var devices=lookup.GetResults();
   if(disposed)return;
   DeviceInformation match=null;
   foreach(var d in devices){
    if(!d.IsEnabled||!StereoAirPods(d.Name))continue;
    if(match!=null){match=null;break;}
    match=d;
   }
   if(match!=null){player.AudioDevice=match;Log("silent playback routed to AirPods");}
   else Log("no unique AirPods output; using default");
  }catch(Exception e){Log("media routing unavailable: "+e.HResult.ToString("X8")+" "+e.Message);}
  if(disposed)return;
  try{
   using(var writer=new Windows.Storage.Streams.DataWriter(stream)){
    writer.WriteBytes(silence.ToArray());
    var save=writer.StoreAsync();
    while(save.Status==Windows.Foundation.AsyncStatus.Started)await System.Threading.Tasks.Task.Delay(10);
    save.GetResults();writer.DetachStream();
   }
   if(disposed)return;
   stream.Seek(0);
   source=MediaSource.CreateFromStream(stream,"audio/wav");
   player.Source=source;player.Play();controls.PlaybackStatus=MediaPlaybackStatus.Playing;}
  catch(Exception e){Log("playback unavailable: "+e.GetType().Name);}
 }
 void OnButton(SystemMediaTransportControls sender,SystemMediaTransportControlsButtonPressedEventArgs args){
  int vk;
  switch(args.Button){
   case SystemMediaTransportControlsButton.Play:
   case SystemMediaTransportControlsButton.Pause:vk=StemDecider.PlayPause;break;
   case SystemMediaTransportControlsButton.Next:vk=StemDecider.NextTrack;break;
   case SystemMediaTransportControlsButton.Previous:vk=StemDecider.PrevTrack;break;
   default:return;
  }
  long stamp=clock.ElapsedMilliseconds;
  try{owner.BeginInvoke(new Action(()=>{
   if(disposed||clock.ElapsedMilliseconds-stamp>300)return;
   var a=decider.Command(vk,stamp);
   Log("Bluetooth command "+vk+" action="+a);
   if(a!=StemAction.None)Click(a);
  }));}catch(InvalidOperationException){}
 }
 public void Dispose(){
  disposed=true;
  try{if(controls!=null){
   controls.ButtonPressed-=OnButton;
   controls.PlaybackStatus=MediaPlaybackStatus.Closed;
   controls.IsEnabled=false;
  }}catch(Exception e){Log(e.Message);}
  try{if(player!=null){player.MediaFailed-=OnFailed;player.Dispose();}}catch(Exception e){Log(e.Message);}
  if(source!=null)source.Dispose();
  if(stream!=null)stream.Dispose();
  if(silence!=null)silence.Dispose();

 }
}
}
