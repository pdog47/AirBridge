using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Speech.Recognition;

// A local, closed grammar. No dictation, network calls or audio files.
sealed class PointerVoice:IDisposable {
 SpeechRecognitionEngine engine;
 readonly Control ui;
 readonly Action<string> command;
 readonly Action failed;
 readonly Stopwatch clock=Stopwatch.StartNew();
 long last=-1000;
 public PointerVoice(Control owner,Action<string> dispatch,Action stopped){
  ui=owner;command=dispatch;failed=stopped;
 }
 public static SpeechRecognitionEngine CreateEngine(){
  var speech=new SpeechRecognitionEngine(new System.Globalization.CultureInfo("en-US"));
  try{
   var grammar=new GrammarBuilder{Culture=speech.RecognizerInfo.Culture};
   // Include similar sounds as rejection alternatives. A click-only grammar
   // can assign high confidence to "quick" even when pronounced clearly.
   grammar.Append(new Choices("click","mouse click","start tracker","calibrate screens","next point",
    "cancel calibration","start mouse","stop mouse","stop listening",
    "quick","pick","kick","clock","clip","flick","trick","sick","stick","tick","cliff","like","look"));
   speech.LoadGrammar(new Grammar(grammar));
   speech.EndSilenceTimeout=TimeSpan.FromMilliseconds(180);
   return speech;
  }catch{speech.Dispose();throw;}
 }
 public void Start(){
  var current=engine=CreateEngine();
  current.SpeechRecognized+=(s,e)=>{
   var result=e.Result;
   string word=result.Text.ToLowerInvariant();
   switch(word){
    case "click":case "mouse click":if(result.Confidence<.90f)return;break;
    case "start tracker":case "calibrate screens":case "next point":case "cancel calibration":
    case "start mouse":case "stop mouse":case "stop listening":if(result.Confidence<.80f)return;break;
    default:return;
   }
   long at=clock.ElapsedMilliseconds;
   Post(current,()=>{
    if(clock.ElapsedMilliseconds-at>400||at-last<700)return;
    last=at;command(word);
   });
  };
  current.RecognizeCompleted+=(s,e)=>Post(current,failed);
  current.SetInputToDefaultAudioDevice();
  current.RecognizeAsync(RecognizeMode.Multiple);
 }
 void Post(SpeechRecognitionEngine source,Action task){
  try{ui.BeginInvoke(new Action(()=>{if(engine==source&&!ui.IsDisposed)task();}));}
  catch(InvalidOperationException){}
 }
 public void Dispose(){
  var old=engine;engine=null;
  if(old==null)return;
  try{old.RecognizeAsyncCancel();}catch(InvalidOperationException){}
  old.Dispose();
 }
}

class Home:Form {
 Button mouseButton,trackerButton,calibrateButton,headMode,airMode;
 Label pointerHint,tapHint;
 public bool Handheld {get;private set;}
 public Action<bool> SelectMode;
 public void ShowMode(bool air){
  Handheld=air;
  headMode.BackColor=air?Color.White:accent;headMode.ForeColor=air?ink:Color.White;
  airMode.BackColor=air?accent:Color.White;airMode.ForeColor=air?Color.White:ink;
  tap.Enabled=!air;
  tapHint.Text=air?"Head Mouse only":"Lightly tap the shell";
  calibrateButton.Text=air?"Calibrate Air Mouse":"Calibrate screens";
  pointerHint.Text=air?"1 squeeze left  •  2 right  •  3 middle  •  Ctrl+Alt+H stops":"Space + right tilt clicks     •     Ctrl+Alt+H stops Head Mouse";
  RefreshMouse();
 }
 Label mouseStatus;
 CheckBox precision,dwell,tap;
 public Action<bool> TapChanged;
 CheckBox voice,shortClick;
 PointerVoice listener;
 Label voiceNote;
 public Action<string> VoiceCommand;
 public bool Listening {get{return listener!=null;}}
 public void StopListening(){voice.Checked=false;}
 void Listen(){
  if(listener!=null){listener.Dispose();listener=null;}
  voiceNote.Text="Offline • default microphone";
  if(!voice.Checked)return;
  dwell.Checked=false;
  try{
   listener=new PointerVoice(this,word=>{
    if(word=="click"&&!shortClick.Checked)return;
    VoiceCommand(word=="mouse click"?"click":word);
   },()=>{
    StopListening();voiceNote.Text="Listening stopped. Check your microphone.";
   });
   listener.Start();
   VoiceStatus();
  }catch(Exception){
   StopListening();voiceNote.Text="Check microphone access and US English speech.";
  }
 }
 void VoiceStatus(){
  if(Listening)voiceNote.Text="Mic on • say "+(shortClick.Checked?"“click”":"“mouse click”")+"\n“Stop listening” turns mic off";
 }
 NumericUpDown delay;
 public Action StartTracking,ToggleMouse,Calibrate,OpenDial;
 public Action<bool,bool,int> Configure;
 public Action RefreshMouse;
 string mousePrefs=System.IO.Path.Combine(Application.StartupPath,"AirBridge.pointer.txt");
 public void ApplyPointer(){
  if(Configure!=null)Configure(precision.Checked,dwell.Checked,(int)(delay.Value*1000));
 }
 public void SyncMouse(bool tracking,bool ready,bool on,bool calibrating,string note){
  trackerButton.Text=tracking?"Stop tracker":"Start tracker";
  trackerButton.Enabled=ready&&!calibrating;
  headMode.Enabled=airMode.Enabled=!calibrating;
  mouseButton.Text=(on?"Stop ":"Enable ")+(Handheld?"Air Mouse":"Head Mouse");
  // Space is the clutch. Avoid activating Stop when the key is released.
  if(on&&Handheld&&mouseButton.Focused)airMode.Focus();
  mouseButton.BackColor=on?Color.FromArgb(152,54,47):accent;
  mouseButton.Enabled=calibrateButton.Enabled=!calibrating;
  mouseStatus.Text=note;
 }
 void PointerCard(Panel panel){
  headMode=Btn(panel,"Head Mouse",18,17,120,()=>SelectMode(false));
  airMode=Btn(panel,"Air Mouse",142,17,113,()=>SelectMode(true));
  headMode.BackColor=accent;headMode.ForeColor=Color.White;
  mouseStatus=Write(panel,"Start tracking to use your AirPods as a pointer.",266,10,402,52,13,false);
  trackerButton=Btn(panel,"Start tracker",18,68,174,()=>StartTracking());
  calibrateButton=Btn(panel,"Calibrate screens",202,68,188,()=>Calibrate());
  mouseButton=Btn(panel,"Enable Head Mouse",400,68,268,()=>ToggleMouse());
  mouseButton.BackColor=accent;mouseButton.ForeColor=Color.White;
  precision=new SlideSwitch{Bounds=new Rectangle(22,127,298,34),Text="Precision mode",Checked=true};
  dwell=new SlideSwitch{Bounds=new Rectangle(22,224,298,34),Text="Dwell click"};
  delay=new NumericUpDown{Bounds=new Rectangle(24,264,65,28),Minimum=.5m,Maximum=5,Increment=.1m,DecimalPlaces=1,Value=1.5m,AccessibleName="Hover time in seconds"};
  tap=new SlideSwitch{Bounds=new Rectangle(365,224,298,34),Text="Earbud tap (beta)"};
  panel.Controls.AddRange(new Control[]{precision,dwell,delay,tap});
  Write(panel,"seconds",94,262,72,30,14,false);
  Write(panel,"Steady small movements",23,164,292,26,13,false);
  Write(panel,"Hold still to click",170,264,152,26,13,false);
  tapHint=Write(panel,"Lightly tap the shell",366,264,292,26,13,false);
  voice=new SlideSwitch{Bounds=new Rectangle(365,127,298,34),Text="Voice click"};
  panel.Controls.Add(voice);
  shortClick=new SlideSwitch{Bounds=new Rectangle(366,330,295,32),Text="Allow “click”"};
  panel.Controls.Add(shortClick);
  shortClick.CheckedChanged+=(s,e)=>VoiceStatus();
  voiceNote=Write(panel,"Offline • default microphone",366,160,298,55,13,false);
  voice.CheckedChanged+=(s,e)=>{if(voice.Checked)tap.Checked=false;Listen();};
  dwell.CheckedChanged+=(s,e)=>{if(dwell.Checked){tap.Checked=false;StopListening();}};
  tap.CheckedChanged+=(s,e)=>{
   if(tap.Checked){dwell.Checked=false;StopListening();}
   if(TapChanged!=null)TapChanged(tap.Checked);
  };
  Disposed+=(s,e)=>{if(listener!=null)listener.Dispose();};
  Btn(panel,"Head Dial",22,328,298,()=>OpenDial());
  try{
   if(System.IO.File.Exists(mousePrefs)){
    var values=System.IO.File.ReadAllLines(mousePrefs);
    delay.Value=int.Parse(values[0])/1000m;precision.Checked=bool.Parse(values[1]);
   }
  }catch{mouseStatus.Text="Using default pointer settings.";}
  EventHandler save=(s,e)=>{
   ApplyPointer();
   try{System.IO.File.WriteAllLines(mousePrefs,new[]{((int)(delay.Value*1000)).ToString(),precision.Checked.ToString()});}
   catch{mouseStatus.Text="Could not save pointer settings.";}
  };
  precision.CheckedChanged+=save;delay.ValueChanged+=save;
  dwell.CheckedChanged+=(s,e)=>ApplyPointer();
 }
 Label state,buds,route,mic,format,ear,history,listenNote;
 Button link,drop,usb,air,settings,updates,both,leftOnly,rightOnly,gestures;
 bool offer;
 CheckBox auto;
 ProgressBar meter;
 MonitorAudio monitor=new MonitorAudio();
 Timer clock=new Timer{Interval=150};
 string id;
 Color ink=Brand.Ink,accent=Brand.Accent;
 Action<BudListen> setListen;
 Label Write(Control parent,string text,int x,int y,int w,int h,float size,bool bold){
 var label=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=ink,BackColor=Color.Transparent,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,GraphicsUnit.Pixel)};
 parent.Controls.Add(label);return label;}
 Panel Card(int x,int y,int w,int h){
 var p=new Panel{Bounds=new Rectangle(x,y,w,h),ForeColor=ink,BackColor=Color.FromArgb(209,235,226)};
 Brand.Round(p,21);Controls.Add(p);return p;}
 Button Btn(Control p,string title,int x,int y,int w,Action click){
 var b=new Button{Bounds=new Rectangle(x,y,w,36),Text=title,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(233,249,243),ForeColor=ink,Cursor=Cursors.Hand};
 Brand.Round(b,18);b.FlatAppearance.BorderSize=0;b.FlatAppearance.BorderColor=Color.FromArgb(202,221,211);b.Click+=(s,e)=>click();p.Controls.Add(b);return b;}
 readonly ContextMenuStrip preferences=new ContextMenuStrip();
 void OpenSettings(){preferences.Show(settings,0,settings.Height);}
 void PaintListen(BudListen mode){
 both.BackColor=mode==BudListen.Both?accent:Color.White;both.ForeColor=mode==BudListen.Both?Color.White:ink;
 leftOnly.BackColor=mode==BudListen.SoloLeft?accent:Color.White;leftOnly.ForeColor=mode==BudListen.SoloLeft?Color.White:ink;
 rightOnly.BackColor=mode==BudListen.SoloRight?accent:Color.White;rightOnly.ForeColor=mode==BudListen.SoloRight?Color.White:ink;
 }
 protected override void WndProc(ref Message m){
  base.WndProc(ref m);
  if(m.Msg==0x84 && m.Result==(IntPtr)1){
   var pt=PointToClient(Cursor.Position);
   if(pt.Y>=0&&pt.Y<settingsTop&&GetChildAtPoint(pt)==null)m.Result=(IntPtr)2;
  }
 }
 int settingsTop;
 public Home(Icon icon,Action connect,Action leave,Action yeti,Action pods,CheckBox detection,Action macros,Action<BudListen> listenMode){
 Icon=icon;Text="AirBridge "+Updates.Current+" | Target Aim";BackColor=Brand.Mist;Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);
 setListen=listenMode;
 StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(740,712);
 Brand.Title(this,26,8,186);
 Btn(this,"\u2212",630,19,38,()=>WindowState=FormWindowState.Minimized).AccessibleName="Minimize";
 Btn(this,"\u00d7",676,19,38,Hide).AccessibleName="Close to tray";
 var audioSettings=preferences.Items.Add("Sound settings",null,(s,e)=>Process.Start(offer?"ms-settings:bluetooth":"ms-settings:sound"));
 preferences.Opening+=(s,e)=>audioSettings.Text=offer?"Bluetooth settings":"Sound settings";
 var manage=new ToolStripMenuItem("Disable ear detection during Air Mouse"){Checked=Macros.ManageEars};
 manage.Click+=(s,e)=>{
  try{
   var path=Macros.EarPreference;
   if(Macros.ManageEars)System.IO.File.Delete(path);
   else{System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));System.IO.File.WriteAllText(path,"enabled");}
   manage.Checked=Macros.ManageEars;
  }catch(Exception){MessageBox.Show(this,"Could not save the ear detection preference.");}
 };
 preferences.Items.Add(manage);
 var reverse=new ToolStripMenuItem("Reverse Air Mouse left/right");
 preferences.Opening+=(s,e)=>reverse.Checked=AirDirection.Reversed;
 reverse.Click+=(s,e)=>{
  if(!AirDirection.Toggle())MessageBox.Show(this,"Could not save horizontal direction.");
  reverse.Checked=AirDirection.Reversed;
 };
 preferences.Items.Add(reverse);
 preferences.Items.Add(new ToolStripSeparator());
 var tint=new ToolStripLabel("Opacity "+WindowTint.DefaultPercent+"%");
 preferences.Items.Add(tint);
 var slider=new TrackBar{Minimum=55,Maximum=100,Value=WindowTint.DefaultPercent,TickStyle=TickStyle.None,AutoSize=false,
  Bounds=new Rectangle(322,25,120,28),AccessibleName="Window opacity percent",BackColor=Brand.Mist,
  Enabled=!SystemInformation.HighContrast};
 if(SystemInformation.HighContrast)tint.Text="High contrast";
 slider.ValueChanged+=(s,e)=>{tint.Text="Opacity "+slider.Value+"%";WindowTint.Set(slider.Value);};
 preferences.Items.Add(new ToolStripControlHost(slider){AutoSize=false,Size=new Size(190,32)});
 Disposed+=(s,e)=>preferences.Dispose();
 Shown+=(s,e)=>WindowTint.Attach(this,true);

 settings=Btn(this,"Settings",454,19,166,OpenSettings);
 var top=Card(26,79,688,96);top.BackColor=Color.FromArgb(218,242,231);
 var image=new BudArt{BackColor=top.BackColor,Bounds=new Rectangle(9,10,76,76)};top.Controls.Add(image);
 state=Write(top,"AirPods Pro",92,14,358,34,21,true);buds=Write(top,"",93,49,358,28,14,false);
 link=Btn(top,"Connect",462,8,210,connect);link.Bounds=new Rectangle(462,8,210,36);link.BackColor=accent;link.ForeColor=Color.White;
 drop=Btn(top,"Disconnect from this PC",462,52,210,leave);drop.Bounds=new Rectangle(462,52,210,36);
 var p=Card(26,236,337,169);Write(p,"Windows output",18,10,288,32,17,true);
 route=Write(p,"",18,48,300,26,14,false);format=Write(p,"",18,77,295,24,14,true);format.ForeColor=accent;
 meter=new ProgressBar{Bounds=new Rectangle(20,111,294,9),Style=ProgressBarStyle.Continuous};p.Controls.Add(meter);
 Write(p,"Live output level",18,130,296,27,13,false);
 var q=Card(377,236,337,169);Write(q,"Microphone",18,10,290,32,17,true);
 mic=Write(q,"",18,48,300,26,14,false);
 usb=Btn(q,"Yeti Orb",18,83,145,yeti);air=Btn(q,"AirPods",172,83,145,pods);
 Write(q,"Yeti is preferred on each connection.",18,130,305,26,13,false);
 var r=Card(26,415,337,123);auto=new SlideSwitch{Bounds=new Rectangle(20,12,299,32),Text="Automatic ear detection",Checked=detection.Checked};
 detection.EnabledChanged+=(s,e)=>{auto.Enabled=detection.Enabled;auto.Checked=detection.Enabled&&detection.Checked;};
 auto.CheckedChanged+=(s,e)=>{if(detection.Enabled)detection.Checked=auto.Checked;};detection.CheckedChanged+=(s,e)=>auto.Checked=detection.Checked;
 r.Controls.Add(auto);ear=Write(r,"",18,47,300,26,14,true);
 Write(r,"Remove one to pause. Return it within 45 seconds to resume supported players.",18,74,300,47,13,false);
 var t=Card(377,415,337,123);Write(t,"Stem controls",18,8,295,28,17,true);
 Write(t,"Squeeze once       Play or pause\nTwice / three times       Next / previous\nPress and hold       Listening mode or Siri",18,38,306,83,14,false);
 var listen=Card(26,548,688,78);Write(listen,"AirPods listen mode",18,8,400,26,17,true);
 both=Btn(listen,"Both",18,36,140,()=>setListen(BudListen.Both));
 leftOnly=Btn(listen,"Left only",168,36,140,()=>setListen(BudListen.SoloLeft));
 rightOnly=Btn(listen,"Right only",318,36,140,()=>setListen(BudListen.SoloRight));
 listenNote=Write(listen,"Manual preference. Windows cannot mute one bud.",470,36,200,36,13,false);
 PaintListen(BudListen.Both);
 var pointer=Card(26,236,688,390);PointerCard(pointer);
 var nav=Card(26,185,688,41);nav.BackColor=Color.FromArgb(189,222,209);
 var pointerTab=Btn(nav,"Pointer",4,3,224,()=>{});
 var audioTab=Btn(nav,"Audio",232,3,224,()=>{});
 gestures=Btn(nav,"Gestures",460,3,224,macros);
 gestures.AccessibleName="Gestures and macros";
 Action<bool> page=audioPage=>{
  SuspendLayout();
  pointer.Visible=!audioPage;
  p.Visible=q.Visible=r.Visible=t.Visible=listen.Visible=audioPage;
  pointerTab.BackColor=audioPage?nav.BackColor:Color.FromArgb(234,250,242);pointerTab.ForeColor=ink;
  audioTab.BackColor=audioPage?Color.FromArgb(234,250,242):nav.BackColor;audioTab.ForeColor=ink;
  gestures.BackColor=nav.BackColor;
  ResumeLayout();
 };
 pointerTab.Click+=(s,e)=>page(false);audioTab.Click+=(s,e)=>page(true);
 page(false);
 history=Write(this,"",26,629,688,36,13,false);history.AutoEllipsis=false;
 updates=Btn(this,"Check for updates",26,668,210,()=>Updates.Show(this));
 pointerHint=Write(this,"Space + right tilt clicks     •     Ctrl+Alt+H stops Head Mouse",251,668,463,36,13,true);
 using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 settingsTop=top.Top;Brand.Round(this,24);
 history.BackColor=pointerHint.BackColor=Brand.Mist;Brand.Round(history,10);Brand.Round(pointerHint,10);


 clock.Tick+=(s,e)=>{if(RefreshMouse!=null)RefreshMouse();};
 clock.Tick+=(s,e)=>{if(!meter.Visible)return;meter.Value=monitor.Read(id);format.Text=monitor.format;};
 VisibleChanged+=(s,e)=>clock.Enabled=Visible;
 FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
 }
 public void SyncListen(BudListen mode,string note){
 PaintListen(mode);
 if(!string.IsNullOrEmpty(note))listenNote.Text=note;
 }
 public void Sync(string status,string levels,string output,string input,string sensor,string device,string note,Button connect,Button leave,Button y,Button a,bool bluetooth){
 if(note!="")history.Text=note;
 else if(state.Text!=status)history.Text=DateTime.Now.ToShortTimeString()+"    "+status;
 state.Text=status;buds.Text=levels;route.Text=output;mic.Text=input;ear.Text=sensor;id=device;
 link.Text=connect.Text;link.Enabled=connect.Enabled;
 drop.Text=leave.Text;drop.Enabled=leave.Enabled;
 offer=bluetooth;
 usb.Enabled=y.Enabled;air.Enabled=a.Enabled;usb.BackColor=y.BackColor;usb.ForeColor=y.ForeColor;air.BackColor=a.BackColor;air.ForeColor=a.ForeColor;
 }
#if AIRBRIDGE_TEST
 public int CheckLayout(){
 int n=0;
 n+=UiFit.Check(drop);n+=UiFit.Check(link);
 n+=UiFit.Check(gestures);
 n+=UiFit.Check(headMode);n+=UiFit.Check(airMode);
 n+=UiFit.Check(mouseButton);n+=UiFit.Check(trackerButton);n+=UiFit.Check(calibrateButton);
 n+=UiFit.Check(tap);n+=UiFit.Check(dwell);
 if(settings.Text!="Settings"||preferences.Items.Count!=6)UiFit.Miss(ref n,"Settings menu");
 n+=UiFit.Check(settings);
 history.Text=Copy.Held;n+=UiFit.Check(history);
 history.Text=Copy.Failed+" (0x80070057)";n+=UiFit.Check(history);
 history.Text=Copy.Restored;n+=UiFit.Check(history);
 n+=UiFit.Check(updates);
 n+=UiFit.Check(both);n+=UiFit.Check(leftOnly);n+=UiFit.Check(rightOnly);
 return n;}
#endif
}
