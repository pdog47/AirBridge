using System;

// Standalone checks for HeadMouseController. Synthetic 50 Hz clocks and a fake
// cursor sink only. No Windows cursor calls and no live mouse input.
// Compile with the .NET Framework csc used by outputs/Build.ps1, these sources,
// this file, and the exe in temp.
class HeadMouseControllerTests {
 static int bad, checks;
 static bool space;

#if !AIRBRIDGE_TEST
 static int Main() { return Run(); }
#endif

 public static int Run() {
  bad=0; checks=0;
  ContractAndReset();
  MovesAndBounds();
  DesktopGuideTravel();
  DwellChecks();
  VoiceChecks();
  TapChecks();
  FastLookCatchUp();
  CleanTiltOnce();
  PreTriggerTarget();
  AimThenTiltTarget();
  CancelAndRelease();
  PhysicalMoveProtection();
  ResetDuringFreezeAndSuppression();
  StaleRewindAndBoundary();
  InvalidPackets();
  DuplicateSamples();
  WpodsFlipAndPackets();
  SinkFailuresAndPairing();
  RepeatTilts();
  SpaceClutch();
  if (bad==0) Console.WriteLine("PASS "+checks);
  else Console.WriteLine("bad="+bad+" checks="+checks);
  return bad;
 }

 static void ContractAndReset() {
  Check(typeof(HeadMouseController).GetConstructor(Type.EmptyTypes)!=null,"parameterless ctor for Macros");
  Check(typeof(ICursorSink).IsAssignableFrom(typeof(WindowsCursorSink)),"WindowsCursorSink implements ICursorSink");
  Check(typeof(WindowsCursorSink).GetConstructor(Type.EmptyTypes)!=null,"WindowsCursorSink ctor");

  FakeSink f=new FakeSink(500,400);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  EqInt(f.Moves,0,"calibrate moves nothing");
  EqInt(f.Downs,0,"calibrate no click");
  Push(c,0,0,0,40,true);
  Push(c,0,0.3,0,60,true);
  EqInt(f.Moves,0,"dead zone jitter");
  Push(c,-3,0,0,80,true);
  Check(f.Moves>0&&f.X>500,"moves before reset");
  int bx=f.X;
  c.Reset();
  f.Moves=0;
  Push(c,-30,20,0,2000,true);
  EqInt(f.Moves,0,"reset next sample neutral");
  EqInt(f.X,bx,"reset leaves pointer");
  EqInt(f.Downs,0,"reset no click");
  Push(c,-30,20,0,2020,true);
  EqInt(f.Moves,0,"same pose after reset neutral");
  Push(c,-30.8,20,0,2040,true);
  Check(f.Moves>0&&f.X>bx,"moves relative to post-reset neutral");

  // Reset during a live freeze cancels the pending click; a fresh tilt still works.
  FakeSink g=new FakeSink(700,500);
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=true;
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  long t=40;
  for (int i=0; i<=si+1; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  d.Reset();
  EqInt(g.Downs,0,"click not sent before reset");
  Push(d,0,0,0,t,true);
  EqInt(g.Moves,0,"first sample after reset is neutral");
  EqInt(g.Downs,0,"reset still no click");
  Push(d,0,0,0,t+20,true);
  t+=40;
  for (int i=0; i<p.Length; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  EqInt(g.Downs,1,"fresh tilt after reset clicks once");
  EqInt(g.Ups,1,"fresh tilt up paired");
  Check(!g.Held&&g.StrayUps==0,"fresh tilt pairing clean");
 }

 static void TapChecks(){
  foreach(string mode in new[]{"tap","mirror","off","turn","spike","sustained","gap","manual","blocked","camera","cancel","nod"}){
   var f=new FakeSink(500,500);
   var c=new HeadMouseController(f){TapEnabled=mode!="off",UseTurnAxis=true};
   bool pods=mode!="camera";
   Start(c,pods);
   for(int t=40;t<=400;t+=20)Push(c,0,0,0,t,pods);
   int sign=mode=="mirror"?-1:1;
   double[] impulse={1.3,1.7,.8,.2,.1,0,0,0,0,0,1.3,1.7,.8,.2,.1,0,0};
   for(int i=0;i<impulse.Length;i++){
    if(i==1&&mode=="manual")f.Teleport(530,520);
    if(i==1&&mode=="cancel")c.TapEnabled=false;
    c.DwellBlocked=()=>mode=="blocked";
    double a=sign*impulse[i];
    if(mode=="spike"&&i!=0)a=0;
    if(mode=="sustained")a=1.5;
    Push(c,mode=="nod"?0:a,mode=="nod"?a:0,mode=="turn"?-a/2:a/2,
      420+20*i+(mode=="gap"&&i>0?120:0),pods);
   }
   int expected=mode=="tap"||mode=="mirror"?1:0;
   EqInt(f.Downs,expected,"shell tap "+mode);EqInt(f.Ups,expected,"shell tap up "+mode);
   if(expected==1){EqInt(f.ClickX,500,"tap holds column");EqInt(f.ClickY,500,"tap holds row");}
  }
 }

 static void VoiceChecks(){
  var f=new FakeSink(500,500);
  var c=new HeadMouseController(f);
  Start(c,true);
  Check(!c.VoiceClick(30),"voice ignores startup");
  for(int t=40;t<=300;t+=20)Push(c,0,0,0,t,true);
  Check(c.VoiceClick(301),"voice accepts settled aim");
  Check(!c.VoiceClick(302),"voice repeat suppressed");
  Check(!c.VoiceClick(1500),"voice rejects stale tracker");
  for(int t=1600;t<=2000;t+=20)Push(c,0,0,0,t,true);
  c.DwellBlocked=()=>true;
  Check(!c.VoiceClick(2001),"voice respects held buttons");
  c.DwellBlocked=null;
  f.Teleport(100,100);
  Check(!c.VoiceClick(2002),"voice respects manual move");
  for(int t=2020;t<=2400;t+=20)Push(c,(t-2020)*.2,0,0,t,true);
  Check(!c.VoiceClick(2401),"voice rejects fast movement");
  EqInt(f.Downs,1,"one voice click");
  EqInt(f.Ups,1,"voice click paired");
 }

 static void DwellChecks(){
  var cursor=new FakeSink(500,500);
  var mouse=new HeadMouseController(cursor){DwellMs=1000};
  Start(mouse,true);
  for(int t=40;t<700;t+=20)Push(mouse,0,0,0,t,true);
  for(int t=700;t<1200;t+=20)Push(mouse,-8,0,0,t,true);
  int before=mouse.DwellPercent;
  for(int t=1200;t<1340;t+=20)Push(mouse,-9.1,0,0,t,true);
  Check(before>0&&mouse.DwellPercent>before,"11px shift preserves dwell");
  for(int t=1340;t<1440;t+=20)Push(mouse,-10.2,0,0,t,true);
  Check(mouse.DwellPercent>=before,"brief tremor preserves progress");
  for(int t=1440;t<2100;t+=20)Push(mouse,-8,0,0,t,true);
  EqInt(cursor.Downs,1,"wobble followed by return clicks once");
  foreach(int delay in new[]{500,1500,5000}){
   var f=new FakeSink(500,500);
   var c=new HeadMouseController(f){DwellMs=delay};
   Start(c,true);
   long t=40;
   Action<int,int> hold=(yaw,ms)=>{
    for(int i=0;i<ms;i+=20){Push(c,yaw,0,0,t,true);t+=20;}
   };
   hold(0,5500);
   EqInt(f.Downs,0,"no dwell at startup");
   hold(-8,delay);
   EqInt(f.Downs,0,"honor delay "+delay);
   Check(c.DwellPercent>0,"progress before click");
   hold(-8,6000);
   EqInt(f.Downs,1,"no repeat while resting");
   EqInt(f.Ups,1,"dwell up paired");
   hold(-16,delay);
   t+=250;
   hold(-16,6000);
   EqInt(f.Downs,1,"gap cancels pending dwell");
   hold(-8,delay);
   f.Teleport(501,501);
   hold(-8,6000);
   EqInt(f.Downs,1,"physical movement cancels");
   hold(0,delay+600);
   EqInt(f.Downs,2,"move and hover again");
   c.DwellMs=0;
   hold(-10,6000);
   EqInt(f.Downs,2,"disabled dwell");
  }
 }

 static void DesktopGuideTravel(){
  var f=new FakeSink(960,540,new CursorBounds(-2160,-2033,5446,3753));
  var c=new HeadMouseController(f){UseTurnAxis=true};
  c.Displays=new[]{new CursorBounds(-2160,-2033,1440,2560),new CursorBounds(0,0,1920,1080),
   new CursorBounds(1920,290,1366,768),new CursorBounds(621,1080,960,640)};
  Check(!c.SetGuide(new double[]{0,0,3,20,10,-10,960,540}),"reject same-side sweep");
  Check(c.SetGuide(new double[]{0,0,-40,20,30,-12,960,540}),"asymmetric guide");
  Start(c,true);
  long t=40;
  foreach(var point in new[]{new[]{-40,2,-2160},new[]{20,0,3285},new[]{0,0,960}}){
   for(int i=0;i<40;i++){Push(c,-point[0],point[1],0,t,true);t+=20;}
   EqInt(f.X,point[2],"cross monitor gaps and reach target");
  }
  EqInt(f.Y,540,"primary center restored");
  Check(c.SetGuide(new double[]{0,0,-40,20,30,-12,960,540,
   5,25,-10,-2033,526,-1440, 12,22,2,290,1057,2603}),"side calibration accepted");
  foreach(int yaw in new[]{-9,-15,-20}){
   for(int i=0;i<45;i++){Push(c,yaw,12,0,t,true);t+=20;}
   Check(f.X>=1920&&Math.Abs(f.Y-674)<=1,"right entry at natural pitch "+yaw);
  }
  for(int i=0;i<40;i++){Push(c,-20,2,0,t,true);t+=20;}
  EqInt(f.Y,1057,"right bottom edge");
  EqInt(f.Downs,0,"desktop sweep sends no click");
 }

 static void MovesAndBounds() {
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  long t=40;
  for (int i=0; i<60; i++) {
   Push(c,-(i+1),0,0,t,true);
   t+=20;
  }
  // 60 deg right -> about 600 px right, after smoothing settles.
  for (int i=0; i<40; i++) { Push(c,-60,0,0,t,true); t+=20; }
  Check(f.X-500>=590&&f.X-500<=610,"50 Hz yaw moves about 10 px per degree");
  EqInt(f.Y,500,"pure yaw leaves y");
  EqInt(f.Downs,0,"aiming never clicks");

  CursorBounds area=new CursorBounds(-1920,-200,3840,1280);
  FakeSink top=new FakeSink(1900,-190,area);
  HeadMouseController a=new HeadMouseController(top);
  Start(a,true);
  bool inside=true;
  for (int i=1; i<=80; i++) {
   Push(a,-i,i,0,40+(i-1)*20,true);
   if (!Contains(area,top.X,top.Y)) inside=false;
  }
  Check(inside,"all moves stay in virtual bounds");
  EqInt(top.X,1919,"clamped at right edge");
  EqInt(top.Y,-200,"clamped at top edge");
  EqInt(top.Downs,0,"bounds clamp no click");

  FakeSink bottom=new FakeSink(-1910,1070,area);
  HeadMouseController b=new HeadMouseController(bottom);
  Start(b,true);
  inside=true;
  for (int i=1; i<=80; i++) {
   Push(b,i,-i,0,40+(i-1)*20,true);
   if (!Contains(area,bottom.X,bottom.Y)) inside=false;
  }
  Check(inside,"negative-coordinate moves stay in bounds");
  EqInt(bottom.X,-1920,"clamped at left edge");
  EqInt(bottom.Y,1079,"clamped at bottom edge");
 }

 static void FastLookCatchUp() {
  // A 90 deg look in one packet reaches the full 900 px after the cap catches up.
  FakeSink f=new FakeSink(100,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  Push(c,-90,0,0,40,true);
  Check(f.Moves>0&&f.X>100&&f.X<=120,"fast look first move capped");
  long t=60;
  for (int i=0; i<200; i++) { Push(c,-90,0,0,t,true); t+=20; }
  Check(f.X-100>=899&&f.X-100<=901,"fast look catches up 900 px");
  EqInt(f.Y,500,"fast look leaves y");
  EqInt(f.Downs,0,"fast look never clicks");
 }

 static void CleanTiltOnce() {
  FakeSink f=new FakeSink(640,480);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  Check(si>0&&ci>si,"reference tilt starts and clicks");
  int clickedAt=-1;
  long t=40;
  for (int i=0; i<p.Length; i++) {
   int before=f.Downs;
   Push(c,0,0,-p[i],t,true);
   if (f.Downs>before) clickedAt=i;
   t+=20;
  }
  EqInt(clickedAt,ci,"click on the tilt return sample");
  EqInt(f.Downs,1,"exactly one left down");
  EqInt(f.Ups,1,"exactly one left up");
  Check(!f.Held&&f.StrayUps==0,"down and up paired in order");
  EqInt(f.ClickX,640,"click x at target");
  EqInt(f.ClickY,480,"click y at target");
  EqInt(f.X,640,"pointer stays at target");
  EqInt(f.Y,480,"pointer y stays at target");
  EqInt(f.Moves,0,"no pointer drift before, during or after freeze");
  EqInt(f.DownAttempts,1,"only one click attempt");
 }

 static void PreTriggerTarget() {
  // Rapid right-axis rise slips the pointer. Space down puts it back.
  double[] p={0,0.9,1.8,2.7,3.6,4.6,9.0,14.0,15.0,8.0,3.0,1.0,0.5,0.5,0.5,0.5,0.5};
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  Check(si>1&&ci>si,"pre-trigger reference tilt detected");

  FakeSink f=new FakeSink(700,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=false;
  long t=40;
  for (int i=0; i<si; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  Check(f.X>700,"rapid right swing moved the pointer before space");
  space=true;
  int movesBefore=f.Moves;
  Push(c,0,0,-p[si],t,true); t+=20;
  EqInt(f.X,700,"space down restores the pre-tilt pointer");
  EqInt(f.Y,500,"space down keeps y");
  Check(f.Moves>movesBefore,"space down issues the restore move");
  int heldMoves=f.Moves;
  for (int i=si+1; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Moves,heldMoves,"hold does not keep steering");
  EqInt(f.X,700,"hold keeps the restored x");
  EqInt(f.Downs,0,"the interrupted swing does not click");
  for (int i=0; i<25; i++) { Push(c,0,0,0,t,true); t+=20; }
  EqInt(f.Moves,heldMoves,"settling while held does not move");
  EqInt(f.Downs,0,"settling while held does not click");
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) { Push(c,0,0,-shape[i],t,true); t+=20; }
  EqInt(f.Downs,1,"restored target is clicked once");
  EqInt(f.Ups,1,"restored click paired");
  EqInt(f.ClickX,700,"pre-trigger click x");
  EqInt(f.ClickY,500,"pre-trigger click y");
  Check(!f.Held&&f.StrayUps==0,"pre-trigger pairing");
  EqInt(f.X,700,"pre-trigger pointer ends on target");
  EqInt(f.Y,500,"pre-trigger pointer y ends on target");
  space=false;
 }

 static void AimThenTiltTarget() {
  // Slow aim while steering, then Space holds that point and the tilt clicks there.
  int aim=15;
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=false;
  long t=40;
  for (int i=0; i<aim; i++) { Push(c,-0.4*(i+1),0,0,t,true); t+=20; }
  int targetX=f.X, targetY=f.Y;
  Check(targetX>540,"slow aim moved pointer right");
  space=true;
  Push(c,-0.4*aim,0,0,t,true); t+=20;
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) { Push(c,-0.4*aim,0,-shape[i],t,true); t+=20; }
  EqInt(f.Downs,1,"slow-aim tilt one click");
  EqInt(f.Ups,1,"slow-aim tilt paired");
  EqInt(f.ClickX,targetX,"slow aim target x is held");
  EqInt(f.ClickY,targetY,"slow aim target y is held");
  EqInt(f.X,targetX,"slow aim pointer stays");
  EqInt(f.Y,targetY,"slow aim pointer y stays");

  // Fast lateral aim, settle one sample, then hold. The aim must not be pulled backward.
  int pre=8;
  FakeSink g=new FakeSink(500,500);
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=false;
  t=40;
  for (int i=0; i<pre; i++) { Push(d,-(i+1),0,0,t,true); t+=20; }
  Push(d,-pre,0,0,t,true); t+=20;
  Push(d,-pre,0,0,t,true); t+=20;
  int aimX=g.X, aimY=g.Y;
  Check(aimX>550,"fast lateral aim moved pointer right");
  space=true;
  Push(d,-pre,0,0,t,true); t+=20;
  for (int i=0; i<shape.Length; i++) { Push(d,-pre,0,-shape[i],t,true); t+=20; }
  EqInt(g.Downs,1,"fast lateral aim tilt one click");
  EqInt(g.Ups,1,"fast lateral aim tilt paired");
  EqInt(g.ClickX,aimX,"fast lateral aim target x not pulled backward");
  EqInt(g.ClickY,aimY,"fast lateral aim target y kept");
  space=false;
 }

 static void CancelAndRelease() {
  // Shake during a hold cancels the candidate, no click.
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  Push(c,0,0,0,40,true);
  Push(c,0,0,-6,60,true);
  Push(c,0,0,-18,80,true);
  Check(f.Moves==0&&f.Downs==0,"hold still frozen");
  Push(c,0,-25,-18,100,true);
  EqInt(f.Downs,0,"shake cancel sends no click");
  EqInt(f.Moves,0,"cancel sample rebases without a jump");
  EqInt(f.X,500,"cancel keeps pointer x");
  EqInt(f.Y,500,"cancel keeps pointer y");
  long t=120;
  for (int i=0; i<10; i++) { Push(c,0,-25,-18,t,true); t+=20; }
  // Settling ends 200 ms after the cancel sample (t=100). Fresh right tilt from -18.
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) { Push(c,0,-25,-18-shape[i],t,true); t+=20; }
  EqInt(f.Downs,1,"tilt after cancel clicks once");
  EqInt(f.Ups,1,"tilt after cancel up paired");
  Check(!f.Held&&f.StrayUps==0,"post-cancel pairing");
  EqInt(f.ClickX,500,"post-cancel target x");
  EqInt(f.ClickY,500,"post-cancel target y");

  // After the click sample, Freeze falls. That sample rebases; the next change moves from there.
  FakeSink g=new FakeSink(500,500);
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=true;
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  t=40;
  for (int i=0; i<=ci; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  EqInt(g.Downs,1,"release test clicked once");
  space=false;
  long after=t;
  Push(d,0,10,0,after,true);
  EqInt(g.Moves,0,"space up rebases with no jump");
  EqInt(g.Y,500,"space up keeps pointer y");
  Push(d,0,10.9,0,after+20,true);
  Check(g.Moves>0&&g.Y<500,"chin up after release moves the pointer up");
  EqInt(g.Downs,1,"no extra click after release");
  space=false;
 }

 static void PhysicalMoveProtection() {
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  FakeSink f=new FakeSink(600,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  long t=40;
  for (int i=0; i<=si+1; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Downs,0,"no click before physical move");
  int movesAt=f.Moves;
  f.Teleport(650,500);
  int minX=f.X;
  int clicksAfter=0;
  for (int i=si+2; i<p.Length; i++) {
   int before=f.Downs;
   Push(c,0,0,-p[i],t,true);
   if (f.Downs>before) clicksAfter++;
   if (f.X<minX) minX=f.X;
   t+=20;
  }
  EqInt(clicksAfter,0,"physical cursor move cancels the pending click");
  EqInt(f.Downs,0,"no left down after physical move");
  EqInt(f.Ups,0,"no left up after physical move");
  EqInt(f.DownAttempts,0,"no click attempt after physical move");
  EqInt(minX,650,"pointer is not pulled back to the stale target");

  // Let the pointer and tilt settle, then a fresh tilt works without Reset.
  for (int i=0; i<30; i++) { Push(c,0,0,0,t,true); t+=20; }
  int freshX=f.X, freshY=f.Y;
  int beforeDown=f.Downs;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Downs-beforeDown,1,"fresh tilt after physical move clicks once");
  EqInt(f.ClickX,freshX,"fresh tilt click x");
  EqInt(f.ClickY,freshY,"fresh tilt click y");
  EqInt(f.Ups,1,"fresh tilt pairing after physical move");
  Check(!f.Held&&f.StrayUps==0,"post-protection pairing");
 }

 static void ResetDuringFreezeAndSuppression() {
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  FakeSink f=new FakeSink(620,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  long t=40;
  for (int i=0; i<=si+1; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  f.Teleport(670,500);
  Push(c,0,0,-p[si+2],t,true);
  t+=20;
  EqInt(f.Downs,0,"physical move suppressed click");
  c.Reset();
  Push(c,0,0,0,3000,true);
  Push(c,0,0,0,3020,true);
  EqInt(f.Downs,0,"reset after abort no click");
  EqInt(f.X,670,"reset does not move pointer");
  t=3040;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Downs,1,"reset clears suppression and re-arms tilt");
  EqInt(f.Ups,1,"reset re-arm click paired");
  EqInt(f.ClickX,670,"reset re-arm click x");
  EqInt(f.ClickY,500,"reset re-arm click y");
  Check(!f.Held&&f.StrayUps==0,"reset re-arm pairing");
 }

 static void StaleRewindAndBoundary() {
  // Stale gap during a freeze cancels; next sample is neutral; later motion works.
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  Push(c,0,0,0,40,true);
  Push(c,0,0,-6,60,true);
  Push(c,0,0,-18,80,true);
  long stale=80+HeadMouseTilt.StaleMs+1;
  Push(c,0,0,-18,stale,true);
  EqInt(f.Downs,0,"stale cancels click");
  EqInt(f.Moves,0,"stale gap sample is neutral");
  int moves=f.Moves;
  Push(c,0,0,-18,stale+20,true);
  EqInt(f.Moves,moves,"same pose after stale neutral");
  space=false;
  Push(c,0,0,-18,stale+40,true);
  EqInt(f.Moves,moves,"space up after stale does not jump");
  Push(c,0,0,-17.2,stale+60,true);
  Check(f.Moves>moves&&f.X<500,"tilt back after stale moves the pointer left");

  // Fresh tilt right after a stale reset still clicks once.
  FakeSink g=new FakeSink(600,500);
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=true;
  Push(d,0,0,0,40,true);
  Push(d,0,0,-6,60,true);
  Push(d,0,0,-18,80,true);
  long ts=80+HeadMouseTilt.StaleMs+1;
  Push(d,0,0,0,ts,true);
  EqInt(g.Downs,0,"stale fresh-tilt no early click");
  double[] p=Shape();
  double[] z=new double[p.Length];
  long t=ts+20;
  for (int i=0; i<p.Length; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  EqInt(g.Downs,1,"fresh tilt after stale clicks once");
  EqInt(g.Ups,1,"fresh tilt after stale paired");
  EqInt(g.ClickX,600,"stale fresh click x");
  EqInt(g.ClickY,500,"stale fresh click y");

  // 500 ms gap is still fresh; 501 ms resets.
  FakeSink h=new FakeSink(500,500);
  HeadMouseController e=new HeadMouseController(h);
  Start(e,true);
  Push(e,-1,0,0,40,true);
  int moved=h.Moves;
  Check(moved>0&&h.X>500,"moves before gap checks");
  Push(e,-2,0,0,540,true);
  Check(h.Moves>moved&&h.X>500,"500 ms gap stays fresh");
  int before=h.Moves, xBefore=h.X;
  Push(e,-3,0,0,540+HeadMouseTilt.StaleMs+1,true);
  EqInt(h.Moves,before,"501 ms gap resets neutral");
  EqInt(h.X,xBefore,"501 ms gap does not move");
  Push(e,-3.8,0,0,540+HeadMouseTilt.StaleMs+21,true);
  Check(h.Moves>before&&h.X>xBefore,"moves relative to post-gap neutral");

  // Rewind during a freeze cancels safely and keeps timestamps monotonic from there.
  FakeSink r=new FakeSink(550,500);
  HeadMouseController q=new HeadMouseController(r);
  Start(q,true);
  space=true;
  Push(q,0,0,0,40,true);
  Push(q,0,0,-6,60,true);
  Push(q,0,0,-18,80,true);
  Push(q,0,0,-18,60,true);
  EqInt(r.Downs,0,"rewind cancels click");
  EqInt(r.Moves,0,"rewind sample is neutral");
  Push(q,0,0,-18,80,true);
  EqInt(r.Downs,0,"sample after rewind no click");
  EqInt(r.Moves,0,"sample after rewind no move");
  space=false;
  Push(q,0,0,-18,100,true);
  EqInt(r.Downs,0,"release after rewind no click");
  EqInt(r.Moves,0,"release after rewind rebases");
  Push(q,0,0,-17.2,120,true);
  Check(r.Moves>0&&r.X<550,"tilt back after rewind moves the pointer left");
 }

 static void InvalidPackets() {
  InvalidCase("null packet",null,true);
  InvalidCase("short packet",new byte[47],true);
  byte[] nan=Packet(double.NaN,0,0);
  InvalidCase("nan yaw",nan,true);
  byte[] inf=Packet(0,double.PositiveInfinity,0);
  InvalidCase("inf pitch",inf,true);
  byte[] over=Packet(0,0,361);
  InvalidCase("roll over 360",over,true);
  byte[] wide=Packet(350,0,11);
  InvalidCase("wpods yaw plus roll over 360",wide,true);
  byte[] neg=Packet(0,0,-361.5);
  InvalidCase("non-wpods roll under -360",neg,false);
 }

 static void InvalidCase(string name, byte[] bad, bool wpods) {
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,wpods);
  space=true;
  Push(c,0,0,0,40,wpods);
  Push(c,0,0,wpods?-6:6,60,wpods);
  Push(c,0,0,wpods?-18:18,80,wpods);
  c.PushPacket(bad,100,wpods);
  EqInt(f.Downs,0,name+" invalid cancels click");
  EqInt(f.Ups,0,name+" invalid no up");
  EqInt(f.Moves,0,name+" invalid no move");
  Push(c,0,0,0,120,wpods);
  EqInt(f.Moves,0,name+" next sample neutral");
  EqInt(f.Downs,0,name+" next sample no click");
  Push(c,0,0,0,140,wpods);
  EqInt(f.Moves,0,name+" second neutral");
  double[] p=Shape();
  long t=160;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,wpods?-p[i]:p[i],t,wpods); t+=20; }
  EqInt(f.Downs,1,name+" fresh tilt after invalid clicks once");
  EqInt(f.Ups,1,name+" fresh tilt after invalid paired");
  Check(!f.Held&&f.StrayUps==0,name+" fresh tilt pairing");
  EqInt(f.ClickX,500,name+" invalid recovery click x");
  EqInt(f.ClickY,500,name+" invalid recovery click y");
 }

 static void DuplicateSamples() {
  // Duplicate timestamp at calibration is ignored entirely.
  space=false;
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Push(c,0,0,0,0,true);
  c.PushPacket(Packet(-30,30,0),0,true);
  Push(c,0,0,0,20,true);
  EqInt(f.Moves,0,"duplicate at calibrate ignored");
  Push(c,-0.8,0,0,40,true);
  Check(f.Moves>0&&f.X>500,"original neutral kept after duplicate");

  // Duplicates during the tilt and on the click timestamp never add clicks or motion.
  FakeSink g=new FakeSink(610,490);
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=true;
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  int clickedAt=-1;
  long t=40;
  for (int i=0; i<p.Length; i++) {
   int before=g.Downs;
   Push(d,0,0,-p[i],t,true);
   d.PushPacket(Packet(0,30,0),t,true);
   d.PushPacket(Packet(0,0,-p[i]),t,true);
   if (g.Downs>before) clickedAt=i;
   t+=20;
  }
  EqInt(clickedAt,ci,"duplicates keep click on same step");
  EqInt(g.Downs,1,"duplicates do not add clicks");
  EqInt(g.Ups,1,"duplicate run paired");
  EqInt(g.DownAttempts,1,"one click attempt with duplicates");
  EqInt(g.Moves,0,"duplicates add no motion");
  EqInt(g.ClickX,610,"duplicate click x");
  EqInt(g.ClickY,490,"duplicate click y");
  long clickT=40+ci*20;
  int attempts=g.DownAttempts;
  for (int i=0; i<8; i++) {
   d.PushPacket(Packet(0,30,0),clickT,true);
   d.PushPacket(Packet(0,0,-p[ci]),clickT,true);
  }
  EqInt(g.DownAttempts,attempts,"duplicate click timestamp never re-clicks");
  Check(!g.Held&&g.StrayUps==0,"duplicate pairing clean");
 }

 static void WpodsFlipAndPackets() {
  // Non-WPods ignores yaw for horizontal motion; roll drives right.
  FakeSink f=new FakeSink(500,500);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,false);
  Push(c,-30,0,0,40,false);
  EqInt(f.Moves,0,"non-wpods ignores yaw");
  Push(c,-30,0,5,60,false);
  Check(f.Moves>0&&f.X>500,"non-wpods roll moves right");

  // WPods combines yaw and roll.
  FakeSink w=new FakeSink(500,500);
  HeadMouseController d=new HeadMouseController(w);
  Start(d,true);
  Push(d,-2,0,-3,40,true);
  Check(w.Moves>0&&w.X>500,"wpods yaw plus roll moves right");

  // WPods flag flip cancels a live freeze and adopts a new neutral.
  FakeSink g=new FakeSink(500,500);
  HeadMouseController e=new HeadMouseController(g);
  Start(e,true);
  space=true;
  Push(e,0,0,0,40,true);
  Push(e,0,0,-6,60,true);
  Push(e,0,0,-18,80,true);
  Push(e,0,0,-18,100,false);
  EqInt(g.Downs,0,"wpods flip cancels click");
  EqInt(g.Moves,0,"wpods flip sample neutral");
  Push(e,0,0,-18,120,false);
  EqInt(g.Moves,0,"same pose after wpods flip");
  EqInt(g.Downs,0,"no click after wpods flip");
  double[] p=Shape();
  long t=140;
  for (int i=0; i<p.Length; i++) { Push(e,0,0,-18+p[i],t,false); t+=20; }
  EqInt(g.Downs,1,"fresh tilt after wpods flip clicks once");
  EqInt(g.Ups,1,"wpods flip fresh tilt paired");
  Check(!g.Held&&g.StrayUps==0,"wpods flip pairing");
 }

 static void SinkFailuresAndPairing() {
  // LeftDown returning false: no unpaired up, no retry, next tilt recovers.
  FakeSink f=new FakeSink(500,500);
  f.FailDown=true;
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  long t=40;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.DownAttempts,1,"failed down attempted once");
  EqInt(f.Downs,0,"failed down not counted");
  EqInt(f.Ups,0,"failed down has no up");
  EqInt(f.UpAttempts,0,"failed down sends no up attempt");
  Check(f.StrayUps==0,"failed down no stray up");
  long clickT=40+ci*20;
  long u=clickT+20;
  while (u<clickT+HeadMouseTilt.CooldownMs) { Push(c,0,0,0,u,true); u+=20; }
  Push(c,0,0,0,u,true); u+=20;
  f.FailDown=false;
  t=u;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Downs,1,"tilt after failed down clicks once");
  EqInt(f.Ups,1,"tilt after failed down paired");
  Check(!f.Held&&f.StrayUps==0,"failed down recovery pairing");

  // LeftDown throws: swallowed, no up, no retry.
  FakeSink g=new FakeSink(500,500);
  g.ThrowDown=true;
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=true;
  t=40;
  for (int i=0; i<p.Length; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  EqInt(g.DownAttempts,1,"throwing down attempted once");
  EqInt(g.Ups,0,"throwing down no up");
  EqInt(g.UpAttempts,0,"throwing down no up attempt");
  EqInt(g.Downs,0,"throwing down not counted");

  // LeftUp throws: down succeeded, up attempted exactly once, exception swallowed.
  FakeSink h=new FakeSink(500,500);
  h.ThrowUp=true;
  HeadMouseController e=new HeadMouseController(h);
  Start(e,true);
  space=true;
  t=40;
  for (int i=0; i<p.Length; i++) { Push(e,0,0,-p[i],t,true); t+=20; }
  EqInt(h.DownAttempts,1,"throwing up down once");
  EqInt(h.Downs,1,"throwing up down counted");
  EqInt(h.UpAttempts,1,"throwing up attempted exactly once");
  Check(!h.Held&&h.StrayUps==0,"throwing up left fake button released");

  // Position read failure during a freeze suppresses the click; Reset recovers.
  FakeSink r=new FakeSink(550,450);
  HeadMouseController q=new HeadMouseController(r);
  Start(q,true);
  space=true;
  Push(q,0,0,0,40,true);
  Push(q,0,0,-6,60,true);
  Push(q,0,0,-18,80,true);
  r.FailGet=true;
  Push(q,0,0,-18,100,true);
  EqInt(r.Downs,0,"failed position read cancels click");
  EqInt(r.Ups,0,"failed position read no up");
  r.FailGet=false;
  Push(q,0,0,-18,120,true);
  EqInt(r.Moves,0,"sample after failed read is neutral");
  EqInt(r.Downs,0,"no click after failed read");
  q.Reset();
  Push(q,0,0,0,2000,true);
  Push(q,0,0,0,2020,true);
  t=2040;
  for (int i=0; i<p.Length; i++) { Push(q,0,0,-p[i],t,true); t+=20; }
  EqInt(r.Downs,1,"fresh tilt after read failure clicks once");
  EqInt(r.Ups,1,"read failure recovery paired");
  EqInt(r.ClickX,550,"read failure recovery click x");
  EqInt(r.ClickY,450,"read failure recovery click y");

  // MoveTo failure does not crash or fake a move; later moves still work.
  FakeSink m=new FakeSink(500,500);
  m.FailMove=true;
  HeadMouseController s=new HeadMouseController(m);
  Start(s,true);
  Push(s,-1,0,0,40,true);
  Push(s,-2,0,0,60,true);
  EqInt(m.X,500,"failed move leaves cursor x");
  EqInt(m.Moves,0,"failed move not counted");
  EqInt(m.Downs,0,"failed move no click");
  m.FailMove=false;
  Push(s,-3,0,0,80,true);
  Check(m.Moves>0&&m.X>500,"moves resume after move failure");
 }

 static void RepeatTilts() {
  FakeSink f=new FakeSink(520,460);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  long t=40;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Downs,1,"first repeat tilt clicks once");
  EqInt(f.ClickX,520,"first repeat target x");
  EqInt(f.ClickY,460,"first repeat target y");
  long clickT=40+ci*20;
  long u=clickT+20;
  while (u<clickT+HeadMouseTilt.CooldownMs) { Push(c,0,0,0,u,true); u+=20; }
  Push(c,0,0,0,u,true); u+=20;
  t=u;
  for (int i=0; i<p.Length; i++) { Push(c,0,0,-p[i],t,true); t+=20; }
  EqInt(f.Downs,2,"second repeat tilt clicks once");
  EqInt(f.Ups,2,"second repeat tilt paired");
  Check(!f.Held&&f.StrayUps==0,"repeat pairing clean");
  EqInt(f.Moves,0,"repeat tilts cause no drift");
  space=false;
 }

 static void SpaceClutch() {
  double[] p=Shape();
  double[] z=new double[p.Length];
  int si, ci;
  Analyze(z,z,p,40,true,out si,out ci);
  Check(si>0&&ci>si,"clutch reference tilt detected");

  FakeSink open=new FakeSink(400,400);
  HeadMouseController a=new HeadMouseController(open);
  Start(a,true);
  space=false;
  long t=40;
  for (int i=0; i<p.Length; i++) { Push(a,0,0,-p[i],t,true); t+=20; }
  EqInt(open.Downs,0,"tilt without space does not click");
  EqInt(open.Ups,0,"tilt without space does not release the button");
  Check(open.X>400,"right tilt without space moves the pointer right");

  FakeSink f=new FakeSink(640,480);
  HeadMouseController c=new HeadMouseController(f);
  Start(c,true);
  space=true;
  t=40;
  int clickedAt=-1;
  for (int i=0; i<p.Length; i++) {
   int before=f.Downs;
   Push(c,0,0,-p[i],t,true);
   if (f.Downs>before) clickedAt=i;
   t+=20;
  }
  EqInt(f.Downs,1,"held tilt clicks once");
  EqInt(f.Ups,1,"held tilt pairs the button");
  EqInt(f.DownAttempts,1,"held tilt attempts one click");
  EqInt(clickedAt,ci,"held tilt clicks on the return sample");
  EqInt(f.ClickX,640,"held click x is the frozen point");
  EqInt(f.ClickY,480,"held click y is the frozen point");
  EqInt(f.Moves,0,"held tilt does not move the pointer");
  EqInt(f.X,640,"hold keeps x");
  EqInt(f.Y,480,"hold keeps y");

  Push(c,-25,0,0,t,true); t+=20;
  EqInt(f.X,640,"look during hold stays frozen");
  EqInt(f.Y,480,"look during hold stays frozen y");
  EqInt(f.Downs,1,"look during hold does not click");

  space=false;
  int moves=f.Moves;
  Push(c,-25,0,0,t,true); t+=20;
  EqInt(f.Moves,moves,"release rebases with no jump");
  EqInt(f.X,640,"release leaves x");
  EqInt(f.Downs,1,"release does not click");
  Push(c,-26,0,0,t,true); t+=20;
  Check(f.Moves>moves&&f.X>640,"steering resumes after release");
  EqInt(f.Downs,1,"resume does not add a click");

  FakeSink g=new FakeSink(500,500);
  HeadMouseController d=new HeadMouseController(g);
  Start(d,true);
  space=true;
  t=40;
  for (int i=0; i<=si; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  EqInt(g.Downs,0,"no click before space is released");
  space=false;
  int gx=g.X, gy=g.Y, gm=g.Moves;
  Push(d,0,0,-p[si],t,true); t+=20;
  EqInt(g.Downs,0,"release cancels the open tilt");
  EqInt(g.Ups,0,"release does not click");
  EqInt(g.Moves,gm,"release sample does not jump");
  EqInt(g.X,gx,"release sample keeps x");
  EqInt(g.Y,gy,"release sample keeps y");
  Push(d,0,0,-p[si+1],t,true); t+=20;
  Check(g.Moves>gm&&g.X>gx,"next right swing after release steers right");
  EqInt(g.Downs,0,"steering sample does not click");
  for (int i=si+2; i<p.Length; i++) { Push(d,0,0,-p[i],t,true); t+=20; }
  EqInt(g.Downs,0,"right tilt after release does not click");
  EqInt(g.Ups,0,"right tilt after release does not release a button");
  space=false;
 }

 static void Start(HeadMouseController c, bool wpods) {
  space=false;
  Push(c,0,0,0,0,wpods);
  Push(c,0,0,0,20,wpods);
 }

 static void Push(HeadMouseController c, double yaw, double pitch, double roll, long t, bool wpods) {
  c.SpaceHeld=()=>space;
  c.PushPacket(Packet(yaw,pitch,roll),t,wpods);
 }

 static byte[] Packet(double yaw, double pitch, double roll) {
  byte[] p=new byte[48];
  Put(p,24,yaw);
  Put(p,32,pitch);
  Put(p,40,roll);
  return p;
 }

 static void Put(byte[] packet, int offset, double value) {
  byte[] bytes=BitConverter.GetBytes(value);
  Array.Copy(bytes,0,packet,offset,8);
 }

 // A right tilt is a rise on the pointer-right axis. The leading 0 lets a
 // Space-down sample calibrate.
 static double[] Shape() {
  return new double[]{0,4,10,16,18,12,6,2,1,0,0,0,0};
 }

 static void Analyze(double[] yaw, double[] pitch, double[] rightShape, long t0, bool wpods, out int started, out int click) {
  HeadMouseTilt n=new HeadMouseTilt();
  n.Update(0,0,0,0,wpods);
  n.Update(0,0,0,20,wpods);
  started=-1;
  click=-1;
  for (int i=0; i<rightShape.Length; i++) {
   double roll=wpods?-rightShape[i]:rightShape[i];
   int r=n.Update(yaw[i],pitch[i],roll,t0+i*20,wpods);
   if (started<0&&n.Started) started=i;
   if (click<0&&r==HeadMouseTilt.LeftClick) click=i;
  }
 }

 static bool Contains(CursorBounds b, int x, int y) {
  return x>=b.Left&&x<b.Left+b.Width&&y>=b.Top&&y<b.Top+b.Height;
 }

 static void Check(bool ok, string name) {
  checks++;
  if (ok) return;
  bad++;
  Console.WriteLine("FAIL "+name);
 }

 static void EqInt(int got, int want, string name) {
  checks++;
  if (got==want) return;
  bad++;
  Console.WriteLine("FAIL "+name+" got "+got+" want "+want);
 }
}

sealed class FakeSink : ICursorSink {
 public CursorBounds Area;
 public int X, Y;
 public int Moves, Downs, Ups, DownAttempts, UpAttempts, StrayUps;
 public int ClickX=-99999, ClickY=-99999;
 public bool Held;
 public bool FailGet, FailMove, FailDown, ThrowDown, ThrowUp;

 public FakeSink(int x, int y) : this(x,y,new CursorBounds(0,0,1920,1080)) {}

 public FakeSink(int x, int y, CursorBounds area) {
  X=x; Y=y; Area=area;
 }

 public CursorBounds Bounds { get { return Area; } }

 public bool TryGetPosition(out int x, out int y) {
  if (FailGet) { x=0; y=0; return false; }
  x=X; y=Y;
  return true;
 }

 public bool MoveTo(int x, int y) {
  if (FailMove) return false;
  X=x; Y=y;
  Moves++;
  return true;
 }

 public bool LeftDown() {
  DownAttempts++;
  if (ThrowDown) throw new Exception("fake left down");
  if (FailDown) return false;
  if (Held) StrayUps++;
  Held=true;
  Downs++;
  ClickX=X; ClickY=Y;
  return true;
 }

 public bool LeftUp() {
  UpAttempts++;
  if (!Held) { StrayUps++; return false; }
  Held=false;
  if (ThrowUp) throw new Exception("fake left up");
  Ups++;
  return true;
 }

 public void Teleport(int x, int y) { X=x; Y=y; }
}
