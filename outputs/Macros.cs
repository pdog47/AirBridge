using System;
using System.Drawing;
using System.Windows.Forms;
using System.Net;
using System.Net.Sockets;
using System.IO;
using System.Runtime.InteropServices;
using System.Diagnostics;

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
 void ResetMotion(){motion=new Motion();nods=new DirectionalNods();}
 public Macros(Icon icon,Action show){
 home=show;Icon=icon;Text="AirBridge  •  Gestures & macros";Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,248,252);ForeColor=Color.FromArgb(26,43,65);
 ClientSize=new Size(700,742);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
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
 listen.CheckedChanged+=(s,e)=>{if(socket!=null){socket.Close();socket=null;}ResetMotion();received=-10000;
 if(listen.Checked)try{socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,4242));}catch{listen.Checked=false;last.Text="Port 4242 is busy.";}
 live.Text=listen.Checked?"Waiting for a local OpenTrack sender…":"Head motion needs an OpenTrack sender on this PC (UDP 4242).";};
 arm.CheckedChanged+=(s,e)=>RegisterGate();
 try{if(File.Exists(path)){var data=File.ReadAllLines(path);
 int loaded=data.Length>=19?8:Math.Min(6,data.Length/2);
 for(int i=0;i<loaded;i++){shortcut[i]=(Keys)int.Parse(data[2*i+1]);pick[i].SelectedIndex=int.Parse(data[2*i]);}
 int meta=loaded*2;angle.Value=int.Parse(data[meta]);reconnect.Checked=bool.Parse(data[meta+1]);if(data.Length>meta+2)hold.SelectedIndex=int.Parse(data[meta+2]);}}catch{last.Text="Could not read all preferences.";}
 Ready=true;angle.ValueChanged+=(s,e)=>Save();reconnect.CheckedChanged+=(s,e)=>Save();
 SetupTracker();using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 timer.Tick+=(s,e)=>Poll();timer.Start();
 FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
 Disposed+=(s,e)=>{timer.Stop();if(socket!=null)socket.Close();};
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
 void Save(){if(!Ready)return;try{var data=new string[GestureCount*2+3];for(int i=0;i<GestureCount;i++){data[2*i]=pick[i].SelectedIndex.ToString();data[2*i+1]=((int)shortcut[i]).ToString();}data[GestureCount*2]=angle.Value.ToString();data[GestureCount*2+1]=reconnect.Checked.ToString();data[GestureCount*2+2]=hold.SelectedIndex.ToString();File.WriteAllLines(path,data);}catch{last.Text="Preferences could not be saved.";}}
 public bool routed;
 public bool OwnWear{get{return arm.Checked&&(pick[4].SelectedIndex!=0||pick[5].SelectedIndex!=0);}}
 public void Wear(int n){
 if(!routed||n<0||!OwnWear){prev=-1;return;}
 int old=prev;prev=n;if(old==2&&n<2)Run(4,false);else if(old>=0&&old<2&&n==2)Run(5,false);}
 HeadDialController dial;bool dialOn;
 public void BindDial(HeadDialController box){dial=box;}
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
 if(capture){dial.Consume(yaw,pitch,roll,stamp,bridge!=null&&wpods.Checked);return true;}
 if(until!=0)frames++;
 if(gate.Active&&!gate.Ready(stamp))return false;
 int gesture=motion.Push(stamp,yaw,pitch,roll);FireGesture(gesture);
 int dir=nods.Push(stamp,yaw,pitch,roll);
 if(dir==DirectionalNods.Down)FireGesture(6);else if(dir==DirectionalNods.Up)FireGesture(7);
 return false;}
 void Poll(){
 GateTick();
 bool capture=dial!=null&&dial.Capture;
 if(capture!=dialOn){ResetMotion();dialOn=capture;}
 if(socket==null){
  if(capture)ShowDialNote("Head Dial tracking is unavailable. UDP 4242 is not open. Other macros stay off.");
  return;}
 try{
  if(time.ElapsedMilliseconds-received>500&&received>=0){ResetMotion();received=-10000;live.Text=capture?"Head Dial tracking paused. No samples. Other macros stay off.":"Motion stream paused";}
  for(int i=0;i<20&&socket.Available>0;i++){
   IPEndPoint from=null;var a=Motion.Decode(socket.Receive(ref from));if(a==null)continue;
   received=time.ElapsedMilliseconds;motion.threshold=(int)angle.Value;nods.threshold=(int)angle.Value;motion.calibrated=bridge!=null&&wpods.Checked;
   live.Text=string.Format("Live     Yaw {0:F0}°      Pitch {1:F0}°      Roll {2:F0}°",a[0],a[1],a[2]);
   if(bridge!=null&&!testing)info.Text="Motion connected. Use Recenter if your resting position changes.";
   if(OfferMotion(a[0],a[1],a[2],received))continue;}
 }catch(SocketException){listen.Checked=false;}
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
}
