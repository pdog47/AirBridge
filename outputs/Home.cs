using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;

class Home:Form {
 Label state,buds,route,mic,format,ear,history;
 Button link,usb,air;
 CheckBox auto;
 ProgressBar meter;
 MonitorAudio monitor=new MonitorAudio();
 Timer clock=new Timer{Interval=150};
 string id;
 Color ink=Color.FromArgb(28,36,48),accent=Color.FromArgb(0,99,177);
 Label Write(Control parent,string text,int x,int y,int w,int h,float size,bool bold){
 var label=new Label{Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=ink,BackColor=Color.Transparent,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,GraphicsUnit.Pixel)};
 parent.Controls.Add(label);return label;}
 Panel Card(int x,int y,int w,int h){
 var p=new Panel{Bounds=new Rectangle(x,y,w,h),BackColor=Color.White};
 p.Paint+=(s,e)=>e.Graphics.DrawRectangle(Pens.Gainsboro,0,0,p.Width-1,p.Height-1);Controls.Add(p);return p;}
 Button Btn(Control p,string title,int x,int y,int w,Action click){
 var b=new Button{Bounds=new Rectangle(x,y,w,36),Text=title,FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderColor=Color.FromArgb(211,220,230);b.Click+=(s,e)=>click();p.Controls.Add(b);return b;}
 public Home(Icon icon,Action connect,Action yeti,Action pods,CheckBox detection,Action macros){
 Icon=icon;Text="AirBridge";BackColor=Color.FromArgb(242,246,251);Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);
 StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;AutoScaleMode=AutoScaleMode.None;
 ClientSize=new Size(740,548);
 Write(this,"Home",25,14,430,44,29,true);
 Btn(this,"Gestures && macros",369,19,190,macros);
 Btn(this,"Sound settings",572,19,142,()=>Process.Start("ms-settings:sound"));
 var top=Card(26,72,688,96);top.BackColor=Color.FromArgb(224,239,253);
 var image=new PictureBox{Image=icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Bounds=new Rectangle(19,19,56,56)};top.Controls.Add(image);
 state=Write(top,"AirPods Pro",92,14,412,34,21,true);buds=Write(top,"",93,49,420,28,14,false);
 link=Btn(top,"Connect",519,29,148,connect);link.BackColor=accent;link.ForeColor=Color.White;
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
 history=Write(this,"",26,512,692,28,13,false);
 using(var g=CreateGraphics()){float scale=g.DpiX/96f;Scale(new SizeF(scale,scale));}
 clock.Tick+=(s,e)=>{meter.Value=monitor.Read(id);format.Text=monitor.format;};
 VisibleChanged+=(s,e)=>clock.Enabled=Visible;
 FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
 }
 public void Sync(string status,string levels,string output,string input,string sensor,string device,Button connect,Button y,Button a){
 if(state.Text!=status)history.Text=DateTime.Now.ToShortTimeString()+"    "+status;
 state.Text=status;buds.Text=levels;route.Text=output;mic.Text=input;ear.Text=sensor;id=device;
 link.Text=connect.Text;link.Enabled=connect.Enabled;
 usb.Enabled=y.Enabled;air.Enabled=a.Enabled;usb.BackColor=y.BackColor;usb.ForeColor=y.ForeColor;air.BackColor=a.BackColor;air.ForeColor=a.ForeColor;
 }
}


