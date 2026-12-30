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
 // Drive a calibration to verified: bud, three poses, aim, four corners
 // pointed with the same pose offsets that reach the desktop corners.
 static string Calibrate(AirMouseCalibration guide,ref long now,char bud){
  if(!guide.ChooseBud(bud))return "bud";
  for(int i=0;i<3;i++){
   for(int j=0;j<12;j++,now+=20)guide.Sample(now,i==1?-12:0,i==2?-8:0,0);
   string e=guide.Capture(now);if(e!=null)return e;
  }
  string aim=guide.Capture(now);if(aim!=null)return aim;
  double[,] corner={{12,8},{-12,8},{-12,-8},{12,-8}};
  for(int round=0;round<3&&guide.Phase==3;round++)
   for(int i=0;i<4;i++){
    for(int j=0;j<12;j++,now+=20)guide.Sample(now,corner[i,0],corner[i,1],0);
    string e=guide.Capture(now);if(e!=null)return e;
   }
  return guide.Phase==4?null:"phase "+guide.Phase;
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
  {
   foreach(int code in new[]{14,46,47})
    check(StemDecider.AppCommand((long)(code|0x1000)<<16)==StemDecider.PlayPause,"app media command "+code);
   check(StemDecider.AppCommand(10<<16)==0,"volume cannot capture");
   check(StemClicks.StereoAirPods("Headphones (My Airpods)"),"stereo output");
   check(!StemClicks.StereoAirPods("Headset (My AirPods)")&&!StemClicks.StereoAirPods("AirPods Hands-Free")&&!StemClicks.StereoAirPods("TV"),"skip headset and unrelated outputs");
   var dwell=new TargetGuide(screen,new[]{screen}){Bud='R'};
   long tick=0;
   Action<double,double,int> wait=(y,p,n)=>{
    for(int j=0;j<n;j++,tick+=20)dwell.Sample(tick,y+.16*Math.Sin(j),p,0);
   };
   dwell.ToggleHold(true);
   wait(0,0,85);check(dwell.HoldPercent==84,"precision timing");
   wait(0,3,1);check(dwell.HoldPercent==0,"precision movement");
   tick+=500;wait(0,3,1);check(dwell.HoldPercent==0,"precision gap");
   wait(0,3,100);check(dwell.HoldPercent==100,"precision ready");
   dwell.ToggleHold(true);check(!dwell.AutoHold&&dwell.HoldPercent==0,"precision off");
   wait(0,0,80);check(dwell.HoldPercent==0,"hold opt-in");
   dwell.ToggleHold();wait(0,0,50);tick+=500;wait(0,0,30);
   check(dwell.HoldPercent<50,"gap cancels pending hold");
   wait(5,0,30);check(dwell.HoldPercent<50,"movement resets hold");
   double[,] positions={{0,0},{12,8},{-12,8},{-12,-8},{12,-8}};
   for(int i=0;i<5;i++){
    wait(positions[i,0],positions[i,1],74);
    check(dwell.HoldPercent==100&&dwell.Capture(tick)==null,"steady target "+i);
    wait(positions[i,0],positions[i,1],85);
    check(dwell.HoldPercent==0&&dwell.Count==i+1,"no repeat "+i);
   }
   wait(0,0,85);
   check(dwell.Map!=null&&dwell.HoldPercent==0,"review cannot auto-save");
   check(dwell.Map!=null&&dwell.Map.Map(0,6,0).Y<AirMouseMap.Target(screen,0).Y,"learned pitch independent of early inversion");
  }
  {
   var b=new Rectangle(-800,-600,800,600);
   var motion=new TargetGuide(b,new[]{b}){Bud='R'};
   var c=AirMouseMap.Target(b,0);
   check(!motion.HasPreview,"no ring before motion");
   motion.Sample(0,179,40,15);
   check(motion.HasPreview&&!motion.Learned&&motion.Preview==c,"first sample starts at physical center");
   motion.Sample(20,-179,40,15);
   check(Math.Abs(motion.Preview.X-c.X)<90,"wrap stays local");
   motion.Sample(300,0,0,0);
   check(motion.Preview==c,"resume resets approximate preview");
   motion.Sample(320,-6,5,0);
   check(motion.Preview.X<c.X-20&&motion.Preview.Y>c.Y+20,"corrected early yaw and pitch");
   motion.FlipHorizontal();
   motion.FlipEarlyY=false;
   motion.RecenterPreview();
   motion.Sample(325,0,0,0);motion.Sample(335,-6,5,0);
   check(motion.Preview.X>c.X+20&&motion.Preview.Y<c.Y-20,"vertical toggle only changes early pitch");
   motion.FlipEarlyY=true;
   motion.RecenterPreview();
   motion.Sample(340,20,30,0);
   check(motion.Preview==c&&motion.Count==0,"manual preview center");
   motion.Sample(360,20,30,10);
   check(motion.Preview==c,"finger roll does not steer early preview");
   motion.Sample(700,0,0,0);
   for(int k=1;k<=10;k++)motion.Sample(700+20*k,-7*k,0,0);
   int edge=motion.Preview.X;
   motion.Sample(920,-10,0,0);
   check(b.Contains(motion.Preview)&&motion.Preview.X<edge,"reverse from saturated edge");
   motion.FlipHorizontal();
   using(var ui=new AirMouseGuide(b,new[]{b},b,'L',()=>true))
   using(var image=new Bitmap(b.Width,b.Height)){
    var pt=ui.PaintSample(image,0,0);
    var ring=image.GetPixel(pt.X+39,pt.Y);
    var target=image.GetPixel(pt.X+25,pt.Y);
    check(pt==new Point(400,300)&&ring.G>200&&ring.R<130,"paint mint before capture");
    check(target.R>220&&target.B<130,"gold target visible within ring");
   }
  }
  {
   var rays=new[]{Quaternion.Identity,AirMouseMap.Pose(12,8,0),AirMouseMap.Pose(-12,8,0),AirMouseMap.Pose(-12,-8,0),AirMouseMap.Pose(12,-8,0)};
   var aimRay=AirMouseMap.Panels(screen,new[]{screen},rays,'L');
   var offCenter=AirMouseMap.Pose(-7,4,0);
   var rayBase=aimRay.Map(offCenter);
   foreach(float twist in new[]{-.9f,-.4f,.4f,.9f}){
    var point=aimRay.Map(offCenter*Quaternion.CreateFromAxisAngle(Vector3.UnitX,twist));
    check(Math.Abs(point.X-rayBase.X)<=1&&Math.Abs(point.Y-rayBase.Y)<=1,"off-axis pointing rejects twist "+twist);
   }
   var boxes=new[]{new Rectangle(0,0,1920,1080),new Rectangle(-1440,-1600,1440,2560)};
   var bounds=Rectangle.Union(boxes[0],boxes[1]);
   var guide2=new TargetGuide(bounds,boxes){Bud='R'};
   long tick=0;
   double[] ys={0,12,-12,-12,12,32,40,24,24,40};
   double[] ps={0,8,8,-8,-8,14,29,29,-1,-1};
   Action<int> feed=i=>{
    for(int k=0;k<18;k++,tick+=20)guide2.Sample(tick,ys[i],ps[i],0);
    guide2.Sample(tick,ys[i]+6,ps[i],0);
   };
   check(guide2.Capture(tick)!=null,"no motion cannot capture");
   feed(0);check(guide2.Capture(tick+300)!=null,"stale trigger");
   tick+=600;
   feed(0);check(guide2.Capture(tick)==null,"capture center");
   feed(0);check(guide2.Capture(tick)!=null,"duplicate aim");
   guide2.Undo();check(guide2.Count==0,"undo center");
   for(int i=0;i<10;i++){
    if(i==5){
     guide2.Sample(tick,ys[i],ps[i],0);
     check(guide2.HasPreview&&!guide2.Learned&&guide2.Preview==AirMouseMap.Target(boxes[1],0),"next screen preview starts at its own center");
     tick+=20;
    }
    feed(i);
    if(i%5<3)check(guide2.HasPreview&&boxes[i/5].Contains(guide2.Preview),"early preview stays on active display "+i);
    if(i==1)guide2.RecenterPreview();
    check(guide2.Capture(tick)==null,"squeeze target "+i);
    if(i==2){
     check(guide2.HasPreview&&guide2.Learned,"three points switch ring to fitted position");
     guide2.Sample(tick,-6,0,0);
     var unflipped=guide2.Preview;
     guide2.FlipHorizontal();
     check(unflipped.X>960&&guide2.Preview.X<960&&guide2.Preview.Y==unflipped.Y,"flip during partial calibration");
     guide2.FlipHorizontal();
     guide2.Sample(tick,0,0,0);
     check(guide2.Preview==new Point(960,540),"neutral on main monitor");
     guide2.Sample(tick+20,0,4,0);
     int above=guide2.Preview.Y;
     guide2.Sample(tick+40,0,-4,0);
     check(above<500&&guide2.Preview.Y>580,"vertical motion before lower targets");
     tick+=100;
    }
   }
   string beforeFlip=guide2.Data;
   var liveBefore=guide2.Map.Map(12,8,0);
   guide2.FlipHorizontal();
   var liveAfter=guide2.Map.Map(12,8,0);
   check(liveBefore.X<200&&liveAfter.X>1600&&liveBefore.Y==liveAfter.Y&&beforeFlip==guide2.Data,"live horizontal flip preserves height and pose data");
   var mirror=AirMouseMap.Load(bounds,guide2.Data);
   check(mirror!=null&&mirror.Map(12,8,0).X>1600&&mirror.Map(40,29,0).X>-500,"review mirror persists on both screens");
   guide2.FlipHorizontal();
   check(beforeFlip==guide2.Data,"double mirror restores poses");
   var saved=AirMouseMap.Load(bounds,guide2.Data);
   check(saved!=null&&saved.Bud=='R',"reload measured targets");
   if(saved!=null){
    for(int i=0;i<10;i++){
     var actual=saved.Map(ys[i],ps[i],0);
     var want=AirMouseMap.Target(boxes[i/5],i%5);
     check(Math.Abs(actual.X-want.X)<=1&&Math.Abs(actual.Y-want.Y)<=1,"replay measured target "+i);
    }
    var between=saved.Map(-6,0,0);
    check(between.X>1250&&between.X<1600&&Math.Abs(between.Y-540)<20,"interpolate right");
   }
   guide2.Undo();check(guide2.Count==9&&guide2.Map==null,"undo review");
   check(AirMouseMap.Load(bounds,"targets1|R|0,0,1920,1080|bad")==null,"reject malformed target profile");
  }
  var sink=new Sink();
  check(StemClicks.EarLabel("stem:ear:off-requested").Contains("unconfirmed")&&StemClicks.EarLabel("stem:ear:device-off").Contains("reported off"),"ear request is distinct from confirmation");
  check(StemClicks.PressName("stem:4")=="Long"&&StemClicks.DirectKey("stem:4")==0,"long squeeze diagnostic only");
  check(StemClicks.PressName("stem:role:1")==""&&StemClicks.DirectKey("stem:role:1")==0,"role update never clicks");
  check(StemClicks.TestDirectCapture(),"all direct reports counted and only single captures");
  var direct=new StemDecider();
  check(direct.Command(StemClicks.DirectKey("stem:1"),1000)==StemAction.Left,"direct left");
  check(direct.Command(StemDecider.PlayPause,1100)==StemAction.None,"no duplicate media click");
  check(direct.Command(StemClicks.DirectKey("stem:2"),1300)==StemAction.Right,"direct right");
  check(direct.Command(StemClicks.DirectKey("stem:3"),1600)==StemAction.Middle,"direct middle");
  check(StemClicks.DirectKey("stem:on")==0,"subscription never clicks");
  var guide=new AirMouseCalibration(screen,sink);
  check(guide.Phase==0&&guide.Capture(0)!=null,"bud choice first");
  check(!guide.ChooseBud('X')&&guide.ChooseBud('R')&&guide.BudName=="Right AirPod","choose right bud");
  check(guide.Capture(0)!=null,"no samples");
  for(int i=0;i<=320;i+=40)guide.Sample(i,0,0,0);
  check(sink.At==AirMouseMap.Target(screen,0),"live center after settle");
  guide.Sample(360,-12,5,0);
  check(sink.At.X>-960&&sink.At.Y==420,"no vertical preview before down pose");
  int moves=sink.Moves;
  guide.Sample(380,double.NaN,0,0);
  check(sink.Moves==moves,"invalid preview");
  guide.Restart();guide.ChooseBud('R');
  for(int i=400;i<=800;i+=20)guide.Sample(i,(i-400)/10.0,0,0);
  check(guide.Capture(800)!=null&&guide.Step==0,"moving capture");
  guide.Restart();guide.ChooseBud('R');
  // Grip axes deliberately differ from the worn AirPods conventions.
  double[] yaw={179,-171,170,169,-170},pitch={5,22,21,-11,-12},roll={0,3,-3,-2,2};
  long now=900;
  for(int i=0;i<3;i++){
   for(int j=0;j<12;j++,now+=20)guide.Sample(now,i==1?-12:0,i==2?-8:0,0);
   check(guide.Capture(now)==null&&guide.Step==i+1,"capture "+i);
   if(i<2)check(guide.Capture(now)!=null,"no double capture");
  }
  check(guide.Phase==2,"aim phase after poses");
  check(guide.Capture(now)==null&&guide.Phase==3,"aim to verify");
  {
   double[,] corner={{12,8},{-12,8},{-12,-8},{12,-8}};
   for(int i=0;i<4;i++){
    for(int j=0;j<12;j++,now+=20)guide.Sample(now,corner[i,0],corner[i,1],0);
    check(guide.Capture(now)==null,"verify corner "+i);
   }
  }
  check(guide.Phase==4,"verified bottom right");
  var aim=AirMouseMap.Load(screen,guide.Data);
  check(aim!=null&&aim.Bud=='R'&&aim.SignX==1&&aim.SignY==1,"bud and signs saved");
  string savedData=guide.Data;
  check(aim!=null,"three point fit");
  if(aim==null)return bad;
  check(aim.Map(-12,-8,0)==new Point(-1,959),"comfortable bottom right");
  check(aim.Map(12,8,0)==new Point(-1920,-120),"top left");
  check(aim.Map(0,0,35)==AirMouseMap.Target(screen,0),"ignore twist");
  check(aim.Map(AirMouseMap.Pose(-12,-8,0)*AirMouseMap.Pose(0,0,32))==aim.Map(-12,-8,0),"ignore twist while pointing");
  check(AirMouseMap.Aim(screen,new[]{Quaternion.Identity,AirMouseMap.Pose(10,0,0),AirMouseMap.Pose(8,0,0)})==null,"parallel directions");
  for(int j=0;j<25;j++,now+=20)guide.Sample(now,-12,-8,0);
  check(sink.At.X>=-2&&sink.At.Y>=958,"live bottom right");
  var baseline=aim.Map(-5,-3,0);
  var tunedData=savedData.Split('|');tunedData[1]="125";
  var tuned=AirMouseMap.Load(screen,string.Join("|",tunedData));
  check(tuned.Map(-5,-3,0).X>baseline.X&&tuned.Map(-5,-3,0).Y==baseline.Y,"independent saved sensitivity");
  tunedData[2]="150";
  check(AirMouseMap.Load(screen,string.Join("|",tunedData)).Map(-5,-3,0).Y>baseline.Y,"vertical gain");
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
  check(AirMouseMap.Load(screen,savedData.Replace(",","NaN,"))==null,"nonfinite");
  check(AirMouseMap.Fit(screen,new[]{Quaternion.Identity,AirMouseMap.Pose(8,0,0),AirMouseMap.Pose(-8,0,0)})==null,"flat sweep");
  guide.Restart();
  check(guide.Step==0&&guide.Phase==0&&guide.Bud==0&&!guide.Fresh(now),"restart clears captures and bud");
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
  check(Calibrate(wide,ref now,'L')==null,"wide calibrate left bud");
  var wideMap=AirMouseMap.Load(desktop,wide.Data);
  check(wideMap!=null&&wideMap.Bud=='L',"wide fit left bud");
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
  // Bud separation: a Left profile never loads as Right and vice versa;
  // a pre-0.17.1 profile has no bud and must not be applied.
  check(AirMouseMap.Load(screen,savedData.Replace("|R|","|L|")).Bud=='L',"bud field parses");
  check(AirMouseMap.Load(screen,savedData.Replace("|R|","|X|"))==null,"bad bud rejected");
  var oldParts=savedData.Split('|');
  var unspecified=AirMouseMap.Load(screen,oldParts[0]+"|"+oldParts[1]+"|"+oldParts[2]);
  check(unspecified!=null&&unspecified.Bud==0,"old profile unspecified bud");
  // Inversion detection: simulated corner landings.
  {
   var targets=new Point[4];
   for(int i=0;i<4;i++)targets[i]=AirMouseMap.Target(screen,i+1);
   var c=AirMouseMap.Target(screen,0);
   Func<int,int,Point[]> landed=(fx,fy)=>{
    var m=new Point[4];
    for(int i=0;i<4;i++)m[i]=new Point(c.X+fx*(targets[i].X-c.X),c.Y+fy*(targets[i].Y-c.Y));
    return m;
   };
   bool flipX,flipY;
   check(AirMouseVerify.Evaluate(screen,targets,landed(1,1),out flipX,out flipY)&&!flipX&&!flipY,"verify neither inverted");
   check(!AirMouseVerify.Evaluate(screen,targets,landed(-1,1),out flipX,out flipY)&&flipX&&!flipY,"verify inverted X");
   check(!AirMouseVerify.Evaluate(screen,targets,landed(1,-1),out flipX,out flipY)&&!flipX&&flipY,"verify inverted Y");
   check(!AirMouseVerify.Evaluate(screen,targets,landed(-1,-1),out flipX,out flipY)&&flipX&&flipY,"verify both inverted");
   var oneOff=landed(1,1);oneOff[0]=targets[2];
   check(!AirMouseVerify.Evaluate(screen,targets,oneOff,out flipX,out flipY)&&!flipX&&!flipY,"verify one bad corner no flip");
   var shortBr=landed(1,1);shortBr[2]=new Point(c.X+40,c.Y+30);
   check(!AirMouseVerify.Evaluate(screen,targets,shortBr,out flipX,out flipY),"verify bottom right too short");
  }
  // Flip persistence: signs survive a save/load round trip and flip mapping.
  {
   var flipped=AirMouseMap.Load(screen,savedData.Replace("|1|1","|-1|-1"));
   check(flipped!=null&&flipped.SignX==-1&&flipped.SignY==-1,"signs persist");
   check(flipped.Map(-12,-8,0)==new Point(screen.Left,screen.Top),"flipped map mirrors");
  }
  // Audio guard decisions: restore only an AirPods steal.
  check(AudioGuardDecider.Restore("speakers",false,"pods",true)=="speakers","audio restore steal");
  check(AudioGuardDecider.Restore("speakers",false,"speakers",false)==null,"audio unchanged");
  check(AudioGuardDecider.Restore("speakers",false,"soundbar",false)==null,"audio deliberate change kept");
  check(AudioGuardDecider.Restore("pods",true,"pods",true)==null,"audio snapshot already airpods");
  check(AudioGuardDecider.Restore("",false,"pods",true)==null,"audio no snapshot");
  check(AudioGuardDecider.Restore("speakers",false,"",false)==null,"audio no current");
  check(AudioGuardDecider.Adopt("speakers","soundbar",false),"audio adopt deliberate");
  check(!AudioGuardDecider.Adopt("speakers","pods",true),"audio never adopt airpods");
  check(!AudioGuardDecider.Adopt("speakers","speakers",false),"audio adopt same is no-op");
  {
   var names=new System.Collections.Generic.Dictionary<string,string>{{"pods","AirPods Pro"},{"spk","Speakers (Realtek(R) Audio)"}};
   check(AudioGuardDecider.IsAirPods("pods",names)&&!AudioGuardDecider.IsAirPods("spk",names)&&!AudioGuardDecider.IsAirPods("gone",names),"audio endpoint names");
  }
  // Preview recenter: baseline settled while picked up rotated, then the
  // bud aims at center; ring saturates, auto-recenters, returns to center.
  {
   var g2=new AirMouseCalibration(screen,sink);g2.ChooseBud('R');
   for(int i=0;i<=320;i+=40)g2.Sample(i,80,0,0);
   for(int i=420;i<=3600;i+=100)g2.Sample(i,0,0,0);
   var c=AirMouseMap.Target(screen,0);
   check(g2.Note!=null&&g2.Note.Contains("recentered"),"preview auto-recenter note");
   check(Math.Abs(sink.At.X-c.X)<80&&Math.Abs(sink.At.Y-c.Y)<80,"preview ring back near center");
   check(g2.LastYaw==0&&g2.HasMotion,"raw motion exposed");
  }
  // Settle ignores a wild first sample while picking the bud up.
  {
   var g3=new AirMouseCalibration(screen,sink);g3.ChooseBud('L');
   g3.Sample(0,80,0,0);
   for(int i=40;i<=360;i+=40)g3.Sample(i,0,0,0);
   var c=AirMouseMap.Target(screen,0);
   check(Math.Abs(sink.At.X-c.X)<80,"settle skips pickup sample");
  }
  // One Euro filter: tremor attenuated, step settles, sweep low lag.
  {
   var f=new AirMouseFilter();double ox=0,oy=0;
   for(int i=0;i<50;i++)f.Filter(i*20,100+(i%2==0?6:-6),100,out ox,out oy);
   check(Math.Abs(ox-100)<2.5,"filter attenuates jitter");
   var f2=new AirMouseFilter();
   f2.Filter(0,0,0,out ox,out oy);
   for(int i=1;i<=25;i++)f2.Filter(i*20,500,500,out ox,out oy);
   check(Math.Abs(ox-500)<5,"filter step settles");
   var f3=new AirMouseFilter();f3.Filter(0,0,0,out ox,out oy);
   for(int i=1;i<=10;i++)f3.Filter(i*16,i*160,0,out ox,out oy);
   check(ox>1400,"filter fast sweep low lag");
   var f4=new AirMouseFilter();
   for(int i=0;i<20;i++)f4.Filter(i*20,200+(i%2==0?1:-1),200,out ox,out oy);
   check(Math.Abs(ox-200)<1.5,"filter deadband holds rest");
  }
  // Tremor capture: oscillating a few degrees in the pinch still captures,
  // and the guide steady flag agrees.
  {
   var g4=new AirMouseCalibration(screen,sink);g4.ChooseBud('R');
   long t=0;
   for(int i=0;i<30;i++,t+=20)g4.Sample(t,(i%2==0?3:-3),(i%2==0?2:-2),0);
   check(g4.Steady,"steady flag with tremor");
   check(g4.Capture(t)==null&&g4.Step==1,"tremor capture accepted");
   // Down pose with opposite pitch sign (tilted pinch): preview stays
   // vertically neutral before capture, map still lands bottom.
   for(int i=0;i<15;i++,t+=20)g4.Sample(t,-12,0,0);
   check(g4.Capture(t)==null&&g4.Step==2,"tremor right capture");
   for(int i=0;i<15;i++,t+=20)g4.Sample(t,0,8,0);
   check(Math.Abs(sink.At.Y-AirMouseMap.Target(screen,0).Y)<60,"preview vertical neutral pre-down");
   check(g4.Capture(t)==null&&g4.Phase==2,"opposite-sign down capture");
  }
  Console.WriteLine("Air Mouse "+checks+" checks, "+bad+" failed");
  return bad;
 }
}
