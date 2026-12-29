using System;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class BudPicker:Form {
 public char Choice {get;private set;}
 public BudPicker(){
  Text="AirBridge Point & Squeeze | Choose your AirPod";
  StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
  MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(510,214);
  BackColor=Color.FromArgb(12,25,44);ForeColor=Color.White;
  Font=new Font("Segoe UI",16,GraphicsUnit.Pixel);
  Controls.Add(new Label{Text="Which AirPod are you holding?",TextAlign=ContentAlignment.MiddleCenter,
   Bounds=new Rectangle(0,12,510,48),Font=new Font("Segoe UI Semibold",23,GraphicsUnit.Pixel)});
  foreach(char bud in "LR"){
   var b=new Button{Text=AirMouseMap.BudLabel(bud)+"  ("+bud+")",FlatStyle=FlatStyle.Flat,
    Bounds=new Rectangle(bud=='L'?24:265,76,221,66),BackColor=Color.FromArgb(24,48,80),
    ForeColor=Color.FromArgb(86,237,200)};
   b.Click+=(s,e)=>SelectBud(bud);Controls.Add(b);
  }
  Controls.Add(new Label{Text="Click a button or press L or R. Esc cancels.",TextAlign=ContentAlignment.MiddleCenter,
   Bounds=new Rectangle(0,151,510,46)});
 }
 void SelectBud(char bud){Choice=bud;DialogResult=DialogResult.OK;}
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  if(key==Keys.Enter||key==Keys.Space)return true;
  if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
  if(key==Keys.L||key==Keys.R){SelectBud(key==Keys.L?'L':'R');return true;}
  return base.ProcessCmdKey(ref msg,key);
 }
}

sealed class AirMouseGuide:Form {
 readonly TargetGuide session;
 readonly Stopwatch clock=Stopwatch.StartNew();
 readonly Timer refresh=new Timer{Interval=40};

 readonly Rectangle screen;
 readonly Rectangle[] monitors;
 readonly Func<bool> available;
 string warning;
 long warningUntil;
 public string Data {get{return session.Data;}}
 public char Bud {get{return session.Bud;}}
 public string BudName {get{return AirMouseMap.BudLabel(Bud);}}
 // display is the virtual desktop spanning every monitor; monitors are the
 // physical screens inside it and primary anchors the instruction text, so
 // the words never land in a gap between displays.
 public AirMouseGuide(Rectangle display,Rectangle[] displays,Rectangle primary,char chosen,Func<bool> ready){
  screen=display;monitors=displays.OrderByDescending(m=>m==primary).ThenBy(m=>m.X).ToArray();if(chosen!='L'&&chosen!='R')throw new ArgumentException("Choose an AirPod first.");available=ready;
  session=new TargetGuide(screen,monitors){Bud=chosen};
  Text="AirBridge • Air Mouse calibration";
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
  StartPosition=FormStartPosition.Manual;Bounds=screen;
  TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;
  BackColor=Color.FromArgb(12,25,44);Cursor=Cursors.Arrow;
  KeyUp+=(s,e)=>{
   if(e.KeyCode==Keys.Escape)Close();
   else if(e.KeyCode==Keys.Space&&clock.ElapsedMilliseconds>500)CapturePoint();
   else if(e.KeyCode==Keys.C&&!session.Learned){session.RecenterPreview();Invalidate();}
   else if(e.KeyCode==Keys.H){warning=session.FlipHorizontal()?null:"Could not save horizontal direction.";warningUntil=clock.ElapsedMilliseconds+2500;Invalidate();}
   else if(e.KeyCode==Keys.V&&!session.Learned){session.FlipEarlyY=!session.FlipEarlyY;session.RecenterPreview();Invalidate();}
   else if((e.KeyCode==Keys.D||e.KeyCode==Keys.A)&&session.Map==null){session.ToggleHold(e.KeyCode==Keys.A);warning=null;Invalidate();}
   else if(e.KeyCode==Keys.Back&&Bud!=0){
    if(session.Count>0)session.Undo();warning=null;
    Invalidate();
   }
  };
  Shown+=(s,e)=>{Bounds=screen;Activate();clock.Restart();StartStem();refresh.Start();};
  refresh.Tick+=(s,e)=>{
   if(!available()){Close();return;}
   Invalidate();
  };
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x0319&&StemClicks.GuideCommand(m.LParam)){m.Result=(IntPtr)1;return;}
  base.WndProc(ref m);
 }
 int presses;
 bool stem;
 long accepted=-1000;
 void StartStem(){
  stem=StemClicks.Start(this,()=>Visible&&Bud!=0&&DialogResult==DialogResult.None,()=>{
   long stamp=clock.ElapsedMilliseconds;
   BeginInvoke(new Action(()=>{if(!IsDisposed&&Visible&&Bud!=0&&clock.ElapsedMilliseconds-stamp<500){presses++;CapturePoint();}}));
  });
  Invalidate();
 }
 protected override void Dispose(bool disposing){
  if(disposing){if(Bud!=0)StemClicks.Stop();refresh.Dispose();}
  base.Dispose(disposing);
 }
 public void Sample(double yaw,double pitch,double roll){
  if(!Visible||Bud==0||DialogResult!=DialogResult.None)return;
  session.Sample(clock.ElapsedMilliseconds,yaw,pitch,roll);
  if(!ContainsFocus){session.ResetHold();return;}
  if(session.Map==null&&session.HoldPercent==100)CapturePoint();
 }
 public void CapturePoint(){
  long now=clock.ElapsedMilliseconds;
  if(Bud==0||!available()||now-accepted<600)return;
  if(session.Map!=null){
   if(session.Fresh(now))DialogResult=DialogResult.OK;
   return;
  }
  warning=session.Capture(now);warningUntil=now+2600;
  if(warning==null)accepted=now;
  Invalidate();
 }
 void Target(Graphics g,Point p,Color color,bool active){
  using(var pen=new Pen(color,active?4:2)){
   int r=active?25:10;
   g.DrawEllipse(pen,p.X-r,p.Y-r,r*2,r*2);
   if(active){
    g.DrawEllipse(pen,p.X-8,p.Y-8,16,16);
    g.DrawLine(pen,p.X-34,p.Y,p.X-20,p.Y);g.DrawLine(pen,p.X+20,p.Y,p.X+34,p.Y);
    g.DrawLine(pen,p.X,p.Y-34,p.X,p.Y-20);g.DrawLine(pen,p.X,p.Y+20,p.X,p.Y+34);
   }
  }
 }
#if AIRBRIDGE_TEST
 // Exercise the real paint path without starting the tracker, hook or media session.
 internal Point PaintSample(Bitmap image,double yaw,double pitch){
  session.Sample(clock.ElapsedMilliseconds,yaw,pitch,0);
  using(var g=Graphics.FromImage(image))
  using(var e=new PaintEventArgs(g,new Rectangle(Point.Empty,image.Size))){
   g.Clear(BackColor);OnPaint(e);
  }
  return new Point(session.Preview.X-screen.Left,session.Preview.Y-screen.Top);
 }
#endif
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  Color mint=Color.FromArgb(86,237,200),gold=Color.FromArgb(255,202,93),muted=Color.FromArgb(176,199,225);
  bool review=session.Map!=null;
  long now=clock.ElapsedMilliseconds;
  bool live=session.Fresh(now);
  int index=session.Count/5,step=session.Count%5;
  for(int i=0;i<monitors.Length;i++){
   var box=monitors[i];box.Offset(-screen.Left,-screen.Top);
   int bh=Math.Max(16,Math.Min(26,box.Width/40));
   string command=stem?"Squeeze once or press Space":"Press Space";
   string title=review?"Test your aim":i==index?"Point your wrist at gold. Keep a steady grip.":"Look for the gold target on screen "+(index+1);
   string note=!live?"Waiting for motion from the tracker":warning!=null&&now<warningUntil?warning:
    review?command+" to save":i==index?(session.AutoHold?"Hold still   "+session.HoldPercent+"%   •   "+(session.Precision?"A":"D")+" turns off auto capture":command+"   •   D 1.4s / A 2s hold"):"Point "+(session.Count+1)+" of "+monitors.Length*5;
   using(var font=new Font("Segoe UI Semibold",bh,GraphicsUnit.Pixel)){
    Action<string,int,Color> write=(str,y,c)=>TextRenderer.DrawText(g,str,font,new Rectangle(box.Left+8,box.Top+y,box.Width-16,bh*2),c,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    write("SCREEN "+(i+1)+"    /    "+BudName+"    /    "+session.Count+" of "+monitors.Length*5,box.Height/4-bh*2,mint);
    write(title,box.Height/4,Color.White);
    if(StemClicks.EarStatus!="")write(StemClicks.EarStatus,box.Height*3/4+bh*2,muted);
    if(live&&!review&&i==index)write(session.Learned?"Mint ring shows estimated aim":"Ignore the ring until 3 points   •   H / V flip   •   C centers",box.Height/4+bh*2,mint);
    if(live&&(review||i==index))write(string.Format("Yaw {0:F1}°    Pitch {1:F1}°    Roll {2:F1}°    •    Presses {3}",session.Yaw,session.Pitch,session.Roll,presses)+(StemClicks.Direct?"   •   Direct":""),box.Height/10-bh,muted);
    write(note,box.Height*3/4-bh*2,live&&warning==null?mint:gold);
    write((AirDirection.Reversed?"H   Reversed":"H   Normal")+"    •    Backspace   Undo    •    Esc   Cancel",box.Height*3/4,muted);
   }
   if(!review&&i==index){
    for(int j=0;j<step;j++)Target(g,AirMouseMap.Target(box,j),mint,false);
    Target(g,AirMouseMap.Target(box,step),gold,true);
   }
  }
  if(session.HasPreview&&live){
   // Keep the gold capture target visible inside the larger mint ring.
   var x=session.Preview.X-screen.Left;var y=session.Preview.Y-screen.Top;
   using(var outline=new Pen(BackColor,8))
   using(var ring=new Pen(mint,4)){
    g.DrawEllipse(outline,x-39,y-39,78,78);
    g.DrawEllipse(ring,x-39,y-39,78,78);
   }
  }
 }
}
