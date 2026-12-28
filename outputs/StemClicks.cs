using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Stem squeezes as Air Mouse clicks. Out of the ear, one squeeze sends the
// Windows play/pause media command and a double squeeze sends next track.
// While Air Mouse steering is on, a low-level keyboard hook catches those
// commands before any media app sees them: play/pause clicks left, next
// track clicks right, previous track clicks middle. The hook is installed
// only while steering and removed on every path that stops it, so media
// keys behave normally the rest of the time.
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
 public static bool IsMedia(int vk){return Slot(vk)>=0;}
 public StemAction Push(int vk,bool isDown,long now){
  int slot=Slot(vk);
  if(slot<0)return StemAction.None;
  if(!isDown){down[slot]=false;return StemAction.None;}
  if(down[slot]||now-last[slot]<DebounceMs)return StemAction.None;
  down[slot]=true;last[slot]=now;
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

 public static bool Start(){
#if AIRBRIDGE_TEST
  return true;
#else
  if(hook!=IntPtr.Zero)return true;
  decider.Reset();
  hook=SetWindowsHookEx(WH_KEYBOARD_LL,proc,GetModuleHandle(null),0);
  Log(hook!=IntPtr.Zero?"hook on":"hook failed");
  return hook!=IntPtr.Zero;
#endif
 }
 public static void Stop(){
#if !AIRBRIDGE_TEST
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
    var action=decider.Push(vk,isDown,DateTime.UtcNow.Ticks/10000);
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
 static void Click(StemAction action){
  uint down=action==StemAction.Left?0x0002u:action==StemAction.Right?0x0008u:0x0020u;
  mouse_event(down,0,0,0,UIntPtr.Zero);
  mouse_event(down<<1,0,0,0,UIntPtr.Zero);
 }
 // Diagnostic trail beside the exe so a squeeze that does nothing can be
 // told apart from one Windows never delivered. Never throws into the hook.
 static void Log(string line){
  try{
   File.AppendAllText(Path.Combine(Application.StartupPath,"AirBridge.stem.txt"),
    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+line+"\r\n");
  }catch{}
 }
}
