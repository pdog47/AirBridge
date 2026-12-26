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
 int stage,sign;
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
 double neutralYaw,neutralPitch,neutralRoll;
 bool centered;
 public void Center(double y,double p,double r){neutralYaw=y;neutralPitch=p;neutralRoll=r;centered=true;stage=0;rest=-1;}
 long start,rest=-1,block;
 public int Push(long t,double yaw,double pitch,double roll){
 if(t<block){pitches.Clear();return -1;}
 if(!centered){Center(yaw,pitch,roll);floorPitch=pitch;}
 if(Nod(t,pitch)){stage=0;rest=-1;block=t+1150;return 2;}
 yaw=Math.IEEERemainder(yaw-neutralYaw,360);pitch-=neutralPitch;roll-=neutralRoll;
 bool center=Math.Max(Math.Abs(yaw),Math.Max(Math.Abs(pitch),Math.Abs(roll)))<threshold*.42;
 if(stage>0&&t-start>1550){stage=0;rest=-1;}
 if(stage==0){
 if(center){if(rest<0)rest=t;
 if(t-rest>350){neutralYaw+=yaw*.04;neutralPitch+=pitch*.04;neutralRoll+=roll*.04;}return -1;}
 if(rest<0||t-rest<200){rest=-1;return -1;}
 if(Math.Abs(roll)>=threshold&&Math.Abs(yaw)<threshold&&Math.Abs(pitch)<threshold){stage=1;sign=roll>0?1:0;}
 else if(Math.Abs(pitch)>=threshold&&Math.Abs(yaw)<threshold)return -1;
 else if(Math.Abs(yaw)>=threshold){stage=4;sign=Math.Sign(yaw);}
 else return -1;
 start=t;return -1;
 }
 int result=-1;
 if(stage==1&&center&&t-start>=120)result=sign;


 else if(stage==4&&yaw*sign<=-threshold)stage=6;

 else if(stage==6&&center)result=3;
 if(result>=0){nodStage=0;stage=0;block=t+1400;rest=-1;}
 return result;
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
 Caption("Threshold",389,64,100,27,10);angle=new NumericUpDown{Minimum=10,Maximum=45,Value=20,Bounds=new Rectangle(493,64,65,28)};Controls.Add(angle);Caption("degrees",565,64,90,28,10);
 live=Caption("Head motion needs an OpenTrack sender on this PC (UDP 4242).",24,95,629,34,10);
 Caption("GESTURE",24,137,155,25,9);Caption("ACTION",187,137,160,25,9);Caption("KEYBOARD SHORTCUT",383,137,190,25,9);
 for(int i=0;i<6;i++){
 int k=i,y=171+43*i;Caption(names[i],24,y,155,30,10);
 var c=pick[i]=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(185,y,180,30)};Controls.Add(c);c.Items.AddRange(actions);
 var b=boxes[i]=new TextBox{ReadOnly=true,Bounds=new Rectangle(383,y,176,30)};Controls.Add(b);
 var test=new Button{Text="Test",Bounds=new Rectangle(572,y-2,78,32),BackColor=Color.White,FlatStyle=FlatStyle.Flat};Controls.Add(test);
 test.Click+=(s,e)=>Run(k,true);
 b.KeyDown+=(s,e)=>{e.SuppressKeyPress=true;if(e.KeyCode==Keys.ControlKey||e.KeyCode==Keys.Menu||e.KeyCode==Keys.ShiftKey)return;
 if(!e.Control&&!e.Alt&&!(e.KeyCode>=Keys.F1&&e.KeyCode<=Keys.F24)){b.Text="Use Ctrl, Alt or F1–24";shortcut[k]=Keys.None;return;}
 shortcut[k]=e.KeyData;b.Text=new KeysConverter().ConvertToString(e.KeyData);Save();};
 c.SelectedIndexChanged+=(s,e)=>{b.Enabled=c.SelectedIndex==8;b.Text=b.Enabled?(shortcut[k]==Keys.None?"Press a shortcut":new KeysConverter().ConvertToString(shortcut[k])):"";Save();};
 c.SelectedIndex=new[]{3,2,1,4,0,0}[i];}
 last=Caption("Test runs the selected action. Live macros start disarmed.",24,435,632,36,10);
 reconnect=Toggle("Connect when both buds go in",24,481,322);
 var startup=Toggle("Start AirBridge at sign-in",365,481,291);
 Caption("Wear macros replace automatic pause and resume while enabled.",24,521,630,30,9);
 try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))startup.Checked=key!=null&&key.GetValue("AirBridge")!=null;}catch{}
 startup.Click+=(s,e)=>{try{using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
 if(startup.Checked)key.SetValue("AirBridge","\""+Application.ExecutablePath+"\" --tray");else key.DeleteValue("AirBridge",false);}}catch{startup.Checked=!startup.Checked;last.Text="Could not update startup."; }};
 listen.CheckedChanged+=(s,e)=>{if(socket!=null){socket.Close();socket=null;}motion=new Motion();received=-10000;
 if(listen.Checked)try{socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,4242));}catch{listen.Checked=false;last.Text="Port 4242 is busy.";}
 live.Text=listen.Checked?"Waiting for a local OpenTrack sender…":"Head motion needs an OpenTrack sender on this PC (UDP 4242).";};
 arm.CheckedChanged+=(s,e)=>{prev=-1;motion=new Motion();last.Text=arm.Checked?"Live macros enabled while AirPods are the current output.":"Live macros off";};
 try{if(File.Exists(path)){var data=File.ReadAllLines(path);for(int i=0;i<6;i++){
 shortcut[i]=(Keys)int.Parse(data[2*i+1]);pick[i].SelectedIndex=int.Parse(data[2*i]);}
 angle.Value=int.Parse(data[12]);reconnect.Checked=bool.Parse(data[13]);}}catch{last.Text="Could not read all preferences.";}
 Ready=true;angle.ValueChanged+=(s,e)=>Save();reconnect.CheckedChanged+=(s,e)=>Save();
 SetupTracker();using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 timer.Tick+=(s,e)=>Poll();timer.Start();
 FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
 Disposed+=(s,e)=>{timer.Stop();if(socket!=null)socket.Close();};
 }
 void Save(){if(!Ready)return;try{var data=new string[14];for(int i=0;i<6;i++){data[2*i]=pick[i].SelectedIndex.ToString();data[2*i+1]=((int)shortcut[i]).ToString();}data[12]=angle.Value.ToString();data[13]=reconnect.Checked.ToString();File.WriteAllLines(path,data);}catch{last.Text="Preferences could not be saved.";}}
 public bool routed;
 public bool OwnWear{get{return arm.Checked&&(pick[4].SelectedIndex!=0||pick[5].SelectedIndex!=0);}}
 public void Wear(int n){
 if(!routed||n<0||!OwnWear){prev=-1;return;}
 int old=prev;prev=n;if(old==2&&n<2)Run(4,false);else if(old>=0&&old<2&&n==2)Run(5,false);}
 void Poll(){
 if(socket==null)return;
 try{
 if(time.ElapsedMilliseconds-received>500&&received>=0){motion=new Motion();received=-10000;live.Text="Motion stream paused";}
 for(int i=0;i<20&&socket.Available>0;i++){
 IPEndPoint from=null;var a=Motion.Decode(socket.Receive(ref from));if(a==null)continue;
 received=time.ElapsedMilliseconds;motion.threshold=(int)angle.Value;
 live.Text=string.Format("Live     Yaw {0:F0}°      Pitch {1:F0}°      Roll {2:F0}°",a[0],a[1],a[2]);
 if(bridge!=null&&!testing)info.Text="Motion connected. Use Recenter if your resting position changes.";
 int gesture=motion.Push(received,a[0],a[1],a[2]);if(gesture>=0)Run(gesture,false);}
 }catch(SocketException){listen.Checked=false;}
 }
 void Run(int k,bool test){
 if(testing){if(k==2)detected=true;return;}int n=pick[k].SelectedIndex;last.Text=DateTime.Now.ToLongTimeString()+(test?"  Test   ":"  Detected   ")+names[k]+"   →   "+actions[n];
 if(n==0||(!test&&(!arm.Checked||!routed)))return;
 if(n==7){home();return;}
 if(n==8&&shortcut[k]==Keys.None){last.Text="Choose a keyboard shortcut first.";return;}
 var mods=n==8?shortcut[k]:Keys.None;
 var list=new System.Collections.Generic.List<byte>();
 if((mods&Keys.Control)!=0)list.Add(17);if((mods&Keys.Alt)!=0)list.Add(18);if((mods&Keys.Shift)!=0)list.Add(16);
 list.Add(n==8?(byte)(mods&Keys.KeyCode):keys[n]);
 if(Control.ModifierKeys!=Keys.None){last.Text="Release modifier keys to run this action.";return;}
 foreach(byte key in list)keybd_event(key,0,n==8?0u:1u,UIntPtr.Zero);
 list.Reverse();foreach(byte key in list)keybd_event(key,0,n==8?2u:3u,UIntPtr.Zero);
 }
}
