using System;
using System.Drawing;
using System.Numerics;

static class AirMouseTests {
 sealed class Sink:ICursorSink {
  public CursorBounds Bounds {get{return new CursorBounds(-1920,-120,3840,1200);}}
  public Point At;
  public int Moves,Clicks;
  public bool TryGetPosition(out int x,out int y){x=At.X;y=At.Y;return true;}
  public bool MoveTo(int x,int y){At=new Point(x,y);Moves++;return true;}
  public bool LeftDown(){Clicks++;return true;}
  public bool LeftUp(){return true;}
 }
 static byte[] Packet(double y,double p,double r){
  var packet=new byte[48];
  Buffer.BlockCopy(new[]{y,p,r},0,packet,24,24);
  return packet;
 }
 public static int Run(){
  int bad=0,checks=0;
  Action<bool,string> check=(ok,name)=>{checks++;if(!ok)UiFit.Miss(ref bad,"Air Mouse "+name);};
  var screen=new Rectangle(-1920,-120,1920,1080);
  var sink=new Sink();
  var guide=new AirMouseCalibration(screen,sink);
  check(guide.Capture(0)!=null,"no samples");
  guide.Sample(0,0,0,0);
  check(sink.At==AirMouseMap.Target(screen,0),"live center");
  guide.Sample(40,-12,5,0);
  check(sink.At.X>-960&&sink.At.Y<420,"cursor moves before any capture");
  guide.Sample(60,double.NaN,0,0);
  check(sink.Moves==2,"invalid preview");
  for(int i=80;i<240;i+=20)guide.Sample(i,12,0,0);
  check(guide.Capture(240)!=null&&guide.Step==0,"moving capture");
  guide.Restart();
  // Grip axes deliberately differ from the worn AirPods conventions.
  double[] yaw={179,-171,170,169,-170},pitch={5,22,21,-11,-12},roll={0,3,-3,-2,2};
  long now=300;
  for(int i=0;i<3;i++){
   for(int j=0;j<12;j++,now+=20)guide.Sample(now,i==1?-12:0,i==2?-8:0,0);
   check(guide.Capture(now)==null&&guide.Step==i+1,"capture "+i);
   if(i<2)check(guide.Capture(now)!=null,"no double capture");
  }
  var aim=AirMouseMap.Load(screen,guide.Data);
  check(aim!=null,"three point fit");
  if(aim==null)return bad;
  check(aim.Map(-12,-8,0)==new Point(-1,959),"comfortable bottom right");
  check(aim.Map(12,8,0)==new Point(-1920,-120),"top left");
  check(aim.Map(0,0,35)==AirMouseMap.Target(screen,0),"ignore twist");
  check(aim.Map(AirMouseMap.Pose(-12,-8,0)*AirMouseMap.Pose(0,0,32))==aim.Map(-12,-8,0),"ignore twist while pointing");
  check(AirMouseMap.Aim(screen,new[]{Quaternion.Identity,AirMouseMap.Pose(10,0,0),AirMouseMap.Pose(8,0,0)})==null,"parallel directions");
  for(int j=0;j<25;j++,now+=20)guide.Sample(now,-12,-8,0);
  check(sink.At.X>=-2&&sink.At.Y>=958,"live bottom right");
  guide.Adjust(25,0);
  var tuned=AirMouseMap.Load(screen,guide.Data);
  var baseline=aim.Map(-5,-3,0);
  check(tuned.Map(-5,-3,0).X>baseline.X&&tuned.Map(-5,-3,0).Y==baseline.Y,"independent saved sensitivity");
  guide.Adjust(0,50);
  check(AirMouseMap.Load(screen,guide.Data).Map(-5,-3,0).Y>baseline.Y,"vertical gain");
  check(guide.Capture(now+500)!=null,"stale review");
  var legacy=new Quaternion[5];
  for(int i=0;i<5;i++)legacy[i]=AirMouseMap.Pose(yaw[i],pitch[i],roll[i]);
  var map=AirMouseMap.Load(screen,AirMouseMap.Serialize(legacy));
  check(map!=null,"round trip");
  if(map==null)return bad;
  for(int i=0;i<5;i++){
   var target=AirMouseMap.Target(screen,i);
   check(map.Map(yaw[i],pitch[i],roll[i])==target,"exact point "+i);

  }
  check(sink.Clicks==0,"no calibration clicks");
  check(map.Map(158,-27,-3)==new Point(-1,959),"edge projection");
  check(AirMouseMap.Load(screen,"bad")==null,"malformed");
  check(AirMouseMap.Load(screen,guide.Data.Replace(",","NaN,"))==null,"nonfinite");
  check(AirMouseMap.Fit(screen,new[]{Quaternion.Identity,AirMouseMap.Pose(8,0,0),AirMouseMap.Pose(-8,0,0)})==null,"flat sweep");
  guide.Restart();
  check(guide.Step==0&&!guide.Fresh(now),"restart clears captures");
  var controller=new HeadMouseController(sink);
  controller.SetAirMouse(map);
  bool freeze=false;
  controller.SpaceHeld=()=>freeze;
  for(int i=0;i<50;i++,now+=20)controller.PushPacket(Packet(170,21,-3),now,true);
  check(sink.At==AirMouseMap.Target(screen,2),"actual controller matches preview");
  freeze=true;
  for(int j=0;j<50;j++,now+=20)controller.PushPacket(Packet(j<25?150:179,5,0),now,true);
  check(sink.Clicks==0&&sink.At==AirMouseMap.Target(screen,2),"freeze without tilt click");
  freeze=false;
  for(int i=0;i<50;i++,now+=20)controller.PushPacket(Packet(179,5,0),now,true);
  check(sink.At==AirMouseMap.Target(screen,0),"resume absolute");
  controller.PushPacket(Packet(170,21,-3),now+600,true);
  check(sink.At==AirMouseMap.Target(screen,0),"gap neutral");
  // Multi-monitor: virtual desktop with negative origins and dead gaps.
  var monitors=new[]{
   new Rectangle(0,0,1920,1080),new Rectangle(1920,290,1366,768),
   new Rectangle(621,1080,960,640),new Rectangle(-2160,-2033,2160,3840)};
  var desktop=new Rectangle(-2160,-2033,5446,3840);
  var wide=new AirMouseCalibration(desktop,sink,monitors);
  for(int i=0;i<3;i++){
   for(int j=0;j<12;j++,now+=20)wide.Sample(now,i==1?-12:0,i==2?-8:0,0);
   check(wide.Capture(now)==null,"wide capture "+i);
  }
  var wideMap=AirMouseMap.Load(desktop,wide.Data);
  check(wideMap!=null,"wide fit");
  if(wideMap==null)return bad;
  {
   check(wideMap.Map(0,0,0)==AirMouseMap.Target(desktop,0),"wide center");
   check(wideMap.Map(-12,-8,0)==new Point(desktop.Right-1,desktop.Bottom-1),"wide bottom right");
   check(wideMap.Map(12,8,0)==new Point(desktop.Left,desktop.Top),"wide top left");
   // Center of the right-hand monitor is reachable by pointing right.
   var rightCenter=wideMap.Map(-7,-3,0);
   check(monitors[1].Contains(rightCenter),"wide right monitor reachable");
  }
  for(int j=0;j<25;j++,now+=20)wide.Sample(now,-12,-8,0);
  bool visible=false;
  foreach(var m in monitors)if(m.Contains(sink.At))visible=true;
  check(visible,"wide preview lands on a monitor");
  int gx=2500,gy=100;
  HeadMouseController.Project(Array.ConvertAll(monitors,
   m=>new CursorBounds(m.Left,m.Top,m.Width,m.Height)),ref gx,ref gy);
  check(gx==2500&&gy==290,"gap projects to nearest visible pixel");
  var kept=new[]{new CursorBounds(0,0,1920,1080),new CursorBounds(1920,290,1366,768)};
  controller.Displays=kept;
  controller.SetAirMouse(wideMap);
  check(controller.Displays==kept,"SetAirMouse keeps every display");
  // Stem squeezes: play/pause left, next right, previous middle.
  var stem=new StemDecider();
  check(stem.Push(StemDecider.PlayPause,true,1000)==StemAction.Left,"stem left");
  check(stem.Push(StemDecider.PlayPause,true,1100)==StemAction.None,"stem repeat held");
  check(stem.Push(StemDecider.PlayPause,false,1150)==StemAction.None,"stem release");
  check(stem.Push(StemDecider.PlayPause,true,1200)==StemAction.None,"stem debounce");
  check(stem.Push(StemDecider.PlayPause,false,1210)==StemAction.None,"stem release again");
  check(stem.Push(StemDecider.PlayPause,true,1400)==StemAction.Left,"stem second squeeze");
  check(stem.Push(StemDecider.NextTrack,true,1500)==StemAction.Right,"stem right");
  check(stem.Push(StemDecider.PrevTrack,true,1600)==StemAction.Middle,"stem middle");
  check(stem.Push(0x41,true,1700)==StemAction.None&&!StemDecider.IsMedia(0x41),"stem ignores other keys");
  check(StemDecider.IsMedia(StemDecider.PlayPause)&&StemDecider.IsMedia(StemDecider.NextTrack),"stem media keys");
  stem.Reset();
  check(stem.Push(StemDecider.NextTrack,true,1650)==StemAction.Right,"stem reset clears debounce");
  Console.WriteLine("Air Mouse "+checks+" checks, "+bad+" failed");
  return bad;
 }
}
