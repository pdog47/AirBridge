using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed class AirMouseGuide:Form {
 static readonly string[] names={"Center","Point right","Point down","Test your aim"};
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
  BackColor=Color.FromArgb(12,25,44);Cursor=Cursors.Arrow;
  float scale=Math.Max(.8f,Math.Min(1.8f,Math.Min(textArea.Width/900f,textArea.Height/680f)));
  heading=new Font("Segoe UI Semibold",30*scale,GraphicsUnit.Pixel);
  body=new Font("Segoe UI",18*scale,GraphicsUnit.Pixel);
  small=new Font("Segoe UI Semibold",15*scale,GraphicsUnit.Pixel);
  KeyUp+=(s,e)=>{
   if(e.KeyCode==Keys.Escape)Close();
   if(e.KeyCode==Keys.Space)CapturePoint();
   if(e.KeyCode==Keys.R){session.Restart();warning=null;Invalidate();}
  };
  Shown+=(s,e)=>{Bounds=screen;Activate();refresh.Start();};
  Deactivate+=(s,e)=>{if(Visible&&DialogResult==DialogResult.None)Close();};
  refresh.Tick+=(s,e)=>{
   if(!available()){Close();return;}
   Invalidate();
  };
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  if(session.Step==3){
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
  if(!Visible||!ContainsFocus||DialogResult!=DialogResult.None)return;
  var old=session.CursorPoint;
  session.Sample(clock.ElapsedMilliseconds,yaw,pitch,roll);
  foreach(var p in new[]{old,session.CursorPoint})
   Invalidate(new Rectangle(p.X-screen.Left-36,p.Y-screen.Top-36,72,72));
 }
 public void CapturePoint(){
  if(!ContainsFocus||!available())return;
  bool review=session.Step==3;
  warning=session.Capture(clock.ElapsedMilliseconds);warningUntil=clock.ElapsedMilliseconds+1800;
  if(review&&warning==null)DialogResult=DialogResult.OK;
  Invalidate();
 }
 void Line(Graphics g,string text,Font font,Color color,int y){
  TextRenderer.DrawText(g,text,font,new Rectangle(textArea.Left+4,y-font.Height,textArea.Width-8,font.Height*2),
   color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  int step=session.Step,h=body.Height,mid=textArea.Top+textArea.Height/2;
  Color mint=Color.FromArgb(86,237,200),gold=Color.FromArgb(255,202,93),muted=Color.FromArgb(176,199,225);
  bool fresh=session.Fresh(clock.ElapsedMilliseconds);
  Line(g,"AIRBRIDGE    /    AIR MOUSE     •     "+(step==3?"2 / 2    MOUSE":"1 / 2    WRIST    •    "+(step+1)+" OF 3"),small,mint,mid-5*h);
  Line(g,names[step],heading,Color.White,mid-3*h);
  if(step==3&&monitors!=null)foreach(var m in monitors){
   var box=new Rectangle(m.Left-screen.Left,m.Top-screen.Top,m.Width,m.Height);
   using(var pen=new Pen(Color.FromArgb(66,90,116),2))g.DrawRectangle(pen,box);
   var c=new Point(box.Left+box.Width/2,box.Top+box.Height/2);
   using(var pen=new Pen(mint,2)){
    g.DrawEllipse(pen,c.X-14,c.Y-14,28,28);
    g.DrawLine(pen,c.X-22,c.Y,c.X-14,c.Y);g.DrawLine(pen,c.X+14,c.Y,c.X+22,c.Y);
    g.DrawLine(pen,c.X,c.Y-22,c.X,c.Y-14);g.DrawLine(pen,c.X,c.Y+14,c.X,c.Y+22);
   }
  }
  for(int i=0;i<(step==3?5:3);i++){
   var p=step==3?AirMouseMap.Target(ClientRectangle,i):AirMouseMap.GuideTarget(textArea,i);
   bool active=step<3&&i==step;
   using(var pen=new Pen(active?gold:step==3||i<step?mint:Color.FromArgb(66,90,116),active?4:2)){
    int r=active?25:10;
    g.DrawEllipse(pen,p.X-r,p.Y-r,r*2,r*2);
    if(active){
     g.DrawEllipse(pen,p.X-8,p.Y-8,16,16);
     g.DrawLine(pen,p.X-34,p.Y,p.X-20,p.Y);g.DrawLine(pen,p.X+20,p.Y,p.X+34,p.Y);
     g.DrawLine(pen,p.X,p.Y-34,p.X,p.Y-20);g.DrawLine(pen,p.X,p.Y+20,p.X,p.Y+34);
    }
   }
  }
  string action=voice?"Press Space or say “next point”":"Press Space";
  Line(g,step==3?session.Sensitivity:step==0?"Speaker end toward the screens. Aim at center, relaxed grip.":step==1?"Turn right as far as feels comfortable.":"Return to center, then angle down comfortably.",body,Color.White,mid+3*h);
  Line(g,action+(step==3?" to save.":" to capture."),body,Color.White,mid+4*h+4);
  string status=!fresh?"Waiting for motion • Check that the handheld AirPod is streaming":
   warning!=null&&clock.ElapsedMilliseconds<warningUntil?warning:
   step<3?"Follow the direction. The ring does not need to touch the target.":"Point at every screen center and corner. Arrows tune sensitivity.";
  Line(g,status,small,!fresh||status==warning?gold:mint,mid+5*h+9);
  Line(g,"R   Restart         •         Esc   Cancel",small,muted,textArea.Bottom-h);
  if(fresh){
   int x=session.CursorPoint.X-screen.Left,y=session.CursorPoint.Y-screen.Top;
   using(var outline=new Pen(BackColor,8))
   using(var ring=new Pen(mint,4)){
    g.DrawEllipse(outline,x-17,y-17,34,34);g.DrawEllipse(ring,x-17,y-17,34,34);
    g.FillEllipse(Brushes.White,x-4,y-4,8,8);
   }
  }
 }
}
