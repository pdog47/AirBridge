using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;

class Home:Form {
 Label state,buds,route,mic,format,ear,history,listenNote;
 Button link,drop,usb,air,settings,updates,both,leftOnly,rightOnly,gestures;
 bool offer;
 CheckBox auto;
 ProgressBar meter;
 MonitorAudio monitor=new MonitorAudio();
 Timer clock=new Timer{Interval=150};
 string id;
 Color ink=Color.FromArgb(28,36,48),accent=Color.FromArgb(0,99,177);
 Action<BudListen> setListen;
 Label Write(Control parent,string text,int x,int y,int w,int h,float size,bool bold){
 var label=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=ink,BackColor=Color.Transparent,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,GraphicsUnit.Pixel)};
 parent.Controls.Add(label);return label;}
 Panel Card(int x,int y,int w,int h){
 var p=new Panel{Bounds=new Rectangle(x,y,w,h),BackColor=Color.White};
 p.Paint+=(s,e)=>e.Graphics.DrawRectangle(Pens.Gainsboro,0,0,p.Width-1,p.Height-1);Controls.Add(p);return p;}
 Button Btn(Control p,string title,int x,int y,int w,Action click){
 var b=new Button{Bounds=new Rectangle(x,y,w,36),Text=title,FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderColor=Color.FromArgb(211,220,230);b.Click+=(s,e)=>click();p.Controls.Add(b);return b;}
 void OpenSettings(){Process.Start(offer?"ms-settings:bluetooth":"ms-settings:sound");}
 void PaintListen(BudListen mode){
 both.BackColor=mode==BudListen.Both?accent:Color.White;both.ForeColor=mode==BudListen.Both?Color.White:ink;
 leftOnly.BackColor=mode==BudListen.SoloLeft?accent:Color.White;leftOnly.ForeColor=mode==BudListen.SoloLeft?Color.White:ink;
 rightOnly.BackColor=mode==BudListen.SoloRight?accent:Color.White;rightOnly.ForeColor=mode==BudListen.SoloRight?Color.White:ink;
 }
 public Home(Icon icon,Action connect,Action leave,Action yeti,Action pods,CheckBox detection,Action macros,Action<BudListen> listenMode){
 Icon=icon;Text="AirBridge";BackColor=Color.FromArgb(242,246,251);Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);
 setListen=listenMode;
 StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(740,700);
 Write(this,"Home",25,14,160,44,29,true);
 gestures=Btn(this,"Gestures && macros",300,19,210,macros);
 settings=Btn(this,"Sound settings",530,19,184,OpenSettings);
 var top=Card(26,72,688,96);top.BackColor=Color.FromArgb(224,239,253);
 var image=new PictureBox{Image=icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Bounds=new Rectangle(19,19,56,56)};top.Controls.Add(image);
 state=Write(top,"AirPods Pro",92,14,358,34,21,true);buds=Write(top,"",93,49,358,28,14,false);
 link=Btn(top,"Connect",462,8,210,connect);link.Bounds=new Rectangle(462,8,210,36);link.BackColor=accent;link.ForeColor=Color.White;
 drop=Btn(top,"Disconnect from this PC",462,52,210,leave);drop.Bounds=new Rectangle(462,52,210,36);
 var p=Card(26,182,337,179);Write(p,"Windows output",18,10,288,32,17,true);
 route=Write(p,"",18,48,300,26,14,false);format=Write(p,"",18,77,295,24,14,true);format.ForeColor=accent;
 meter=new ProgressBar{Bounds=new Rectangle(20,111,294,9),Style=ProgressBarStyle.Continuous};p.Controls.Add(meter);
 Write(p,"Live output level",18,130,296,27,13,false);
 var q=Card(377,182,337,179);Write(q,"Microphone",18,10,290,32,17,true);
 mic=Write(q,"",18,48,300,26,14,false);
 usb=Btn(q,"Yeti Orb",18,83,145,yeti);air=Btn(q,"AirPods",172,83,145,pods);
 Write(q,"Yeti is preferred on each connection.",18,130,305,26,13,false);
 var r=Card(26,375,337,131);auto=new CheckBox{Bounds=new Rectangle(20,12,299,32),Text="Automatic ear detection",Checked=detection.Checked};
 auto.CheckedChanged+=(s,e)=>detection.Checked=auto.Checked;detection.CheckedChanged+=(s,e)=>auto.Checked=detection.Checked;
 r.Controls.Add(auto);ear=Write(r,"",18,47,300,26,14,true);
 Write(r,"Remove one to pause. Return it within 45 seconds to resume supported players.",18,74,300,47,13,false);
 var t=Card(377,375,337,131);Write(t,"Stem controls",18,8,295,28,17,true);
 Write(t,"Squeeze once       Play or pause\nTwice / three times       Next / previous\nPress and hold       Listening mode or Siri",18,38,306,83,14,false);
 var listen=Card(26,520,688,78);Write(listen,"AirPods listen mode",18,8,400,26,17,true);
 both=Btn(listen,"Both",18,36,140,()=>setListen(BudListen.Both));
 leftOnly=Btn(listen,"Left only",168,36,140,()=>setListen(BudListen.SoloLeft));
 rightOnly=Btn(listen,"Right only",318,36,140,()=>setListen(BudListen.SoloRight));
 listenNote=Write(listen,"Manual preference. Windows cannot mute one bud.",470,36,200,36,13,false);
 PaintListen(BudListen.Both);
 history=Write(this,"",26,610,692,36,13,false);history.AutoEllipsis=false;
 updates=Btn(this,"Check for updates",26,652,210,()=>Updates.Show(this));
 using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 clock.Tick+=(s,e)=>{meter.Value=monitor.Read(id);format.Text=monitor.format;};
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
 offer=bluetooth;settings.Text=bluetooth?"Bluetooth settings":"Sound settings";
 usb.Enabled=y.Enabled;air.Enabled=a.Enabled;usb.BackColor=y.BackColor;usb.ForeColor=y.ForeColor;air.BackColor=a.BackColor;air.ForeColor=a.ForeColor;
 }
#if AIRBRIDGE_TEST
 public int CheckLayout(){
 int n=0;
 n+=UiFit.Check(drop);n+=UiFit.Check(link);
 n+=UiFit.Check(gestures);
 settings.Text="Bluetooth settings";n+=UiFit.Check(settings);settings.Text="Sound settings";
 n+=UiFit.Check(settings);
 history.Text=Copy.Held;n+=UiFit.Check(history);
 history.Text=Copy.Failed+" (0x80070057)";n+=UiFit.Check(history);
 history.Text=Copy.Restored;n+=UiFit.Check(history);
 n+=UiFit.Check(updates);
 n+=UiFit.Check(both);n+=UiFit.Check(leftOnly);n+=UiFit.Check(rightOnly);
 return n;}
#endif
}
