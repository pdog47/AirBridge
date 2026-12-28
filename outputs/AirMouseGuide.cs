using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class AirMouseGuide:Form {
 static readonly string[] names={"Center","Point right","Point down"};
 static readonly string[] corners={"top-left","top-right","bottom-right","bottom-left"};
 readonly AirMouseCalibration session;
 readonly Stopwatch clock=Stopwatch.StartNew();
 readonly Timer refresh=new Timer{Interval=100};
 readonly bool voice;
 readonly Rectangle screen;
 readonly Rectangle[] monitors;
 readonly Rectangle textArea;
 readonly Font heading,body,small;
 readonly Func<bool> available;
 string warning;
 long warningUntil;
 public string Data {get{return session.Data;}}
 public char Bud {get{return session.Bud;}}
 public string BudName {get{return session.BudName;}}
 // display is the virtual desktop spanning every monitor; monitors are the
 // physical screens inside it and primary anchors the instruction text, so
 // the words never land in a gap between displays.
 public AirMouseGuide(Rectangle display,Rectangle[] displays,Rectangle primary,bool listening,Func<bool> ready){
  screen=display;monitors=displays;voice=listening;available=ready;
  textArea=new Rectangle(primary.Left-screen.Left,primary.Top-screen.Top,primary.Width,primary.Height);
  session=new AirMouseCalibration(screen,new WindowsCursorSink(),monitors);
  Text="AirBridge • Air Mouse calibration";
  AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
  StartPosition=FormStartPosition.Manual;Bounds=screen;
  TopMost=true;ShowInTaskbar=false;DoubleBuffered=true;
  BackColor=Color.FromArgb(1,2,3);TransparencyKey=BackColor;Cursor=Cursors.Arrow;
  float scale=Math.Max(.8f,Math.Min(1.8f,Math.Min(textArea.Width/900f,textArea.Height/680f)));
  heading=new Font("Segoe UI Semibold",30*scale,GraphicsUnit.Pixel);
  body=new Font("Segoe UI",18*scale,GraphicsUnit.Pixel);
  small=new Font("Segoe UI Semibold",15*scale,GraphicsUnit.Pixel);
  KeyUp+=(s,e)=>{
   if(e.KeyCode==Keys.Escape)Close();
   else if(session.Phase==0&&e.KeyCode==Keys.L)Pick('L');
   else if(session.Phase==0&&e.KeyCode==Keys.R)Pick('R');
   else if(e.KeyCode==Keys.Space)CapturePoint();
   else if(e.KeyCode==Keys.Back||e.KeyCode==Keys.R){session.Restart();warning=null;Invalidate();}
  };
  MouseClick+=(s,e)=>{
   if(session.Phase!=0)return;
   if(BudBox(true).Contains(e.Location))Pick('L');
   else if(BudBox(false).Contains(e.Location))Pick('R');
  };
  Shown+=(s,e)=>{Bounds=screen;Activate();refresh.Start();};
  refresh.Tick+=(s,e)=>{
   if(!available()){Close();return;}
   Invalidate();
  };
 }
 Rectangle BudBox(bool left){
  int w=Math.Min(320,textArea.Width/3),h=110;
  int mid=textArea.Left+textArea.Width/2,y=textArea.Top+textArea.Height/2+40;
  return new Rectangle(left?mid-w-16:mid+16,y,w,h);
 }
 void Pick(char bud){if(session.ChooseBud(bud)){warning=null;Invalidate();}}
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  if(session.Phase==0&&(key==Keys.Left||key==Keys.Right)){
   Pick(key==Keys.Left?'L':'R');return true;
  }
  if(session.Phase==2){
   switch(key){
    case Keys.Left:session.Adjust(-5,0);break;
    case Keys.Right:session.Adjust(5,0);break;
    case Keys.Up:session.Adjust(0,5);break;
    case Keys.Down:session.Adjust(0,-5);break;
    default:return base.ProcessCmdKey(ref msg,key);
   }
   Invalidate();return true;
  }
  return base.ProcessCmdKey(ref msg,key);
 }
 protected override void Dispose(bool disposing){
  if(disposing){refresh.Dispose();heading.Dispose();body.Dispose();small.Dispose();}
  base.Dispose(disposing);
 }
 public void Sample(double yaw,double pitch,double roll){
  if(!Visible||DialogResult!=DialogResult.None)return;
  session.Sample(clock.ElapsedMilliseconds,yaw,pitch,roll);
  Invalidate();
 }
 public void CapturePoint(){
  if(!available())return;
  bool verified=session.Phase==4;
  warning=session.Capture(clock.ElapsedMilliseconds);warningUntil=clock.ElapsedMilliseconds+2600;
  if(verified&&warning==null)DialogResult=DialogResult.OK;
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
 void Line(Graphics g,string text,Font font,Color color,int y){
  TextRenderer.DrawText(g,text,font,new Rectangle(textArea.Left+4,y-font.Height,textArea.Width-8,font.Height*2),
   color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  int phase=session.Phase,step=session.Step,h=body.Height,mid=textArea.Top+textArea.Height/2;
  Color mint=Color.FromArgb(86,237,200),gold=Color.FromArgb(255,202,93),muted=Color.FromArgb(176,199,225);
  Color panel=Color.FromArgb(12,25,44);
  bool fresh=session.Fresh(clock.ElapsedMilliseconds);
  // Opaque panel only on the primary monitor. Other monitors stay
  // transparent except outlines and targets, so video there stays visible.
  using(var brush=new SolidBrush(panel))g.FillRectangle(brush,textArea);
  if(phase>=2&&monitors!=null)foreach(var m in monitors){
   var box=new Rectangle(m.Left-screen.Left,m.Top-screen.Top,m.Width,m.Height);
   if(box==textArea)continue;
   using(var pen=new Pen(mint,2))g.DrawRectangle(pen,box);
   Target(g,new Point(box.Left+box.Width/2,box.Top+box.Height/2),mint,false);
  }
  string head=phase==0?"1 / 4    WHICH AIRPOD":
   phase==1?"2 / 4    WRIST    \u2022    "+(step+1)+" OF 3    \u2022    "+session.BudName.ToUpperInvariant():
   phase==2?"3 / 4    AIM    \u2022    "+session.BudName.ToUpperInvariant():
   "4 / 4    VERIFY CORNERS    \u2022    "+session.BudName.ToUpperInvariant();
  Line(g,"AIRBRIDGE    /    AIR MOUSE     \u2022     "+head,small,mint,mid-5*h);
  string title=phase==0?"Which AirPod are you holding?":
   phase==1?names[step]:phase==2?"Test your aim":
   phase==3?"Point "+corners[session.VerifyStep]:"Verified";
  Line(g,title,heading,Color.White,mid-3*h);
  if(phase==0){
   foreach(bool left in new[]{true,false}){
    var box=BudBox(left);
    using(var brush=new SolidBrush(Color.FromArgb(24,48,80)))g.FillRectangle(brush,box);
    using(var pen=new Pen(left?mint:gold,3))g.DrawRectangle(pen,box);
    TextRenderer.DrawText(g,left?"LEFT AirPod":"RIGHT AirPod",heading,box,Color.White,
     TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
   }
   Line(g,"Click one, or press L / R. Saved for that bud only.",body,Color.White,mid+3*h);
  }else if(phase==1){
   for(int i=0;i<3;i++)
    Target(g,AirMouseMap.GuideTarget(textArea,i),i==step?gold:i<step?mint:Color.FromArgb(66,90,116),i==step);
   Line(g,step==0?"Speaker end toward the screens. Aim at center.":
    step==1?"Turn right as far as feels comfortable.":
    "Return to center, then angle down comfortably. Ignore the ring vertically \u2014 it learns from this pose.",body,Color.White,mid+3*h);
  }else{
   for(int i=0;i<5;i++){
    bool active=phase==3&&i==session.VerifyStep+1;
    Target(g,AirMouseMap.Target(ClientRectangle,i),active?gold:mint,active);
   }
   Line(g,phase==2?session.Sensitivity:
    phase==3?"Point AT the "+corners[session.VerifyStep]+" target like a remote. Ignore the ring.":
    "Bottom-right lands bottom-right. Space saves this "+session.BudName+" profile.",body,Color.White,mid+3*h);
  }
  string action=voice?"Press Space or say \u201cnext point\u201d":"Press Space";
  if(phase!=0)Line(g,action+(phase==4?" to save.":phase==2?" to verify corners.":" to capture."),body,Color.White,mid+4*h+4);
  string status=!fresh&&phase>0?"Waiting for motion \u2022 Check that the "+session.BudName+" is streaming":
   warning!=null&&clock.ElapsedMilliseconds<warningUntil?warning:
   (phase==1||phase==3)&&fresh?(session.Steady?"steady \u2014 Space when ready":"hold still\u2026 tremor is fine"):
   session.Note!=null?session.Note:
   "Hold it exactly how you'll click: pinch grip, fingertip on the stem, tilted is fine. Same grip every pose.";
  Line(g,status,small,!fresh||status==warning?gold:mint,mid+5*h+9);
  Line(g,"Backspace   Restart         \u2022         Esc   Cancel",small,muted,textArea.Bottom-h);
  string raw=session.HasMotion?
   "motion: "+(fresh?"live":"stale")+"   yaw "+session.LastYaw.ToString("0.0")+
   "   pitch "+session.LastPitch.ToString("0.0")+
   "   roll "+session.LastRoll.ToString("0.0"):"motion: none yet";
  Line(g,raw,small,muted,textArea.Bottom-2*h);
  if(fresh&&phase>0){
   int x=session.CursorPoint.X-screen.Left,y=session.CursorPoint.Y-screen.Top;
   using(var outline=new Pen(panel,8))
   using(var ring=new Pen((phase==1||phase==3)&&!session.Steady?gold:mint,4)){
    g.DrawEllipse(outline,x-17,y-17,34,34);g.DrawEllipse(ring,x-17,y-17,34,34);
    g.FillEllipse(Brushes.White,x-4,y-4,8,8);
   }
  }
 }
}
