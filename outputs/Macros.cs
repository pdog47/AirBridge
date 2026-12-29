using System;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;

// Transparent, click-through ring centered on the pointer hotspot.
sealed class HoverIndicator:Form {
 int percent;
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {get{
  var cp=base.CreateParams;cp.ExStyle|=0x08000000|0x80|0x20|0x80000;return cp;
 }}
 public HoverIndicator(){
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
  StartPosition=FormStartPosition.Manual;ClientSize=new Size(42,42);
  BackColor=TransparencyKey=Color.Magenta;DoubleBuffered=true;
 }
 public void Progress(int value){
  if(value<=0){if(Visible)Hide();return;}
  var p=Cursor.Position;
  Location=new Point(p.X-21,p.Y-21);
  percent=value;if(!Visible)Show();Invalidate();
 }
 protected override void OnPaint(PaintEventArgs e){
  using(var outline=new Pen(Color.FromArgb(20,48,55),5))
  using(var fill=new Pen(Color.FromArgb(44,235,122),3)){
   e.Graphics.DrawEllipse(outline,4,4,34,34);
   e.Graphics.DrawArc(fill,4,4,34,34,-90,percent*3.6f);
  }
 }
}
class Motion {
 public int threshold=20;
 public bool calibrated=true;

 int nodStage;
 double floorPitch,peakPitch;
 long nodStart;
 readonly System.Collections.Generic.Queue<Tuple<long,double>> pitches=new System.Collections.Generic.Queue<Tuple<long,double>>();
 bool Nod(long t,double p){
 double step=Math.Max(6,threshold*.35);
 if(nodStage!=0 && t-nodStart>1550){nodStage=0;floorPitch=p;}
 if(nodStage==0){
 while(pitches.Count>0&&t-pitches.Peek().Item1>480)pitches.Dequeue();
 pitches.Enqueue(Tuple.Create(t,p));floorPitch=p;
 foreach(var sample in pitches)floorPitch=Math.Min(floorPitch,sample.Item2);
 if(p-floorPitch>=step){pitches.Clear();nodStage=1;nodStart=t;peakPitch=p;}
 }else if(nodStage==1||nodStage==3){
 peakPitch=Math.Max(peakPitch,p);
 if(peakPitch-p>=step){
 if(nodStage==3){nodStage=0;floorPitch=p;return true;}
 nodStage=2;floorPitch=p;
 }
 }else{
 floorPitch=Math.Min(p,floorPitch);
 if(t-nodStart>=220&&p-floorPitch>=step){peakPitch=p;nodStage=3;}
 }
 return false;
 }
 double baseline,lastTurn,origin,peak;
 bool centered;
 long since,block;
 int direction,turnStage;
 public int Push(long t,double yaw,double pitch,double roll){
 double tilt=calibrated?yaw+roll:-roll,turn=calibrated?yaw-roll:yaw;
 if(!centered){baseline=tilt;lastTurn=turn;centered=true;}
 if(t<block){pitches.Clear();baseline=tilt;lastTurn=turn;return -1;}
 if(Nod(t,pitch))return Finish(2,t,tilt,turn);
 double d=tilt-baseline;
 if(direction!=0){
 if(t-since>1050){direction=0;baseline=tilt;}
 else if(d*direction< threshold*.23){
 int result=direction>0?0:1;direction=0;
 if(t-since>=110)return Finish(result,t,tilt,turn);
 }
 return -1;
 }
 if(Math.Abs(d)>=threshold*.55){
 direction=Math.Sign(d);since=t;turnStage=0;return -1;
 }
 baseline+=d*.025;
 double step=threshold*.75;
 if(turnStage==0){
 if(Math.Abs(turn-lastTurn)>step*.43){
 origin=lastTurn;peak=turn;since=t;turnStage=1;
 }else lastTurn+=.12*(turn-lastTurn);
 }else{
 int sign=Math.Sign(peak-origin);
 if(t-since>1150){turnStage=0;lastTurn=turn;}
 else if(turnStage==1){
 if((turn-peak)*sign>0)peak=turn;
 if((peak-turn)*sign>=step){turnStage=2;origin=peak;peak=turn;}
 }else{
 if((turn-peak)*sign>0)peak=turn;
 if((peak-turn)*sign>=step*.83&&t-since>=220)return Finish(3,t,tilt,turn);
 }
 }
 return -1;
 }
 int Finish(int k,long t,double tilt,double turn){
 block=t+(k==2?1150:k==3?320:210);turnStage=direction=nodStage=0;
 pitches.Clear();baseline=tilt;lastTurn=turn;return k;
 }
 public static double[] Decode(byte[] bytes){
 if(bytes.Length!=48)return null;
 var a=new double[3];for(int i=0;i<3;i++){a[i]=BitConverter.ToDouble(bytes,24+i*8);if(double.IsNaN(a[i])||Math.Abs(a[i])>360)return null;}return a;}
}
partial class Macros:Form {
 [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 const Keys Win=(Keys)0x80000;
 const int GestureCount=8;
 readonly string[] names={"Tilt left","Tilt right","Double nod","Shake head","Remove one bud","Put it back","Nod down","Nod up"};
 readonly string[] actions={"Off","Play / pause","Next track","Previous track","Mute sound","Volume up","Volume down","Show Home","Custom shortcut"};
 byte[] keys={0,179,176,177,173,175,174};
 ComboBox[] pick=new ComboBox[GestureCount];TextBox[] boxes=new TextBox[GestureCount];Keys[] shortcut=new Keys[GestureCount];
 Label live,last;CheckBox arm,listen;NumericUpDown angle;
 Action home;UdpClient socket;Motion motion=new Motion();DirectionalNods nods=new DirectionalNods();Timer timer=new Timer{Interval=30};
 Stopwatch time=Stopwatch.StartNew();long received=-10000;
 string path=Path.Combine(Application.StartupPath,"Preferences.txt");
 public CheckBox reconnect;
 public bool Ready;
 int prev=-1;
 Label Caption(string s,int x,int y,int w,int h,int size){
 var c=new Label{Text=s,Bounds=new Rectangle(x,y,w,h),Font=new Font("Segoe UI",size),TextAlign=ContentAlignment.MiddleLeft};Controls.Add(c);return c;}
 CheckBox Toggle(string s,int x,int y,int w){var c=new CheckBox{Text=s,Bounds=new Rectangle(x,y,w,30)};Controls.Add(c);return c;}
 void ResetMotion(){motion=new Motion();nods=new DirectionalNods();ResetHeadMouse();}
 public Macros(Icon icon,Action show){
 home=show;Icon=icon;Text="AirBridge  •  Gestures & macros";Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,248,252);ForeColor=Color.FromArgb(26,43,65);
 ClientSize=new Size(700,776);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
 var title=Caption("Gestures & macros",22,12,250,45,19);title.UseMnemonic=false;
 arm=Toggle("Enable live macros",430,19,240);
 listen=Toggle("Local head tracker",24,63,183);
 var reset=new Button{Text="Recenter",Bounds=new Rectangle(228,61,129,31),BackColor=Color.White,FlatStyle=FlatStyle.Flat};
 reset.Click+=(s,e)=>{ResetMotion();last.Text="Face forward to set neutral position.";};Controls.Add(reset);
 Caption("Threshold",400,64,100,27,10);angle=new NumericUpDown{Minimum=10,Maximum=45,Value=20,Bounds=new Rectangle(504,64,65,28)};Controls.Add(angle);Caption("level",576,64,90,28,10);
 live=Caption("Head motion needs an OpenTrack sender on this PC (UDP 4242).",24,95,629,34,10);
 Caption("GESTURE",24,137,155,25,9);Caption("ACTION",187,137,160,25,9);Caption("KEYBOARD SHORTCUT",353,137,180,25,9);
 int[] defaults={3,2,1,4,0,0,0,0};
 for(int i=0;i<GestureCount;i++){
 int k=i,y=171+43*i;Caption(names[i],24,y,155,30,10);
 var c=pick[i]=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(185,y,160,30)};Controls.Add(c);c.Items.AddRange(actions);
 var b=boxes[i]=new TextBox{ReadOnly=true,ShortcutsEnabled=false,Bounds=new Rectangle(353,y,180,30)};Controls.Add(b);
 var pickKey=new Button{Text="Pick",Bounds=new Rectangle(538,y-2,44,32),BackColor=Color.White,FlatStyle=FlatStyle.Flat};Controls.Add(pickKey);
 var test=new Button{Text="Test",Bounds=new Rectangle(586,y-2,64,32),BackColor=Color.White,FlatStyle=FlatStyle.Flat};Controls.Add(test);
 test.Click+=(s,e)=>Run(k,true);
 pickKey.Click+=(s,e)=>EditShortcut(k);
 c.SelectedIndexChanged+=(s,e)=>{bool on=c.SelectedIndex==8;b.Enabled=on;b.Text=on?(shortcut[k]==Keys.None?"Press a shortcut":ShortcutText(shortcut[k])):"";Save();};
 c.SelectedIndex=defaults[i];}
 last=Caption("Test runs the selected action. Live macros start disarmed. Nod down / nod up stay separate from Double nod.",24,521,632,36,10);
 reconnect=Toggle("Connect when both buds go in",24,567,322);
 var startup=Toggle("Start AirBridge at sign-in",365,567,291);
 SetupGuard();
 try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))startup.Checked=key!=null&&key.GetValue("AirBridge")!=null;}catch{}
 startup.Click+=(s,e)=>{try{using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
 if(startup.Checked)key.SetValue("AirBridge","\""+Application.ExecutablePath+"\" --tray");else key.DeleteValue("AirBridge",false);}}catch{startup.Checked=!startup.Checked;last.Text="Could not update startup."; }};
 listen.CheckedChanged+=(s,e)=>{if(socket!=null){socket.Close();socket=null;}
 if(!listen.Checked&&headMouseOn)DisableHeadMouse("Head Mouse stopped because tracking was turned off.",true);
 ResetMotion();received=-10000;
 if(listen.Checked)try{socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,4242));}catch{listen.Checked=false;last.Text="Port 4242 is busy.";}
 live.Text=listen.Checked?"Waiting for a local OpenTrack sender…":"Head motion needs an OpenTrack sender on this PC (UDP 4242).";};
 arm.CheckedChanged+=(s,e)=>RegisterGate();
 try{if(File.Exists(path)){var data=File.ReadAllLines(path);
 int loaded=data.Length>=19?8:Math.Min(6,data.Length/2);
 for(int i=0;i<loaded;i++){shortcut[i]=(Keys)int.Parse(data[2*i+1]);pick[i].SelectedIndex=int.Parse(data[2*i]);}
 int meta=loaded*2;angle.Value=int.Parse(data[meta]);reconnect.Checked=bool.Parse(data[meta+1]);if(data.Length>meta+2)hold.SelectedIndex=int.Parse(data[meta+2]);if(data.Length>meta+3)loadedGaze=int.Parse(data[meta+3]);}}catch{last.Text="Could not read all preferences.";}
 Ready=true;angle.ValueChanged+=(s,e)=>Save();reconnect.CheckedChanged+=(s,e)=>Save();
 SetupTracker();using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 HoverIndicator indicator=null;
 timer.Tick+=(s,e)=>{
  Poll();
  int progress=HoverProgress;
  if(progress<8)progress=0;
  if(progress>0&&indicator==null)indicator=new HoverIndicator();
  if(indicator!=null)indicator.Progress(progress);
 };timer.Start();
 Disposed+=(s,e)=>{if(indicator!=null)indicator.Dispose();};
 FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
 Disposed+=(s,e)=>{StopHeadMouseQuiet();timer.Stop();if(socket!=null)socket.Close();};
 }
#if AIRBRIDGE_TEST
 public int CheckLayout(){
 int n=0;
 n+=UiFit.Check(arm);n+=UiFit.Check(hold);n+=UiFit.Check(listen);n+=UiFit.Check(angle);
 n+=UiFit.Check(pick[0]);n+=UiFit.Check(boxes[0]);
 return n;}
#endif
 static bool Normalize(Keys data,Keys previous,out Keys next){
 next=previous;Keys code=data&Keys.KeyCode;
 if(code==Keys.ShiftKey||code==Keys.ControlKey||code==Keys.Menu||code==Keys.LWin||code==Keys.RWin||code==Keys.Escape)return false;
 if(code==Keys.Back||code==Keys.Delete){next=Keys.None;return true;}
 if(code<Keys.Back||code==Keys.Capital||code==Keys.NumLock||code==Keys.Scroll)return false;
 next=code;
 if((data&Keys.Control)!=0)next|=Keys.Control;if((data&Keys.Alt)!=0)next|=Keys.Alt;if((data&Keys.Shift)!=0)next|=Keys.Shift;if((data&Win)!=0)next|=Win;
 return true;}
 static string ShortcutText(Keys k){
 if((k&Keys.KeyCode)==Keys.None)return "Press a shortcut";
 if(k==Keys.PageUp)return "Page Up";if(k==Keys.PageDown)return "Page Down";
 string s=new KeysConverter().ConvertToString(k&(Keys.KeyCode|Keys.Shift|Keys.Control|Keys.Alt));
 return (k&Win)!=0?"Win+"+s:s;}
 static string KeyName(Keys code){
 if(code==Keys.None)return "Choose a key";
 if(code>=Keys.D0&&code<=Keys.D9)return ((char)('0'+(code-Keys.D0))).ToString();
 return new KeysConverter().ConvertToString(code);}
 static System.Collections.Generic.List<Keys> KeyList(){
 var list=new System.Collections.Generic.List<Keys>();
 for(var c=Keys.A;c<=Keys.Z;c++)list.Add(c);for(var c=Keys.D0;c<=Keys.D9;c++)list.Add(c);for(var c=Keys.F1;c<=Keys.F24;c++)list.Add(c);
 list.AddRange(new[]{Keys.Space,Keys.Tab,Keys.Return,Keys.Left,Keys.Right,Keys.Up,Keys.Down,Keys.PageUp,Keys.PageDown,Keys.Home,Keys.End,Keys.Insert,Keys.Delete,Keys.MediaPlayPause,Keys.MediaNextTrack,Keys.MediaPreviousTrack,Keys.VolumeUp,Keys.VolumeDown,Keys.VolumeMute});
 return list;}
 bool ApplyShortcut(int k,Keys data){
 Keys next;if(!Normalize(data,shortcut[k],out next)){
 Keys code=data&Keys.KeyCode;
 if(code!=Keys.ShiftKey&&code!=Keys.ControlKey&&code!=Keys.Menu&&code!=Keys.LWin&&code!=Keys.RWin&&code!=Keys.Escape)last.Text="That key cannot be a shortcut.";
 return false;}
 shortcut[k]=next;boxes[k].Text=next==Keys.None?"Press a shortcut":ShortcutText(next);Save();return true;}
 protected override bool ProcessCmdKey(ref Message m,Keys key){
 for(int i=0;i<GestureCount;i++)if(ActiveControl==boxes[i]){
 if((key&Keys.KeyCode)==Keys.Tab&&(key&(Keys.Control|Keys.Alt|Win))==0)return base.ProcessCmdKey(ref m,key);
 ApplyShortcut(i,key);return true;}
 return base.ProcessCmdKey(ref m,key);}
 void EditShortcut(int k){
 var f=new Form{Text="Shortcut",ClientSize=new Size(336,132),FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,Font=Font,ShowInTaskbar=false};
 var box=new CheckBox[4];string[] names={"Ctrl","Alt","Shift","Win"};Keys cur=shortcut[k];Keys[] bits={Keys.Control,Keys.Alt,Keys.Shift,Win};
 for(int i=0;i<4;i++){box[i]=new CheckBox{Text=names[i],Checked=(cur&bits[i])!=0,Bounds=new Rectangle(12+80*i,12,76,26)};f.Controls.Add(box[i]);}
 var list=KeyList();Keys code=cur&Keys.KeyCode;if(code==Keys.None)list.Insert(0,Keys.None);else if(!list.Contains(code))list.Insert(0,code);
 var choose=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(12,46,312,28)};
 foreach(Keys item in list)choose.Items.Add(KeyName(item));choose.SelectedIndex=Math.Max(0,list.IndexOf(code));f.Controls.Add(choose);
 var ok=new Button{Text="Use this shortcut",DialogResult=DialogResult.OK,Bounds=new Rectangle(12,86,190,32)};
 var clear=new Button{Text="Clear",DialogResult=DialogResult.Abort,Bounds=new Rectangle(210,86,114,32)};
 f.Controls.Add(ok);f.Controls.Add(clear);f.AcceptButton=ok;
 var done=f.ShowDialog(this);
 if(done==DialogResult.Abort){shortcut[k]=Keys.None;if(pick[k].SelectedIndex!=8)pick[k].SelectedIndex=8;else boxes[k].Text="Press a shortcut";Save();return;}
 if(done!=DialogResult.OK||choose.SelectedIndex<0)return;
 Keys next=list[choose.SelectedIndex];if(next==Keys.None){last.Text="Choose a key.";return;}
 for(int i=0;i<4;i++)if(box[i].Checked)next|=bits[i];
 shortcut[k]=next;if(pick[k].SelectedIndex!=8)pick[k].SelectedIndex=8;else boxes[k].Text=ShortcutText(next);Save();}
 static bool Extended(byte vk){return vk>=0x21&&vk<=0x28||vk==0x2D||vk==0x2E||vk==0x5B||vk==0x5C||vk==0x6F;}
 void Save(){if(!Ready)return;try{var data=new string[GestureCount*2+4];for(int i=0;i<GestureCount;i++){data[2*i]=pick[i].SelectedIndex.ToString();data[2*i+1]=((int)shortcut[i]).ToString();}data[GestureCount*2]=angle.Value.ToString();data[GestureCount*2+1]=reconnect.Checked.ToString();data[GestureCount*2+2]=hold.SelectedIndex.ToString();data[GestureCount*2+3]=gazeScale.Value.ToString();File.WriteAllLines(path,data);}catch{last.Text="Preferences could not be saved.";}}
 public bool routed;
 public bool OwnWear{get{return arm.Checked&&(pick[4].SelectedIndex!=0||pick[5].SelectedIndex!=0);}}
 public void Wear(int n){
 if(!routed||n<0||!OwnWear){prev=-1;return;}
 int old=prev;prev=n;if(old==2&&n<2)Run(4,false);else if(old>=0&&old<2&&n==2)Run(5,false);}
 HeadDialController dial;bool dialOn;
 // Head Mouse is opt-in per run (never saved). The controller is created on first
 // enable and every Reset / PushPacket call is serialized on the UI thread under
 // headMouseLock. PushPacket only runs while headMouseOn, with the monotonic
 // Stopwatch stamp and the same WPods flag the dial and gestures use.
 HeadMouseController headMouse;
 readonly EarbudTap previewTap=new EarbudTap();
 bool tapEnabled;
 int tapCount;
 public void SetTap(bool enabled){
  tapEnabled=enabled;previewTap.Reset();tapCount=0;
  timer.Interval=headMouseOn||enabled?10:30;
  if(headMouse!=null)headMouse.TapEnabled=enabled;
 }
 public bool PrecisionOn=true;
 public int HoverDelay=1500;
 public bool DwellOn;
 public int HoverProgress {get{return headMouseOn&&headMouse!=null&&time.ElapsedMilliseconds-received<160?headMouse.DwellPercent:0;}}
 public void ConfigureMouse(bool precision,bool dwell,int delay){
  PrecisionOn=precision;DwellOn=dwell;HoverDelay=delay;
  if(headMouse!=null){headMouse.Precision=precision;headMouse.DwellMs=dwell?delay:0;}
 }
 public void ToggleTracker(){if(start.Enabled){if(bridge!=null)StopTracker();else Launch(true,false);}}
 public bool TrackerReady {get{return start.Enabled;}}
 public bool Tracking {get{return bridge!=null;}}
 public bool Handheld {get;private set;}
 public string PointerName {get{return Handheld?"Air Mouse":"Head Mouse";}}
 public void SelectPointer(bool air){
  if(Handheld==air)return;
  if(headMouseOn)StopHeadMouseAndRecenter();
  Handheld=air;headMouse=null;previewTap.Reset();
  ResetMotion();gate.Release();
 }
 public bool HasFreshMotion {get{return received>=0&&time.ElapsedMilliseconds-received<=500;}}
 public bool LiveAirPods {get{return HeadMouseWpods&&!testing&&until==0;}}
 public string TrackerNote {get{
  if(Handheld){
   if(headMouseOn)return "Air Mouse on with the "+airBudName+". Squeeze the stem to click. Hold Space to freeze. Ctrl+Alt+H stops steering.";
   if(!TrackerReady)return info.Text;
   if(!Tracking){
    if(info.Text.Contains("unavailable")||info.Text.StartsWith("Tracker ")||info.Text.StartsWith("Connect AirPods"))return info.Text;
    return "Start WPods tracking. Hold the AirPod and calibrate.";
   }
   if(!LiveAirPods)return "Air Mouse needs the live WPods tracker.";
   if(!HasFreshMotion)return "Waiting for motion. Check that the handheld AirPod is streaming.";
   return "Calibrate across all screens or enable your saved Air Mouse profile.";
  }
  if(tapEnabled&&LiveAirPods){
   if(time.ElapsedMilliseconds-received>500)return "Waiting for AirPods motion…";
   if(headMouseOn)return "Tap click on. Aim, pause briefly, then tap the earbud shell.";
   return "Tap preview • "+tapCount+" detected. Enable Head Mouse to click.";
  }
  if(headMouseOn)return DwellOn?"Head Mouse on. Move away to cancel a dwell click.":"Head Mouse on. Hold Space and tilt right to click.";
  if(info.Text.StartsWith("Check AAP"))return "Start tracking to use your AirPods as a pointer.";
  return info.Text;
 }}
 string activeProfile;
 string activeLayout;
 Action<double,double,double> GuideSample;
 public void SetGuideSample(Action<double,double,double> sample){
  GuideSample=sample;previewTap.Reset();ResetMotion();gate.Release();
  timer.Interval=sample!=null||tapEnabled||headMouseOn?10:30;
 }
 public bool AirPodsTracker {get{return HeadMouseWpods;}}
 public string LayoutKey {
  get{return SystemInformation.VirtualScreen.ToString()+Screen.PrimaryScreen.Bounds.ToString()+
    string.Join("|",Array.ConvertAll(Screen.AllScreens,s=>s.Bounds.ToString()));}
 }
 public bool ApplyGuide(double[] g){PrepareHeadMouse();return headMouse.SetGuide(g);}
 void PrepareHeadMouse(){
  if(headMouse!=null&&activeProfile==MouseProfile&&activeLayout==LayoutKey)return;
  activeLayout=LayoutKey;
  activeProfile=MouseProfile;
  headMouse=new HeadMouseController{UseTurnAxis=HeadMouseWpods};
  headMouse.TapEnabled=tapEnabled;
  headMouse.DwellBlocked=()=>Control.MouseButtons!=MouseButtons.None||Control.ModifierKeys!=Keys.None;
  ConfigureMouse(PrecisionOn,DwellOn,HoverDelay);
  headMouse.Displays=Array.ConvertAll(Screen.AllScreens,s=>new CursorBounds(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height));
 }
 readonly object headMouseLock=new object();
 bool headMouseOn,headMouseWpods,headMouseCalibrating;
#if AIRBRIDGE_TEST
 bool testTrackingOpen;
 int appliedCount;
 byte[] appliedPacket;
#endif
 public bool HeadMouseOn{get{return headMouseOn;}}
 public bool SayClick(){
  return headMouseOn&&!testing&&until==0&&GuideSample==null&&headMouse!=null&&
   time.ElapsedMilliseconds-received<=150&&headMouse.VoiceClick(time.ElapsedMilliseconds);
 }
 public Action<bool,string> HeadMouseState;
 // Called before Head Mouse turns on. False means Ctrl+Alt+H did not register,
 // and Head Mouse stays off. Null is treated the same way.
 public Func<bool> HeadMouseHotkey;
 public void BindDial(HeadDialController box){dial=box;}
 void ResetHeadMouse(){lock(headMouseLock){headMouseCalibrating=false;if(headMouse!=null)headMouse.Reset();}}
 void NotifyHeadMouse(bool on,string note){
 if(Handheld&&note!=null)note=note.Replace("Head Mouse","Air Mouse");
 if(!string.IsNullOrEmpty(note))ShowDialNote(note);
 var h=HeadMouseState;if(h!=null){try{h(on,note);}catch{}}}
 bool airGuardArmed;
 string airBudName="AirPod";
 bool DisableHeadMouse(string note,bool notify){
 if(!headMouseOn)return false;
 headMouseOn=false;StemClicks.Stop();
 if(airGuardArmed){AudioGuard.Stop();airGuardArmed=false;}timer.Interval=tapEnabled?10:30;ResetMotion();gate.Release();
 if(notify)NotifyHeadMouse(false,note);
 return true;}
 public bool ToggleHeadMouse(AirMouseMap air=null){
 if(headMouseOn){DisableHeadMouse("Head Mouse off.",true);return false;}
 if(Handheld&&(air==null||!LiveAirPods)){NotifyHeadMouse(false,"Calibrate Air Mouse with WPods first.");return false;}
 string why=null;
 if(!CanStartHeadMouse(out why)){NotifyHeadMouse(false,why);return false;}
 var armHotkey=HeadMouseHotkey;
 if(armHotkey==null||!armHotkey()){NotifyHeadMouse(false,"Ctrl+Alt+H is already in use. Head Mouse stays off.");return false;}
 ResetMotion();gate.Release();
 lock(headMouseLock){
  PrepareHeadMouse();
  if(Handheld)headMouse.SetAirMouse(air);
  headMouse.Reset();ApplyHeadMouseScale();headMouseWpods=HeadMouseWpods;headMouseOn=true;}
 // Stem squeezes click only while Air Mouse steers; every stop path unhooks.
 if(Handheld){StemClicks.Start(this,()=>headMouseOn&&Handheld&&HasFreshMotion&&!HeadMouseCalibrating);AudioGuard.Start();airGuardArmed=true;airBudName=air.BudName;}
 // Poll faster than the 20 ms tracker period while steering.
 timer.Interval=10;
 NotifyHeadMouse(true,Handheld?"Air Mouse on with the "+airBudName+". Squeeze the stem to click, twice for right click. Hold Space to freeze. Ctrl+Alt+H stops steering.":"Head Mouse on. Move your head to steer. Hold Space and tilt your head right to click. Ctrl+Alt+H stops Head Mouse.");
 return true;}
 // Ctrl+Alt+H stops Head Mouse. It does not recenter while tracking stays on.
 // When Head Mouse is already off this is a no-op, so gesture motion and the hold stay.
 public void StopHeadMouseAndRecenter(){
 if(!headMouseOn)return;
 DisableHeadMouse("Head Mouse stopped.",true);}
 public void StopHeadMouseQuiet(){
 headMouseOn=false;StemClicks.Stop();
 if(airGuardArmed){AudioGuard.Stop();airGuardArmed=false;}
 timer.Interval=30;
 try{lock(headMouseLock){headMouseCalibrating=false;if(headMouse!=null)headMouse.Reset();}}catch{}
 try{gate.Release();}catch{}}
 // Calibration. Begin opens a capture window; with Head Mouse on, steering keeps
 // working unchanged, and with Head Mouse off samples are observed only (see
 // OfferHeadMouse), so the range can be learned before the mode is turned on.
 // End closes the window and returns whether the capture was wide enough.
 // Has/Get/Set carry the stored head range across runs; the app persists it.
 public bool BeginHeadMouseCalibration(){
 if(Handheld)return false;
 lock(headMouseLock){
  if(headMouseCalibrating)return false;
  PrepareHeadMouse();
  ApplyHeadMouseScale();
  headMouseCalibrating=true;
  headMouse.BeginCalibration();
  return true;}}
 // Pushes the gaze range preference into the controller while it exists; a no-op
 // until then. Called on creation, on arming, and when the control changes.
 void ApplyHeadMouseScale(){
  if(gazeScale==null)return;
  lock(headMouseLock){if(headMouse!=null)headMouse.SetRangeScale((double)gazeScale.Value/100.0);}}
 public bool EndHeadMouseCalibration(){
 lock(headMouseLock){
  if(!headMouseCalibrating||activeProfile!=MouseProfile){headMouseCalibrating=false;return false;}
  headMouseCalibrating=false;
  if(headMouse==null)return false;
  return headMouse.EndCalibration();}}
 public bool HeadMouseCalibrating{get{lock(headMouseLock){return headMouseCalibrating;}}}
 public bool HasHeadMouseCalibration{
 get{lock(headMouseLock){return headMouse!=null&&headMouse.HasCalibration;}}}
 public bool GetHeadMouseCalibration(out double rightMin,out double rightMax,out double pitchMin,out double pitchMax){
 rightMin=rightMax=pitchMin=pitchMax=0;
 lock(headMouseLock){if(headMouse==null)return false;return headMouse.GetCalibration(out rightMin,out rightMax,out pitchMin,out pitchMax);}}
 public void SetHeadMouseCalibration(double rightMin,double rightMax,double pitchMin,double pitchMax){
 lock(headMouseLock){if(headMouse!=null)headMouse.SetCalibration(rightMin,rightMax,pitchMin,pitchMax);}}
 public bool CanStartHeadMouse(out string why){
 why=null;
 if(GuideSample!=null){why="Finish calibration first.";return false;}
 if(IsDisposed){why="Head Mouse is unavailable.";return false;}
 if(testing){why="Simulated motion only. Stop the simulation first.";return false;}
 if(until!=0){why="Finish the desk test first.";return false;}
 if(dial!=null&&dial.Capture){why="Turn off Head Dial first.";return false;}
#if AIRBRIDGE_TEST
 if(testTrackingOpen&&socket==null){
  if(received<0||time.ElapsedMilliseconds-received>500){why="Start the tracker first.";return false;}
  return true;}
#endif
 if(socket==null&&!listen.Checked)listen.Checked=true;
 if(socket==null){why="Tracking is unavailable. UDP 4242 is not open, so Head Mouse cannot start.";return false;}
 if(received<0||time.ElapsedMilliseconds-received>500){why="Start the tracker first.";return false;}
 return true;}
 // True when Head Mouse took this tracker sample. While it is on, tilt, nod and
 // shake never see the sample; the dial cannot be open at the same time. While
 // calibration runs with Head Mouse off, samples are observed into the capture
 // window and the pointer is not touched; gestures do not see them either.
 internal bool OfferHeadMouse(byte[] packet,long stamp){
 if(dial!=null&&dial.Capture){
  if(headMouseOn)DisableHeadMouse("Head Mouse stopped because Head Dial opened.",true);
  return false;}
 if(CameraMode&&packet!=null&&packet.Length==48)packet=CameraPose(packet);
 if(headMouseCalibrating&&!headMouseOn){
  if(testing||until!=0){
   lock(headMouseLock)headMouseCalibrating=false;
   return false;}
  lock(headMouseLock){if(headMouse!=null)headMouse.ObservePacket(packet,HeadMouseWpods);}
  return true;}
 if(!headMouseOn)return false;
 if(testing||until!=0){
  DisableHeadMouse(testing?"Head Mouse stopped: simulated motion only.":"Head Mouse stopped for the desk test.",true);
  return false;}
 lock(headMouseLock){if(headMouseOn&&headMouse!=null)headMouse.PushPacket(packet,stamp,headMouseWpods);}
 return true;}
 // Camera pose streams use yaw for left/right and keep roll near zero. The
 // roll-mode decode reads roll only, so copy yaw into the roll slot with the
 // sign a face tracker reports for a right turn: OpenTrack's webcam yaw is
 // positive to the right (mirrored from the WPods convention), so roll = yaw
 // makes right = -left = yaw and the pointer follows the nose. If another
 // camera tracker comes out inverted, flip yaw in OpenTrack's Mapping window.
 static byte[] CameraPose(byte[] packet){
  double yaw=BitConverter.ToDouble(packet,24);
  var cam=new byte[48];
  Buffer.BlockCopy(packet,0,cam,0,48);
  Buffer.BlockCopy(BitConverter.GetBytes(yaw),0,cam,40,8);
  return cam;
 }
 public void ShowDialNote(string text){
 if(string.IsNullOrEmpty(text))return;
 if(last.Text!=text)last.Text=text;
 if(live!=null&&live.Text!=text)live.Text=text;
 if(info!=null&&info.Text!=text)info.Text=text;}
 // Opens the existing UDP socket only. Does not check Enable live macros.
 public string LiveDialStatus(){
 if(socket==null&&!listen.Checked)listen.Checked=true;
 if(socket==null)return "Tracking is unavailable. UDP 4242 is not open, so Head Dial cannot hear motion. Other macros stay off.";
 if(received>=0&&time.ElapsedMilliseconds-received<=500)return null;
 if(bridge==null)return "Tracking is unavailable until the local tracker is sending on UDP 4242. Other macros stay off.";
 return "Head Dial is on, but no tracker samples are arriving. Other macros stay off.";}
 void FireGesture(int gesture){
 if(gesture<0)return;
 if(until!=0){if(gesture<seen.Length)seen[gesture]++;return;}
 Run(gesture,false);}
 internal void CountGesturesOnly(){until=long.MaxValue/4;}
 internal int GesturesSeen(int gesture){return gesture>=0&&gesture<seen.Length?seen[gesture]:-1;}
 // True when the dial took the sample. Gestures, including nods, do not run.
 internal bool OfferMotion(double yaw,double pitch,double roll,long stamp){
 bool capture=dial!=null&&dial.Capture;
 if(capture!=dialOn){ResetMotion();dialOn=capture;}
 if(capture){
  if(headMouseOn)DisableHeadMouse("Head Mouse stopped because Head Dial opened.",true);
  dial.Consume(yaw,pitch,roll,stamp,bridge!=null&&wpods.Checked);return true;}
 if(headMouseOn)return true;
 if(until!=0)frames++;
 if(gate.Active&&!gate.Ready(stamp))return false;
 int gesture=motion.Push(stamp,yaw,pitch,roll);FireGesture(gesture);
 int dir=nods.Push(stamp,yaw,pitch,roll);
 if(dir==DirectionalNods.Down)FireGesture(6);else if(dir==DirectionalNods.Up)FireGesture(7);
 return false;}
 void ConsumeTrackerBatch(byte[][] batch,int count,bool queued){
  bool capture=dial!=null&&dial.Capture;
  if(queued){
   byte[] raw=null;double[] pose=null;
   for(int i=0;i<count;i++){
    if(batch==null||batch[i]==null)continue;
    var a=Motion.Decode(batch[i]);if(a==null)continue;
    raw=batch[i];pose=a;}
   if(pose!=null){ApplyTrackerPose(raw,pose);return;}}
  if(received<0||time.ElapsedMilliseconds-received<=500)return;
  bool lost=headMouseOn;received=-10000;
  if(lost)DisableHeadMouse("Head Mouse stopped because tracking paused.",true);
  ResetMotion();
  live.Text=capture?"Head Dial tracking paused. No samples. Other macros stay off.":lost?"Head Mouse stopped. No tracker samples.":"Motion stream paused";}
 void ApplyTrackerPose(byte[] raw,double[] pose){
  long stamp=time.ElapsedMilliseconds;received=stamp;
  motion.threshold=(int)angle.Value;nods.threshold=(int)angle.Value;motion.calibrated=bridge!=null&&wpods.Checked;
  live.Text=(headMouseOn?PointerName+"   ":"")+string.Format("Live     Yaw {0:F0}°      Pitch {1:F0}°      Roll {2:F0}°",pose[0],pose[1],pose[2]);
  if(bridge!=null&&!testing)info.Text=HeadMouseCalibrating?"Calibrating. Look all around your screen: left edge, right edge, top, bottom.":headMouseOn&&Handheld?TrackerNote:headMouseOn?"Head Mouse is on. Hold Space and tilt your head right to click. Ctrl+Alt+H stops Head Mouse.":"Motion connected. Use Recenter if your resting position changes.";
#if AIRBRIDGE_TEST
  appliedCount++;appliedPacket=raw;
#endif
  if(GuideSample!=null){
   if(LiveAirPods)GuideSample(pose[0],pose[1],pose[2]);
   return;
  }
  if(OfferHeadMouse(raw,stamp))return;
  if(!Handheld&&tapEnabled&&LiveAirPods&&(dial==null||!dial.Capture)){
   if(previewTap.Push(stamp,pose[0],pose[1],pose[2])==EarbudTap.Result.Click)tapCount++;
   return;
  }
  OfferMotion(pose[0],pose[1],pose[2],stamp);}
 void Poll(){
 GateTick();
 bool capture=dial!=null&&dial.Capture;
 if(capture!=dialOn){ResetMotion();dialOn=capture;}
 if(capture&&headMouseOn)DisableHeadMouse("Head Mouse stopped because Head Dial opened.",true);
 if(headMouseOn){
  if(Handheld&&activeLayout!=LayoutKey)DisableHeadMouse("Air Mouse stopped. Calibrate again after the screen layout change.",true);
  bool sourceWpods=HeadMouseWpods;
  if(testing||until!=0)DisableHeadMouse(testing?"Head Mouse stopped: simulated motion only.":"Head Mouse stopped for the desk test.",true);
  else if(sourceWpods!=headMouseWpods)DisableHeadMouse("Head Mouse stopped because the tracker changed.",true);}
 if(socket==null){
  if(headMouseOn)DisableHeadMouse("Head Mouse stopped because tracking is unavailable.",true);
  if(capture)ShowDialNote("Head Dial tracking is unavailable. UDP 4242 is not open. Other macros stay off.");
  return;}
 try{
  // Read the queue first. A quiet socket older than half a second is a pause.
  // Datagrams already waiting are not a pause. One clock reading, newest pose
  // only: a shared stamp would drop the later packets and keep the oldest.
  byte[][] batch=null;int n=0;
  for(int i=0;i<20&&socket.Available>0;i++){
   if(batch==null)batch=new byte[20][];
   IPEndPoint from=null;batch[n++]=socket.Receive(ref from);}
  ConsumeTrackerBatch(batch,n,n>0);
 }catch(SocketException){
  if(headMouseOn)DisableHeadMouse("Head Mouse stopped because tracking was lost.",true);
  listen.Checked=false;}
 }
 static void SendKey(byte k,bool up){bool page=k==33||k==34;keybd_event(k,(byte)(k==33?73:k==34?81:0),(uint)((page||k>=173||k==91?1:0)+(up?2:0)),UIntPtr.Zero);}
 async void Run(int k,bool test){
 if(until!=0)return;
 if(testing){if(k==2)detected=true;return;}int n=pick[k].SelectedIndex;
 bool head=k<4||k==6||k==7;
 if(head&&!test&&(!arm.Checked||!routed||!Held()||!gate.Take(time.ElapsedMilliseconds))){last.Text="Preview only   •   "+names[k]+"   (no action)";return;}
 last.Text=DateTime.Now.ToLongTimeString()+(test?"  Test   ":"  Detected   ")+names[k]+"   →   "+actions[n];
 if(n==0||(!test&&(!arm.Checked||!routed)))return;
 if(n==8&&shortcut[k]!=Keys.None)last.Text=last.Text.Replace("Custom shortcut",ShortcutText(shortcut[k]));
 if(n==7){home();return;}
 if(n==8&&shortcut[k]==Keys.None){last.Text="Choose a keyboard shortcut first.";return;}
 if(Control.ModifierKeys!=Keys.None){last.Text="Release modifier keys to run this action.";return;}
 var list=new System.Collections.Generic.List<byte>();
 if(n!=8){list.Add(keys[n]);
 foreach(byte key in list)SendKey(key,false);
 list.Reverse();foreach(byte key in list)SendKey(key,true);return;}
 var mods=shortcut[k];
 if((mods&Win)!=0)list.Add(91);
 if((mods&Keys.Control)!=0)list.Add(17);if((mods&Keys.Alt)!=0)list.Add(18);if((mods&Keys.Shift)!=0)list.Add(16);
 byte main=(byte)(mods&Keys.KeyCode);
 foreach(byte key in list)SendKey(key,false);
 SendKey(main,false);
 await System.Threading.Tasks.Task.Delay(80);
 SendKey(main,true);
 list.Reverse();foreach(byte key in list)SendKey(key,true);
 }
#if AIRBRIDGE_TEST
 public int CheckHeadMouseSafety(){
  int bad=0;
  bool timerOn=timer.Enabled;timer.Stop();
  var priorHotkey=HeadMouseHotkey;
  try{
   byte[] older=PosePacket(12,0,0),newer=PosePacket(47,1,0);
   received=time.ElapsedMilliseconds-5000;
   appliedCount=0;appliedPacket=null;
   ConsumeTrackerBatch(new byte[][]{older,new byte[8],newer},3,true);
   if(appliedCount!=1||!object.ReferenceEquals(appliedPacket,newer))UiFit.Miss(ref bad,"burst kept a pose other than the newest");
   if(live.Text.IndexOf("Yaw 47")<0||live.Text.IndexOf("paused")>=0)UiFit.Miss(ref bad,"queued burst was marked dead or hid the newest pose");
   if(received<0||time.ElapsedMilliseconds-received>500)UiFit.Miss(ref bad,"queued burst did not refresh the tracker clock");

   if(time.ElapsedMilliseconds<700)System.Threading.Thread.Sleep((int)(700-time.ElapsedMilliseconds));
   received=time.ElapsedMilliseconds-600;
   appliedCount=0;
   ConsumeTrackerBatch(new byte[][]{new byte[4]},1,true);
   if(appliedCount!=0)UiFit.Miss(ref bad,"undecodable queue was applied");
   if(live.Text!="Motion stream paused"||received!=-10000)UiFit.Miss(ref bad,"undecodable queue skipped the pause after the read");

   Motion kept=motion;
   long stamp=time.ElapsedMilliseconds;received=stamp;
   gate.Press(stamp);
   StopHeadMouseAndRecenter();
   if(!gate.Active)UiFit.Miss(ref bad,"hotkey while off released the hold");
   if(!object.ReferenceEquals(kept,motion))UiFit.Miss(ref bad,"hotkey while off reset motion");
   gate.Release();

   testTrackingOpen=true;received=time.ElapsedMilliseconds;
   kept=motion;gate.Press(received);
   HeadMouseHotkey=()=>false;
   if(ToggleHeadMouse()||HeadMouseOn)UiFit.Miss(ref bad,"head mouse enabled when ctrl alt h failed");
   if(last.Text.IndexOf("stays off")<0)UiFit.Miss(ref bad,"failed hotkey did not explain: "+last.Text);
   if(!gate.Active||!object.ReferenceEquals(kept,motion))UiFit.Miss(ref bad,"failed hotkey reset motion or the hold");
   gate.Release();

   // Calibrate before Head Mouse is on: the sweep is observed into the capture,
   // the pointer is never touched, and the range lands in the stored calibration.
   if(!BeginHeadMouseCalibration())UiFit.Miss(ref bad,"calibration did not start while head mouse was off");
   if(!HeadMouseCalibrating)UiFit.Miss(ref bad,"calibration state did not latch");
   for(int i=0;i<60;i++)
    ConsumeTrackerBatch(new byte[][]{PosePacket(5+i*0.7,-12+i*0.4,5+i*0.7)},1,true);
   if(!EndHeadMouseCalibration()||!HasHeadMouseCalibration)UiFit.Miss(ref bad,"off calibration did not capture the sweep");
   if(HeadMouseCalibrating)UiFit.Miss(ref bad,"calibration state stayed latched after end");

   // Camera tracker mode: yaw is the left/right axis and roll stays near zero,
   // so the rewrite feeds yaw into the roll slot and a yaw-only sweep must
   // still fill the capture and store a range.
   camera.Checked=true;
   if(!BeginHeadMouseCalibration())UiFit.Miss(ref bad,"camera calibration did not start");
   for(int i=0;i<60;i++)
    ConsumeTrackerBatch(new byte[][]{PosePacket(5+i*0.7,-12+i*0.4,0)},1,true);
   if(!EndHeadMouseCalibration()||!HasHeadMouseCalibration)UiFit.Miss(ref bad,"camera yaw did not feed the calibration");
   camera.Checked=false;

   int calls=0;
   HeadMouseHotkey=()=>{calls++;return true;};
   if(!ToggleHeadMouse()||!HeadMouseOn||calls!=1)UiFit.Miss(ref bad,"head mouse did not arm when ctrl alt h registered");
   SelectPointer(true);
   if(HeadMouseOn||!Handheld||HasHeadMouseCalibration)UiFit.Miss(ref bad,"Air Mouse inherited Head Mouse state");
   if(ToggleHeadMouse()||HeadMouseOn||calls!=1)UiFit.Miss(ref bad,"unconfigured Air Mouse enabled");
   // Simulate only the bundled tracker presence. The guide and controller
   // are exercised separately with a fake cursor, never send desktop input.
   using(var simulated=new System.Diagnostics.Process()){
    bridge=simulated;
    try{
     int samples=0;
     SetGuideSample((y,p,r)=>{if(y==17&&p==6&&r==-2)samples++;});
     ConsumeTrackerBatch(new[]{PosePacket(17,6,-2)},1,true);
     if(samples!=1)UiFit.Miss(ref bad,"guide lost raw handheld axes");
     SetGuideSample(null);
     var map=AirMouseMap.Fit(Screen.PrimaryScreen.Bounds,new[]{
      AirMouseMap.Pose(0,0,0),AirMouseMap.Pose(20,10,0),AirMouseMap.Pose(-20,10,0)});
     if(!ToggleHeadMouse(map)||!HeadMouseOn||calls!=2)UiFit.Miss(ref bad,"Air Mouse did not arm with a valid profile");
     received=time.ElapsedMilliseconds-650;
     ConsumeTrackerBatch(null,0,false);
     if(HeadMouseOn)UiFit.Miss(ref bad,"Air Mouse did not stop on tracking pause");
    }finally{bridge=null;SetGuideSample(null);}
   }
   SelectPointer(false);
   received=time.ElapsedMilliseconds;
   if(!ToggleHeadMouse()||Handheld||HasHeadMouseCalibration)UiFit.Miss(ref bad,"Head Mouse retained Air Mouse calibration");
   StopHeadMouseAndRecenter();
   if(HeadMouseOn)UiFit.Miss(ref bad,"hotkey while on left head mouse running");
  }catch(Exception ex){UiFit.Miss(ref bad,"head mouse safety "+ex.GetType().Name+" "+ex.Message);}
  finally{
   try{if(HeadMouseOn)DisableHeadMouse("Head Mouse stopped.",false);}catch{}
   try{EndHeadMouseCalibration();}catch{}
   try{gate.Release();}catch{}
   testTrackingOpen=false;HeadMouseHotkey=priorHotkey;received=-10000;
   if(timerOn)timer.Start();}
  return bad;}
 static byte[] PosePacket(double yaw,double pitch,double roll){
  var raw=new byte[48];
  Buffer.BlockCopy(BitConverter.GetBytes(yaw),0,raw,24,8);
  Buffer.BlockCopy(BitConverter.GetBytes(pitch),0,raw,32,8);
  Buffer.BlockCopy(BitConverter.GetBytes(roll),0,raw,40,8);
  return raw;}
#endif
}
