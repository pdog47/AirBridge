using System;
using System.Windows.Forms;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;

class Bridge:Form { Home home; Macros macros;bool warned;int lastWear=-1;DateTime nextAttempt;
 void OpenMacros(){macros.Show();macros.WindowState=FormWindowState.Normal;macros.Activate();} Button connect;
 void OpenHome(){home.Show();home.WindowState=FormWindowState.Normal;home.Activate();}
 CheckBox automatic;
 Label sensor;
 Wear wear=new Wear();
 Popup popup;
 DateTime deadline,changed;
 bool routed;
 async void Connect(){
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
 if(battery.Count<0){lastWear=-1;macros.Wear(-1);}
 else if((DateTime.UtcNow-changed).TotalMilliseconds>=1200){
 if(macros.reconnect.Checked&&battery.Count==2&&lastWear!=2&&lastOut==null&&DateTime.UtcNow>=nextAttempt){nextAttempt=DateTime.UtcNow.AddSeconds(45);Connect();}
 lastWear=battery.Count;macros.Wear(lastWear);}
 if(!automatic.Checked||!routed||battery.Count<0||macros.OwnWear)wear.Reset();
 else if((DateTime.UtcNow-changed).TotalMilliseconds>=1200)wear.Change(battery.Count);
 sensor.Text=macros.OwnWear?"Controlled by wear macros":!automatic.Checked?"Off":battery.Count<0?"Waiting for AirPods":new[]{"Both out","One in","Both in"}[battery.Count];
 if(wear.Note!="")sensor.Text+="  ·  "+wear.Note;
 }

 [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
 [STAThread]static void Main(){
 using(var single=new System.Threading.Mutex(false,"Local\\AirBridgeTray",out created)){
 if(!created)return;
 SetProcessDPIAware();Application.EnableVisualStyles();Application.Run(new Bridge());}}
 static bool created;
 NotifyIcon tray=new NotifyIcon();
 Timer poll=new Timer{Interval=1500};
 Battery battery=new Battery();
 Label status,levels,output,input,hint;
 Button pods,yeti;
 bool external=true;
 string lastOut,lastMic;
 string[,] prior=new string[2,3], assigned=new string[2,3];
 Color ink=Color.FromArgb(26,37,48),blue=Color.FromArgb(0,103,178);
 Label TextAt(string s,int y,int h,float size,bool bold){
 var l=new Label{Text=s,Bounds=new Rectangle(22,y,340,h),Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=ink,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};Controls.Add(l);return l;}
 Button Action(string text,int x,int y,int w,Action click){
 var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,37),FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderColor=Color.FromArgb(208,218,227);b.Click+=(s,e)=>click();Controls.Add(b);return b;}
 static Icon MakeIcon(){
 using(var bmp=new Bitmap(64,64))using(var g=Graphics.FromImage(bmp)){
 g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 g.FillEllipse(Brushes.DodgerBlue,1,1,62,62);
 foreach(int x in new[]{19,39}){g.FillEllipse(Brushes.White,x-4,15,18,17);g.FillRectangle(Brushes.White,x,25,8,23);}
 IntPtr h=bmp.GetHicon();var ic=(Icon)Icon.FromHandle(h).Clone();DestroyIcon(h);return ic;}}
 public Bridge(){
 Text="AirBridge";Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.None;
 BackColor=Color.FromArgb(243,247,251);FormBorderStyle=FormBorderStyle.None;
 ClientSize=new Size(384,481);StartPosition=FormStartPosition.Manual;TopMost=true;ShowInTaskbar=false;
 TextAt("AirBridge",13,36,16,true);Action("Home",213,14,94,OpenHome).BringToFront();popup=new Popup(ShowPanel);
 Action("×",320,14,42,Hide);
 status=TextAt("",58,28,11,true);levels=TextAt("",87,26,9,false);
 output=TextAt("",121,26,10,false);input=TextAt("",148,26,10,false);
 TextAt("Microphone",196,23,9,true);
 pods=Action("AirPods Pro",22,226,165,()=>{external=false;RefreshAudio(true);});
 yeti=Action("Yeti Orb",197,226,165,()=>{external=true;RefreshAudio(true);});
 hint=TextAt("",272,48,9,false);
 connect=Action("Connect",22,421,165,Connect);
 automatic=new CheckBox{Text="Automatic ear detection",Checked=true,Bounds=new Rectangle(22,331,330,30)};
 Controls.Add(automatic);sensor=TextAt("",363,36,9,false);
 var tick=new Timer{Interval=150};tick.Tick+=(s,e)=>SensorTick();tick.Start();
 FormClosed+=(s,e)=>{tick.Stop();popup.Dispose();};
 Action("Sound settings",197,421,165,()=>Process.Start("ms-settings:sound"));
 Icon=MakeIcon();macros=new Macros(Icon,OpenHome);home=new Home(Icon,Connect,()=>{external=true;RefreshAudio(true);},()=>{external=false;RefreshAudio(true);},automatic,OpenMacros);tray.Icon=Icon;tray.Text=Text;tray.Visible=true;
 tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)ShowPanel();};
 var menu=new ContextMenuStrip();menu.Items.Add("Home",null,(s,e)=>OpenHome());menu.Items.Add("Gestures && macros",null,(s,e)=>OpenMacros());
 menu.Items.Add("Connect AirPods",null,(s,e)=>{ShowPanel();Connect();});menu.Items.Add("Preview connection popup",null,(s,e)=>{if(lastOut!=null)popup.ShowStatus(battery.Count<0?"Ready for audio":battery.Read());else ShowPanel();});menu.Items.Add("Exit AirBridge",null,(s,e)=>Close());tray.ContextMenuStrip=menu;
 Deactivate+=(s,e)=>Hide();Shown+=(s,e)=>{int v=2;DwmSetWindowAttribute(Handle,33,ref v,4);Position();};
 FormClosed+=(s,e)=>{poll.Stop();macros.Dispose();home.Dispose();battery.Stop();tray.Visible=false;tray.Dispose();};
 using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}battery.Update=(n,t)=>{try{BeginInvoke(new Action(()=>Observe(n,t)));}catch(InvalidOperationException){}};battery.Start();RefreshAudio(false);Position();Shown+=(s,e)=>BeginInvoke(new Action(()=>{Hide();if(!Environment.GetCommandLineArgs().Contains("--tray"))OpenHome();}));poll.Tick+=(s,e)=>RefreshAudio(false);poll.Start();
 }
 protected override bool ProcessCmdKey(ref Message m,Keys key){if(key==Keys.Escape){Hide();return true;}return base.ProcessCmdKey(ref m,key);}
 void Position(){var a=Screen.FromPoint(Cursor.Position).WorkingArea;Location=new Point(a.Right-Width-12,a.Bottom-Height-12);}
 void ShowPanel(){Position();Show();Activate();}
 static string Find(Dictionary<string,string> list,string pattern){
 return list.Where(p=>p.Value.IndexOf(pattern,StringComparison.OrdinalIgnoreCase)>=0).OrderBy(p=>p.Value.Length).Select(p=>p.Key).FirstOrDefault();}
 void Route(int f,string id,Dictionary<string,string> list){
 for(int r=0;r<3;r++){
 string current=Audio.Current(f,r);
 if(id==null){
 if(current==assigned[f,r]&&prior[f,r]!=null&&list.ContainsKey(prior[f,r]))Audio.Set(prior[f,r],r);
 assigned[f,r]=prior[f,r]=null;continue;}
 if(current!=id){
 if(current!=assigned[f,r])prior[f,r]=current;
 Audio.Set(id,r);assigned[f,r]=id;}
 }}
 static string EndpointName(Dictionary<string,string> list,int f){string name;return list.TryGetValue(Audio.Current(f,0),out name)?name:"Unavailable";}
 void RefreshAudio(bool force){
 try{
 var o=Audio.List(0);var i=Audio.List(1);
 string a=Find(o,"airpods"),m=Find(i,"airpods"),y=Find(i,"yeti orb");
 if(a==null)external=true;
 string target=external?y:m;
 bool connected=a!=null&&lastOut==null;
 if(force||lastOut!=a)Route(0,a,o);
 if(force||connected||target!=lastMic)Route(1,target,i);
 lastOut=a;lastMic=target;
 status.Text=a==null?"AirPods Pro   ·   Disconnected":"AirPods Pro   ·   Connected";
 status.ForeColor=a==null?ink:Color.SeaGreen;
 battery.Check();levels.Text=battery.Read();routed=a!=null&&Audio.Current(0,0)==a;
 if(a!=null){connect.Enabled=true;connect.Text="Use AirPods";deadline=DateTime.MinValue;}
 else if(DateTime.UtcNow>=deadline){connect.Enabled=true;connect.Text=deadline==DateTime.MinValue?"Connect":"Try again";}output.Text="Output    "+EndpointName(o,0);input.Text="Input        "+EndpointName(i,1);
 pods.Enabled=a!=null&&m!=null;yeti.Enabled=y!=null;
 string actual=Audio.Current(1,0);
 pods.BackColor=actual==m?blue:Color.White;pods.ForeColor=actual==m?Color.White:ink;
 yeti.BackColor=actual==y?blue:Color.White;yeti.ForeColor=actual==y?Color.White:ink;
 hint.Text=a==null?"Put your AirPods in, then choose Connect.":external?"Yeti preferred for stereo. AirPods mic is optional for this connection.":"Playback switches to mono when an app uses the AirPods microphone.";
 tray.Text="AirBridge • "+(a==null?"Disconnected":actual==m?"AirPods mic":actual==y?"Yeti Orb":"Connected");
 home.Sync(status.Text,levels.Text,output.Text,input.Text,sensor.Text,Audio.Current(0,0),connect,yeti,pods);if(!routed)wear.Reset();if(connected)popup.ShowStatus(battery.Count<0?"Ready for audio":battery.Read());
 
 }catch(Exception ex){hint.Text="Audio unavailable ("+ex.HResult.ToString("X")+"). Check Sound settings.";}}
}








