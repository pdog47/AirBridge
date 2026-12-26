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
 readonly string[] names={"Tilt left","Tilt right","Double nod","Shake head","Remove one bud","Put it back"};
 readonly string[] actions={"Off","Play / pause","Next track","Previous track","Mute sound","Volume up","Volume down","Show Home","Custom shortcut"};
 byte[] keys={0,179,176,177,173,175,174};
 ComboBox[] pick=new ComboBox[6];TextBox[] boxes=new TextBox[6];Keys[] shortcut=new Keys[6];
 Label live,last;CheckBox arm,listen;NumericUpDown angle;
 Action home;UdpClient socket;Motion motion=new Motion();Timer timer=new Timer{Interval=30};
 Stopwatch time=Stopwatch.StartNew();long received=-10000;
 string path=Path.Combine(Application.StartupPath,"Preferences.txt");
 public CheckBox reconnect;
 public bool Ready;
 int prev=-1;
 Label Caption(string s,int x,int y,int w,int h,int size){
 var c=new Label{Text=s,Bounds=new Rectangle(x,y,w,h),Font=new Font("Segoe UI",size),TextAlign=ContentAlignment.MiddleLeft};Controls.Add(c);return c;}
 CheckBox Toggle(string s,int x,int y,int w){var c=new CheckBox{Text=s,Bounds=new Rectangle(x,y,w,30)};Controls.Add(c);return c;}
 public Macros(Icon icon,Action show){
 home=show;Icon=icon;Text="AirBridge  •  Gestures & macros";Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(244,248,252);ForeColor=Color.FromArgb(26,43,65);
 ClientSize=new Size(676,656);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.None;
 Caption("Gestures & macros",22,12,370,45,19);
 arm=Toggle("Enable live macros",452,19,210);
 listen=Toggle("Local head tracker",24,63,183);
 var reset=new Button{Text="Recenter",Bounds=new Rectangle(228,61,129,31),BackColor=Color.White,FlatStyle=FlatStyle.Flat};
 reset.Click+=(s,e)=>{motion=new Motion();last.Text="Face forward to set neutral position.";};Controls.Add(reset);
 Caption("Threshold",389,64,100,27,10);angle=new NumericUpDown{Minimum=10,Maximum=45,Value=20,Bounds=new Rectangle(493,64,65,28)};Controls.Add(angle);Caption("level",565,64,90,28,10);
 live=Caption("Head motion needs an OpenTrack sender on this PC (UDP 4242).",24,95,629,34,10);
 Caption("GESTURE",24,137,155,25,9);Caption("ACTION",187,137,160,25,9);Caption("KEYBOARD SHORTCUT",383,137,190,25,9);
 for(int i=0;i<6;i++){
 int k=i,y=171+43*i;Caption(names[i],24,y,155,30,10);
 var c=pick[i]=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(185,y,180,30)};Controls.Add(c);c.Items.AddRange(actions);
 var b=boxes[i]=new TextBox{ReadOnly=true,Bounds=new Rectangle(383,y,176,30)};Controls.Add(b);
 var test=new Button{Text="Test",Bounds=new Rectangle(572,y-2,78,32),BackColor=Color.White,FlatStyle=FlatStyle.Flat};Controls.Add(test);
 test.Click+=(s,e)=>Run(k,true);
 b.KeyDown+=(s,e)=>{e.SuppressKeyPress=true;if(e.KeyCode==Keys.ControlKey||e.KeyCode==Keys.Menu||e.KeyCode==Keys.ShiftKey)return;
 if(e.KeyCode!=Keys.PageUp&&e.KeyCode!=Keys.PageDown&&!e.Control&&!e.Alt&&!(e.KeyCode>=Keys.F1&&e.KeyCode<=Keys.F24)){b.Text="Ctrl, Alt, PgUp/Dn, F1–24";shortcut[k]=Keys.None;return;}
 shortcut[k]=e.KeyData;b.Text=ShortcutText(e.KeyData);Save();};
 c.SelectedIndexChanged+=(s,e)=>{b.Enabled=c.SelectedIndex==8;b.Text=b.Enabled?(shortcut[k]==Keys.None?"Press a shortcut":ShortcutText(shortcut[k])):"";Save();};
 c.SelectedIndex=new[]{3,2,1,4,0,0}[i];}
 last=Caption("Test runs the selected action. Live macros start disarmed.",24,435,632,36,10);
 reconnect=Toggle("Connect when both buds go in",24,481,322);
 var startup=Toggle("Start AirBridge at sign-in",365,481,291);
 SetupGuard();
 try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))startup.Checked=key!=null&&key.GetValue("AirBridge")!=null;}catch{}
 startup.Click+=(s,e)=>{try{using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
 if(startup.Checked)key.SetValue("AirBridge","\""+Application.ExecutablePath+"\" --tray");else key.DeleteValue("AirBridge",false);}}catch{startup.Checked=!startup.Checked;last.Text="Could not update startup."; }};
 listen.CheckedChanged+=(s,e)=>{if(socket!=null){socket.Close();socket=null;}motion=new Motion();received=-10000;
 if(listen.Checked)try{socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,4242));}catch{listen.Checked=false;last.Text="Port 4242 is busy.";}
 live.Text=listen.Checked?"Waiting for a local OpenTrack sender…":"Head motion needs an OpenTrack sender on this PC (UDP 4242).";};
 arm.CheckedChanged+=(s,e)=>RegisterGate();
 try{if(File.Exists(path)){var data=File.ReadAllLines(path);for(int i=0;i<6;i++){
 shortcut[i]=(Keys)int.Parse(data[2*i+1]);pick[i].SelectedIndex=int.Parse(data[2*i]);}
 angle.Value=int.Parse(data[12]);reconnect.Checked=bool.Parse(data[13]);if(data.Length>14)hold.SelectedIndex=int.Parse(data[14]);}}catch{last.Text="Could not read all preferences.";}
 Ready=true;angle.ValueChanged+=(s,e)=>Save();reconnect.CheckedChanged+=(s,e)=>Save();
 SetupTracker();using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 timer.Tick+=(s,e)=>Poll();timer.Start();
 FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
 Disposed+=(s,e)=>{timer.Stop();if(socket!=null)socket.Close();};
 }
 void Save(){if(!Ready)return;try{var data=new string[15];for(int i=0;i<6;i++){data[2*i]=pick[i].SelectedIndex.ToString();data[2*i+1]=((int)shortcut[i]).ToString();}data[12]=angle.Value.ToString();data[13]=reconnect.Checked.ToString();data[14]=hold.SelectedIndex.ToString();File.WriteAllLines(path,data);}catch{last.Text="Preferences could not be saved.";}}
 public bool routed;
 public bool OwnWear{get{return arm.Checked&&(pick[4].SelectedIndex!=0||pick[5].SelectedIndex!=0);}}
 public void Wear(int n){
 if(!routed||n<0||!OwnWear){prev=-1;return;}
 int old=prev;prev=n;if(old==2&&n<2)Run(4,false);else if(old>=0&&old<2&&n==2)Run(5,false);}
 void Poll(){
 GateTick();if(socket==null)return;
 try{
 if(time.ElapsedMilliseconds-received>500&&received>=0){motion=new Motion();received=-10000;live.Text="Motion stream paused";}
 for(int i=0;i<20&&socket.Available>0;i++){
 IPEndPoint from=null;var a=Motion.Decode(socket.Receive(ref from));if(a==null)continue;
 received=time.ElapsedMilliseconds;motion.threshold=(int)angle.Value;motion.calibrated=bridge!=null&&wpods.Checked;
 live.Text=string.Format("Live     Yaw {0:F0}°      Pitch {1:F0}°      Roll {2:F0}°",a[0],a[1],a[2]);
 if(bridge!=null&&!testing)info.Text="Motion connected. Use Recenter if your resting position changes.";
 if(until!=0)frames++;
 if(gate.Active&&!gate.Ready(received))continue;
 int gesture=motion.Push(received,a[0],a[1],a[2]);if(gesture>=0){if(until!=0)seen[gesture]++;else Run(gesture,false);}}
 }catch(SocketException){listen.Checked=false;}
 }
 static string ShortcutText(Keys k){return k==Keys.PageUp?"Page Up":k==Keys.PageDown?"Page Down":new KeysConverter().ConvertToString(k);}
 static void SendKey(byte k,bool up){bool page=k==33||k==34;keybd_event(k,(byte)(k==33?73:k==34?81:0),(uint)((page||k>=173?1:0)+(up?2:0)),UIntPtr.Zero);}
 async void Run(int k,bool test){
 if(until!=0)return;
 if(testing){if(k==2)detected=true;return;}int n=pick[k].SelectedIndex;
 if(k<4&&!test&&(!arm.Checked||!routed||!Held()||!gate.Take(time.ElapsedMilliseconds))){last.Text="Preview only   •   "+names[k]+"   (no action)";return;}
 last.Text=DateTime.Now.ToLongTimeString()+(test?"  Test   ":"  Detected   ")+names[k]+"   →   "+actions[n];
 if(n==0||(!test&&(!arm.Checked||!routed)))return;
 if(n==8&&shortcut[k]!=Keys.None)last.Text=last.Text.Replace("Custom shortcut",ShortcutText(shortcut[k]));
 if(n==7){home();return;}
 if(n==8&&shortcut[k]==Keys.None){last.Text="Choose a keyboard shortcut first.";return;}
 var mods=n==8?shortcut[k]:Keys.None;
 var list=new System.Collections.Generic.List<byte>();
 if((mods&Keys.Control)!=0)list.Add(17);if((mods&Keys.Alt)!=0)list.Add(18);if((mods&Keys.Shift)!=0)list.Add(16);
 list.Add(n==8?(byte)(mods&Keys.KeyCode):keys[n]);
 if(Control.ModifierKeys!=Keys.None){last.Text="Release modifier keys to run this action.";return;}
 foreach(byte key in list)SendKey(key,false);
 if(n==8)await System.Threading.Tasks.Task.Delay(80);
 list.Reverse();foreach(byte key in list)SendKey(key,true);
 }
}
