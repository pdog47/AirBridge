using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Live head dial. Does not open UDP 4242, register a hotkey, or change audio routes.
// Packet samples are OpenTrack degrees: yaw, pitch, roll at offsets 24, 32, 40.
// WPods left is yaw+roll (Motion tilt). Other sources use -roll. Positive is left.
// Raw tracker pitch on live WPods hardware is positive chin-up and negative chin-down,
// the same live sign HeadMouseMotion and DirectionalNods use. HeadDialMotion wants
// +yaw right and +pitch up, so right is -left and pitch passes through unchanged.
// The first finite sample after Reset is neutral. Update returns -1, or an index
// 0..5 once. A gap over StaleMs, time moving backward, or a silent stream calls
// HeadDialMotion.Reset and cannot select. After a hit, coming back inside ExitDeg
// of neutral calls Reset so the next hold can fire once. Hiding the window, by
// Esc, a lost focus, or Hide, drops capture so other macros can run and the next
// open can show the dial again. Demo never sends a media key.
class HeadDialController:IDisposable {
 [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 // Clockwise from the top: volume up, next, play/pause, volume down, previous, mute.
 static readonly byte[] media={175,176,179,174,177,173};
 public static readonly string[] Names={"Volume up","Next track","Play / pause","Volume down","Previous track","Mute"};

 readonly object gate=new object();
 readonly HeadDialMotion motion=new HeadDialMotion();
 readonly Control ui;
 HeadDialForm form;
 // Tests set this and no media key is sent. Stays unset in the running app.
 internal static Action<int> MediaTapForTest { get; set; }
 Timer timer;
 bool disposed,open,live,demo,publishing,awaitNeutral=true,held,seen;
 long lastMs=-1;
 int wall,selected=-1;
 double progress,neutralRight,neutralUp;

 public HeadDialController(){}
 public HeadDialController(Control ui){this.ui=ui;}
 public int Selected{get{lock(gate)return selected;}}
 public double Progress{get{lock(gate)return progress;}}
 // True while the window is open. Do not also run tilt, nod, or shake.
 public bool Capture{get{lock(gate)return open&&!disposed;}}
 public bool IsOpen{get{var box=form;return box!=null&&!box.IsDisposed&&box.Visible;}}

 public int Update(double yawDeg,double pitchDeg,long nowMs){
  return Consume(yawDeg,pitchDeg,0,nowMs,true);
 }
 public int Consume(double yawDeg,double pitchDeg,double rollDeg,long nowMs,bool wpods){
  if(Bad(yawDeg)||Bad(pitchDeg)||Bad(rollDeg))return -1;
  double left=wpods?yawDeg+rollDeg:-rollDeg;
  if(Bad(left))return -1;
  return Feed(-left,pitchDeg,nowMs);
 }
 public int PushPacket(byte[] packet,long nowMs,bool wpods){
  if(packet==null||packet.Length!=48)return -1;
  return Consume(BitConverter.ToDouble(packet,24),BitConverter.ToDouble(packet,32),BitConverter.ToDouble(packet,40),nowMs,wpods);
 }

 public void OpenLive(){Open(false);}
 public void OpenDemo(){Open(true);}
 public void ToggleLive(){
  bool close;lock(gate)close=open&&live&&!disposed;
  if(close)Close();else OpenLive();
 }
 public void Close(){
  if(ui!=null&&!ui.IsDisposed&&ui.InvokeRequired){try{ui.BeginInvoke(new Action(Close));}catch(InvalidOperationException){}return;}
  if(disposed)return;
  if(timer!=null)timer.Stop();
  CloseForm();
  lock(gate){open=live=demo=seen=false;lastMs=-1;ClearMotion();}
 }
 public void Dispose(){
  if(ui!=null&&!ui.IsDisposed&&ui.InvokeRequired){try{ui.Invoke(new Action(Dispose));}catch(InvalidOperationException){}return;}
  if(disposed)return;
  disposed=true;
  if(timer!=null){timer.Stop();timer.Tick-=Watch;timer.Dispose();timer=null;}
  CloseForm();
  lock(gate){open=live=demo=false;ClearMotion();}
 }

 int Feed(double right,double up,long nowMs){
  int result=-1;bool tap=false,draw=false;HeadDialForm box=null;int aim=-1;double shown=0;
  lock(gate){
   if(disposed||demo||!open)return -1;
   seen=true;wall=Environment.TickCount;
   bool gap=lastMs>=0&&(nowMs<lastMs||nowMs-lastMs>HeadDialMotion.StaleMs);
   lastMs=nowMs;
   if(gap){ClearMotion();aim=-1;shown=0;}
   else{
    if(!awaitNeutral&&held&&Distance(right,up)<HeadDialMotion.ExitDeg){
     motion.Reset();motion.Update(right,up,nowMs);
     neutralRight=right;neutralUp=up;awaitNeutral=false;held=false;
    }else{
     if(awaitNeutral){neutralRight=right;neutralUp=up;awaitNeutral=false;held=false;}
     int code=motion.Update(right,up,nowMs);
     if(code>=0&&code<=5){held=true;result=code;tap=CanSend();}
    }
    selected=motion.Selected;progress=motion.Progress;aim=motion.Aim;shown=progress;
   }
   box=form;draw=true;
  }
  if(draw)Show(box,aim,shown);
  if(tap)Tap(result);
  return result;
 }
 bool CanSend(){
  return open&&live&&!demo&&OnScreen(form);
 }
 static bool OnScreen(HeadDialForm box){
  if(box==null||box.IsDisposed)return false;
  try{return box.Visible;}catch(ObjectDisposedException){return false;}
 }
 void ClearMotion(){motion.Reset();awaitNeutral=true;held=false;selected=-1;progress=0;}
 double Distance(double right,double up){
  double dy=Wrap180(right-neutralRight),dp=Wrap180(up-neutralUp);
  return Math.Sqrt(dy*dy+dp*dp);
 }
 static bool Bad(double v){return double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>360;}
 static double Wrap180(double deg){
  deg=deg%360.0;
  if(deg<=-180)deg+=360;else if(deg>180)deg-=360;
  return deg;
 }

 void Open(bool asDemo){
  if(ui!=null&&!ui.IsDisposed&&ui.InvokeRequired){try{ui.BeginInvoke(new Action<bool>(Open),asDemo);}catch(InvalidOperationException){}return;}
  if(disposed)return;
  CloseForm();
  lock(gate){ClearMotion();lastMs=-1;seen=false;demo=asDemo;live=!asDemo;open=true;}
  var box=new HeadDialForm(asDemo);
  box.Chosen+=OnChosen;box.FormClosed+=OnFormClosed;box.VisibleChanged+=OnFormVisible;form=box;
  if(live){if(timer==null){timer=new Timer{Interval=100};timer.Tick+=Watch;}timer.Start();}
  box.Show();
 }
 void OnFormClosed(object sender,FormClosedEventArgs e){
  var box=sender as HeadDialForm;
  Unhook(box);
  if(form==box)form=null;
  if(timer!=null)timer.Stop();
  lock(gate){open=live=demo=seen=false;lastMs=-1;ClearMotion();}
 }
 void OnFormVisible(object sender,EventArgs e){
  var box=sender as HeadDialForm;
  if(box==null||box.Visible)return;
  bool mine=false;
  lock(gate){
   if(form!=box)return;
   mine=true;
   open=live=demo=seen=false;lastMs=-1;ClearMotion();
  }
  if(mine&&timer!=null)timer.Stop();
 }
 void Unhook(HeadDialForm box){
  if(box==null)return;
  box.Chosen-=OnChosen;box.FormClosed-=OnFormClosed;box.VisibleChanged-=OnFormVisible;
 }
 void CloseForm(){
  var box=form;form=null;if(box==null)return;
  Unhook(box);
  if(!box.IsDisposed)box.Dispose();
 }
 void OnChosen(int index){
  if(publishing||index<0||index>5)return;
  bool send=false;
  lock(gate){
   if(disposed||!open||demo||!live||!OnScreen(form))return;
   selected=index;progress=1;send=true;
  }
  if(send)Tap(index);
 }
 void Show(HeadDialForm box,int index,double amount){
  if(disposed||box==null||box.IsDisposed)return;
  if(box.InvokeRequired){try{box.BeginInvoke(new Action<HeadDialForm,int,double>(Show),box,index,amount);}catch(InvalidOperationException){}return;}
  publishing=true;
  try{box.SetSelection(index,amount);}
  catch(ObjectDisposedException){}
  finally{publishing=false;}
 }
 void Watch(object sender,EventArgs e){
  HeadDialForm box=null;bool draw=false;
  lock(gate){
   if(disposed||!live||!open||!seen)return;
   if(unchecked(Environment.TickCount-wall)<=HeadDialMotion.StaleMs)return;
   ClearMotion();seen=false;lastMs=-1;box=form;draw=true;
  }
  if(draw)Show(box,-1,0);
 }
 static void Tap(int index){
  if(index<0||index>5)return;
  Action<int> sink=MediaTapForTest;
  if(sink!=null){sink(index);return;}
  if(string.Equals(Environment.GetEnvironmentVariable("AIRBRIDGE_HEADDIAL_TEST"),"1",StringComparison.Ordinal))
   throw new InvalidOperationException("Head dial test tried to send a media key.");
  byte k=media[index];
  keybd_event(k,0,1,UIntPtr.Zero);
  keybd_event(k,0,3,UIntPtr.Zero);
 }
}
