using System;
using System.Collections.Generic;

// Standalone checks for HeadMouseNod. Synthetic clocks only. No OS input.
// Compile with the .NET Framework csc used by outputs/Build.ps1, both files, exe in temp.
class HeadMouseNodTests {
 static int bad, checks;

#if !AIRBRIDGE_TEST
 static int Main() { return Run(); }
#endif

 public static int Run() {
  bad=0; checks=0;
  Contract();
  SlowAim();
  MediumAim();
  SideAim();
  CleanNod();
  NodWhileAimed();
  RolledAim();
  ChinUp();
  FastLookHolds();
  Incomplete();
  Shallow();
  Spike();
  Shake();
  Bounce();
  Cooldown();
  InvalidStaleDisarm();
  Packets();
  if (bad==0) Console.WriteLine("PASS "+checks);
  else Console.WriteLine("bad="+bad+" checks="+checks);
  return bad;
 }

 static void Contract() {
  Check(HeadMouseNod.LeftClick==0, "left click code");
  Check(HeadMouseNod.None==-1, "none code");
  Check(HeadMouseNod.CandidateDeg<HeadMouseNod.DepthDeg, "freeze before full depth");
  Check(HeadMouseNod.MinDownDegPerSec>HeadMouseNod.SlewDegPerSec+5, "aim slower than a nod");
  Check(HeadMouseNod.StaleMs==500, "stale is 500 ms");
  Check(HeadMouseNod.DebounceMs>0&&HeadMouseNod.CooldownMs>HeadMouseNod.DebounceMs, "debounce then cooldown");
  HeadMouseNod n=new HeadMouseNod();
  Check(n.Armed, "starts armed");
  EqInt(n.Update(0,0,0,0,true), HeadMouseNod.None, "calibrate");
  Check(!n.Started&&!n.Freeze&&!n.Candidate&&!n.Cancel, "calibrate is quiet");
 }

 static void SlowAim() {
  HeadMouseNod n=Live();
  double step=HeadMouseNod.SlewDegPerSec*0.02*0.5;
  int starts=0, clicks=0, cancels=0;
  double pitch=0;
  for (long t=40; t<=1600; t+=20) {
   pitch-=step;
   int c=n.Update(0,pitch,0,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   Check(!n.Freeze, "slow aim does not freeze");
  }
  EqInt(starts, 0, "slow aim never starts");
  EqInt(clicks, 0, "slow aim never clicks");
  EqInt(cancels, 0, "slow aim never cancels");
 }

 static void MediumAim() {
  HeadMouseNod n=Live();
  double rate=(HeadMouseNod.SlewDegPerSec+HeadMouseNod.MinDownDegPerSec)*0.5;
  double step=rate*0.02;
  int starts=0, clicks=0;
  double pitch=0;
  long t=40;
  for (int i=0; i<40; i++) {
   pitch-=step;
   int c=n.Update(0,pitch,0,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseNod.LeftClick) clicks++;
   Check(!n.Freeze, "medium aim does not freeze");
   t+=20;
  }
  for (int i=0; i<15; i++) {
   int c=n.Update(0,pitch,0,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseNod.LeftClick) clicks++;
   t+=20;
  }
  EqInt(starts, 0, "medium aim never starts");
  EqInt(clicks, 0, "medium aim never clicks");
 }

 static void SideAim() {
  HeadMouseNod n=Live();
  double step=HeadMouseNod.SlewDegPerSec*0.02*0.5;
  int clicks=0, starts=0;
  double yaw=0;
  for (long t=40; t<=1200; t+=20) {
   yaw+=step;
   if (n.Update(yaw,0,0,t,true)==HeadMouseNod.LeftClick) clicks++;
   if (n.Started) starts++;
  }
  EqInt(starts, 0, "side aim never starts");
  EqInt(clicks, 0, "side aim never clicks");

  n=Live();
  double y=0, p=0;
  clicks=0; starts=0;
  for (long t=40; t<=1200; t+=20) {
   y+=step; p-=step;
   if (n.Update(y,p,0,t,true)==HeadMouseNod.LeftClick) clicks++;
   if (n.Started) starts++;
  }
  EqInt(starts, 0, "diagonal aim never starts");
  EqInt(clicks, 0, "diagonal aim never clicks");
 }

 static void CleanNod() {
  List<Shot> log=Nod(true, 0, 0);
  int clicks=Clicks(log), starts=Starts(log), cancels=Cancels(log);
  EqInt(clicks, 1, "one click");
  EqInt(starts, 1, "one early candidate");
  EqInt(cancels, 0, "clean nod does not cancel");
  Shot start=Find(log, true, false);
  Check(start.t>0, "candidate has a time");
  Check(-start.pitch<HeadMouseNod.DepthDeg, "freeze before full depth");
  Check(start.pitch<0, "freeze after the chin starts down");
  EqDouble(start.anchorPitch, 0, "anchor is the aim pitch");
  Check(start.freeze&&start.candidate&&!start.cancel, "start freezes");
  Shot click=FindClick(log);
  Check(click.freeze&&click.candidate&&!click.started&&!click.cancel, "click sample still frozen");
  Check(click.t>start.t, "click is after the freeze");
  Check(Math.Abs(click.pitch)<=HeadMouseNod.ReturnDeg, "click is on the return");
  int i=IndexOfClick(log);
  Check(i+1<log.Count, "sample after click");
  Check(!log[i+1].freeze&&!log[i+1].candidate&&log[i+1].code==HeadMouseNod.None, "freeze drops after the click");
  int whileDown=0;
  for (int k=0; k<i; k++) if (-log[k].pitch>HeadMouseNod.ReturnDeg&&log[k].code==HeadMouseNod.LeftClick) whileDown++;
  EqInt(whileDown, 0, "no click on the way down");
 }

 static void NodWhileAimed() {
  HeadMouseNod n=Live();
  double step=HeadMouseNod.SlewDegPerSec*0.02*0.5;
  double yaw=0;
  long t=40;
  for (int i=0; i<40; i++) { yaw+=step; n.Update(yaw,0,0,t,true); t+=20; }
  List<Shot> log=new List<Shot>();
  FeedNod(n, log, t, yaw, 0, true);
  EqInt(Clicks(log), 1, "nod while aimed to the side clicks once");
  EqInt(Starts(log), 1, "aimed nod still freezes early");
 }

 // A single left AirPod still uses the WPods axis. Roll is part of that axis,
 // and the nod itself is pitch only, so a rolled aim must not block or cancel it.
 static void RolledAim() {
  HeadMouseNod n=Live();
  double step=HeadMouseNod.SlewDegPerSec*0.02*0.5;
  double roll=0;
  long t=40;
  for (int i=0; i<40; i++) { roll+=step; n.Update(0,0,roll,t,true); t+=20; }
  List<Shot> log=new List<Shot>();
  FeedNod(n, log, t, 0, roll, true);
  EqInt(Clicks(log), 1, "nod while rolled on the WPods axis clicks once");
  EqInt(Starts(log), 1, "rolled nod still freezes early");
 }

 static void ChinUp() {
  List<Shot> log=new List<Shot>();
  HeadMouseNod n=Live();
  long t=40;
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) {
   log.Add(Take(n, 0, -shape[i], 0, t, true));
   t+=20;
  }
  EqInt(Clicks(log), 0, "chin up is not a click");
  EqInt(Starts(log), 0, "chin up does not freeze");
 }

 static void FastLookHolds() {
  HeadMouseNod n=Live();
  double step=Math.Max(HeadMouseNod.MinDownDegPerSec+20, 80)*0.02;
  int starts=0, clicks=0, cancels=0;
  bool froze=false;
  double pitch=0;
  long t=40;
  for (int i=0; i<12; i++) {
   pitch-=step;
   int c=n.Update(0,pitch,0,t,true);
   if (n.Started) starts++;
   if (n.Freeze) froze=true;
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   t+=20;
  }
  for (int i=0; i<40; i++) {
   int c=n.Update(0,pitch,0,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   t+=20;
  }
  EqInt(starts, 1, "fast look freezes once");
  Check(froze, "fast look sets freeze");
  EqInt(cancels, 1, "held look cancels");
  EqInt(clicks, 0, "held look does not click");
 }

 static void Incomplete() {
  HeadMouseNod n=Live();
  int clicks=0, cancels=0, starts=0;
  n.Update(0,-6,0,40,true);
  if (n.Started) starts++;
  long t=60;
  for (int i=0; i<8; i++) { n.Update(0,-18,0,t,true); if (n.Started) starts++; t+=20; }
  while (t<40+HeadMouseNod.WindowMs+80) {
   int c=n.Update(0,-18,0,t,true);
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   if (n.Started) starts++;
   t+=20;
  }
  n.Update(0,0,0,t,true);
  EqInt(starts, 1, "incomplete nod freezes");
  EqInt(cancels, 1, "incomplete nod cancels");
  EqInt(clicks, 0, "incomplete nod does not click");
 }

 static void Shallow() {
  HeadMouseNod n=Live();
  int clicks=0, cancels=0;
  long[] ts={40,60,80,100,140,180,220,300};
  double[] ps={-5,-9,-10,-10,-2,-1,0,0};
  for (int i=0; i<ts.Length; i++) {
   int c=n.Update(0,ps[i],0,ts[i],true);
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(cancels, 1, "shallow dip cancels");
  EqInt(clicks, 0, "shallow dip does not click");
 }

 static void Spike() {
  HeadMouseNod n=Live();
  int clicks=0, cancels=0;
  n.Update(0,-16,0,40,true);
  for (long t=60; t<=400; t+=20) {
   int c=n.Update(0,0,0,t,true);
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(cancels, 1, "spike cancels");
  EqInt(clicks, 0, "spike does not click");
 }

 static void Shake() {
  HeadMouseNod n=Live();
  int clicks=0, starts=0;
  long t=40;
  for (int i=0; i<30; i++) {
   double yaw=(i%2==0?22:-22);
   double pitch=(i%2==0?-3:1);
   int c=n.Update(yaw,pitch,0,t,true);
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Started) starts++;
   t+=20;
  }
  EqInt(clicks, 0, "shake does not click");
  EqInt(starts, 0, "shake does not start a nod");

  n=Live();
  clicks=0; int cancels=0;
  n.Update(0,-6,0,40,true);
  n.Update(0,-16,0,60,true);
  int c2=n.Update(25,-18,0,80,true);
  if (c2==HeadMouseNod.LeftClick) clicks++;
  if (n.Cancel) cancels++;
  for (long u=100; u<=500; u+=20) {
   int c=n.Update(25,0,0,u,true);
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(cancels, 1, "yaw during a wpods nod cancels");
  EqInt(clicks, 0, "yaw during a wpods nod does not click");

  List<Shot> still=new List<Shot>();
  HeadMouseNod other=Live(false);
  FeedNod(other, still, 40, 30, 0, false);
  EqInt(Clicks(still), 1, "non-wpods yaw is not a shake");

  HeadMouseNod rolled=Live();
  int rc=0, rs=0;
  rolled.Update(0,-6,0,40,true);
  rolled.Update(0,-16,20,60,true);
  if (rolled.Cancel) rc++;
  for (long u=80; u<=400; u+=20) {
   int c=rolled.Update(0,0,20,u,true);
   if (c==HeadMouseNod.LeftClick) rs++;
   if (rolled.Cancel) rc++;
  }
  Check(rc>=1, "roll shake cancels");
  EqInt(rs, 0, "roll shake does not click");
 }

 static void Bounce() {
  HeadMouseNod n=Live();
  long[] ts={40,60,80,100,140,160,180,220,260,300,340};
  double[] ps={-6,-16,-18,-10,-2,-12,-18,-8,-2,0,0};
  int clicks=0, cancels=0;
  for (int i=0; i<ts.Length; i++) {
   int c=n.Update(0,ps[i],0,ts[i],true);
   if (c==HeadMouseNod.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(clicks, 0, "bounce does not click");
  EqInt(cancels, 1, "bounce cancels");

  List<Shot> again=Nod(true, 0, 0);
  EqInt(Clicks(again), 1, "a later clean nod still clicks once");
 }

 static void Cooldown() {
  List<Shot> log=new List<Shot>();
  HeadMouseNod n=Live();
  long t=FeedNod(n, log, 40, 0, 0, true);
  EqInt(Clicks(log), 1, "first nod clicks");
  long clickAt=FindClick(log).t;
  int extra=0;
  long u=clickAt+20;
  double[] shape=Shape();
  while (u<clickAt+HeadMouseNod.CooldownMs) {
   for (int i=0; i<shape.Length&&u<clickAt+HeadMouseNod.CooldownMs; i++) {
    int c=n.Update(0,shape[i],0,u,true);
    if (c==HeadMouseNod.LeftClick) extra++;
    u+=20;
   }
  }
  EqInt(extra, 0, "cooldown swallows the next nod");
  n.Update(0,0,0,clickAt+HeadMouseNod.CooldownMs,true);
  List<Shot> second=new List<Shot>();
  FeedNod(n, second, clickAt+HeadMouseNod.CooldownMs+20, 0, 0, true);
  EqInt(Clicks(second), 1, "nod after cooldown clicks once");
 }

 static void InvalidStaleDisarm() {
  HeadMouseNod n=Live();
  n.Update(0,-6,0,40,true);
  Check(n.Freeze, "freeze before a bad sample");
  EqInt(n.Update(double.NaN,-6,0,60,true), HeadMouseNod.None, "nan returns none");
  Check(n.Cancel&&!n.Freeze, "nan cancels the freeze");
  EqInt(n.Update(0,0,0,80,true), HeadMouseNod.None, "next finite sample calibrates");
  List<Shot> after=new List<Shot>();
  FeedNod(n, after, 100, 0, 0, true);
  EqInt(Clicks(after), 1, "nod after nan still clicks");

  n=Live();
  n.Update(0,-6,0,40,true);
  EqInt(n.Update(0,double.PositiveInfinity,0,60,true), HeadMouseNod.None, "inf");
  Check(n.Cancel, "inf cancels");
  n=Live();
  n.Update(0,-6,0,40,true);
  EqInt(n.Update(0,361,0,60,true), HeadMouseNod.None, "over 360");
  Check(n.Cancel&&!n.Freeze, "over 360 cancels");

  n=Live();
  n.Update(0,-6,0,40,true);
  n.Update(0,-16,0,60,true);
  EqInt(n.Update(0,-16,0,60,true), HeadMouseNod.None, "duplicate timestamp");
  Check(n.Freeze&&!n.Cancel&&!n.Started, "duplicate keeps the freeze and adds no edge");
  int dupClicks=0;
  for (int i=0; i<10; i++) if (n.Update(0,-16,0,60,true)==HeadMouseNod.LeftClick) dupClicks++;
  EqInt(dupClicks, 0, "duplicates do not click");

  n=Live();
  n.Update(0,-6,0,40,true);
  EqInt(n.Update(0,0,0,40+HeadMouseNod.StaleMs+20,true), HeadMouseNod.None, "stale");
  Check(n.Cancel&&!n.Freeze, "stale cancels");
  after=new List<Shot>();
  FeedNod(n, after, 40+HeadMouseNod.StaleMs+40, 0, 0, true);
  EqInt(Clicks(after), 1, "nod after stale clicks");

  n=Live();
  n.Update(0,-6,0,40,true);
  EqInt(n.Update(0,-16,0,20,true), HeadMouseNod.None, "rewind");
  Check(n.Cancel&&!n.Freeze, "rewind cancels");

  n=Live();
  n.Update(0,-6,0,40,true);
  Check(n.Disarm(), "disarm reports the cancelled freeze");
  Check(!n.Armed&&!n.Freeze&&n.Cancel, "disarm drops the freeze");
  after=new List<Shot>();
  FeedNod(n, after, 80, 0, 0, true);
  EqInt(Clicks(after), 0, "disarmed detector ignores a nod");
  EqInt(Starts(after), 0, "disarmed detector does not freeze");
  n.Arm();
  Check(n.Armed, "arm again");
  after=new List<Shot>();
  n.Update(0,0,0,400,true);
  FeedNod(n, after, 420, 0, 0, true);
  EqInt(Clicks(after), 1, "nod after arm clicks");

  n=Live();
  n.Update(0,-6,0,40,true);
  Check(n.Reset(), "reset reports the cancelled freeze");
  Check(n.Armed&&!n.Freeze, "reset stays armed");
  n.Update(0,0,0,80,true);
  after=new List<Shot>();
  FeedNod(n, after, 100, 0, 0, true);
  EqInt(Clicks(after), 1, "nod after reset clicks");

  n=Live();
  n.Update(0,-6,0,40,true);
  EqInt(n.Update(0,-16,0,60,false), HeadMouseNod.None, "wpods flag flip");
  Check(n.Cancel&&!n.Freeze, "source flip cancels");
 }

 static void Packets() {
  HeadMouseNod n=Live();
  n.Update(0,-6,0,40,true);
  Check(n.Freeze, "packet test froze");
  EqInt(n.PushPacket(null,60,true), HeadMouseNod.None, "null packet");
  Check(n.Cancel&&!n.Freeze, "null packet cancels");
  EqInt(n.PushPacket(new byte[8],80,true), HeadMouseNod.None, "short packet");

  byte[] packet=new byte[48];
  Buffer.BlockCopy(BitConverter.GetBytes(0.0),0,packet,24,8);
  Buffer.BlockCopy(BitConverter.GetBytes(0.0),0,packet,32,8);
  Buffer.BlockCopy(BitConverter.GetBytes(0.0),0,packet,40,8);
  n.Arm();
  EqInt(n.PushPacket(packet,100,true), HeadMouseNod.None, "zero packet calibrates");
  Check(!n.Started&&!n.Freeze, "zero packet is quiet");
 }

 // Live WPods sign: pitch rises when the chin lifts, so chin-down is negative.
 static double[] Shape() {
  return new double[]{0,-4,-10,-16,-18,-12,-6,-2,-1,0,0,0,0};
 }

 static List<Shot> Nod(bool wpods, double yaw, double roll) {
  List<Shot> log=new List<Shot>();
  HeadMouseNod n=Live(wpods);
  FeedNod(n, log, 40, yaw, roll, wpods);
  return log;
 }

 static long FeedNod(HeadMouseNod n, List<Shot> log, long t, double yaw, double roll, bool wpods) {
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) {
   log.Add(Take(n, yaw, shape[i], roll, t, wpods));
   t+=20;
  }
  return t;
 }

 static HeadMouseNod Live() { return Live(true); }

 static HeadMouseNod Live(bool wpods) {
  HeadMouseNod n=new HeadMouseNod();
  n.Update(0,0,0,0,wpods);
  n.Update(0,0,0,20,wpods);
  return n;
 }

 static Shot Take(HeadMouseNod n, double yaw, double pitch, double roll, long t, bool wpods) {
  int code=n.Update(yaw,pitch,roll,t,wpods);
  Shot s;
  s.t=t; s.code=code; s.pitch=pitch;
  s.started=n.Started; s.freeze=n.Freeze; s.candidate=n.Candidate; s.cancel=n.Cancel;
  s.anchorPitch=n.AnchorPitchDeg;
  return s;
 }

 struct Shot {
  public long t;
  public int code;
  public double pitch, anchorPitch;
  public bool started, freeze, candidate, cancel;
 }

 static int Clicks(List<Shot> log) {
  int n=0;
  for (int i=0; i<log.Count; i++) if (log[i].code==HeadMouseNod.LeftClick) n++;
  return n;
 }
 static int Starts(List<Shot> log) {
  int n=0;
  for (int i=0; i<log.Count; i++) if (log[i].started) n++;
  return n;
 }
 static int Cancels(List<Shot> log) {
  int n=0;
  for (int i=0; i<log.Count; i++) if (log[i].cancel) n++;
  return n;
 }
 static Shot Find(List<Shot> log, bool started, bool unused) {
  for (int i=0; i<log.Count; i++) if (log[i].started==started && started) return log[i];
  return log[0];
 }
 static Shot FindClick(List<Shot> log) {
  for (int i=0; i<log.Count; i++) if (log[i].code==HeadMouseNod.LeftClick) return log[i];
  return log[0];
 }
 static int IndexOfClick(List<Shot> log) {
  for (int i=0; i<log.Count; i++) if (log[i].code==HeadMouseNod.LeftClick) return i;
  return -1;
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

 static void EqDouble(double got, double want, string name) {
  checks++;
  if (Math.Abs(got-want)<=1e-9) return;
  bad++;
  Console.WriteLine("FAIL "+name+" got "+got.ToString("R")+" want "+want.ToString("R"));
 }
}
