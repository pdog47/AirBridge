using System;
using System.Collections.Generic;

// Standalone checks for HeadMouseTilt. Synthetic clocks only. No OS input.
// Compile with the .NET Framework csc used by outputs/Build.ps1, both files, exe in temp.
class HeadMouseTiltTests {
 static int bad, checks;

#if !AIRBRIDGE_TEST
 static int Main() { return Run(); }
#endif

 public static int Run() {
  bad=0; checks=0;
  Contract();
  SlowAim();
  MediumAim();
  PitchAim();
  CleanTilt();
  TiltWhileAimed();
  YawedAim();
  NodAlone();
  LeftTilt();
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
  Check(HeadMouseTilt.LeftClick==0, "left click code");
  Check(HeadMouseTilt.None==-1, "none code");
  Check(HeadMouseTilt.CandidateDeg<HeadMouseTilt.DepthDeg, "freeze before full depth");
  Check(HeadMouseTilt.MinRightDegPerSec>HeadMouseTilt.SlewDegPerSec+5, "aim slower than a tilt");
  Check(HeadMouseTilt.StaleMs==500, "stale is 500 ms");
  Check(HeadMouseTilt.DebounceMs>0&&HeadMouseTilt.CooldownMs>HeadMouseTilt.DebounceMs, "debounce then cooldown");
  HeadMouseTilt n=new HeadMouseTilt();
  Check(n.Armed, "starts armed");
  EqInt(n.Update(0,0,0,0,true), HeadMouseTilt.None, "calibrate");
  Check(!n.Started&&!n.Freeze&&!n.Candidate&&!n.Cancel, "calibrate is quiet");
 }

 static void SlowAim() {
  HeadMouseTilt n=Live();
  double step=HeadMouseTilt.SlewDegPerSec*0.02*0.5;
  int starts=0, clicks=0, cancels=0;
  double roll=0;
  for (long t=40; t<=1600; t+=20) {
   roll-=step;
   int c=n.Update(0,0,roll,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   Check(!n.Freeze, "slow aim does not freeze");
  }
  EqInt(starts, 0, "slow aim never starts");
  EqInt(clicks, 0, "slow aim never clicks");
  EqInt(cancels, 0, "slow aim never cancels");
 }

 static void MediumAim() {
  HeadMouseTilt n=Live();
  double rate=(HeadMouseTilt.SlewDegPerSec+HeadMouseTilt.MinRightDegPerSec)*0.5;
  double step=rate*0.02;
  int starts=0, clicks=0;
  double roll=0;
  long t=40;
  for (int i=0; i<40; i++) {
   roll-=step;
   int c=n.Update(0,0,roll,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseTilt.LeftClick) clicks++;
   Check(!n.Freeze, "medium aim does not freeze");
   t+=20;
  }
  for (int i=0; i<15; i++) {
   int c=n.Update(0,0,roll,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseTilt.LeftClick) clicks++;
   t+=20;
  }
  EqInt(starts, 0, "medium aim never starts");
  EqInt(clicks, 0, "medium aim never clicks");
 }

 static void PitchAim() {
  HeadMouseTilt n=Live();
  double step=HeadMouseTilt.SlewDegPerSec*0.02*0.5;
  int clicks=0, starts=0;
  double pitch=0;
  for (long t=40; t<=1200; t+=20) {
   pitch-=step;
   if (n.Update(0,pitch,0,t,true)==HeadMouseTilt.LeftClick) clicks++;
   if (n.Started) starts++;
  }
  EqInt(starts, 0, "pitch aim never starts");
  EqInt(clicks, 0, "pitch aim never clicks");

  n=Live();
  double p=0, roll=0;
  clicks=0; starts=0;
  for (long t=40; t<=1200; t+=20) {
   p-=step; roll-=step;
   if (n.Update(0,p,roll,t,true)==HeadMouseTilt.LeftClick) clicks++;
   if (n.Started) starts++;
  }
  EqInt(starts, 0, "diagonal aim never starts");
  EqInt(clicks, 0, "diagonal aim never clicks");
 }

 static void CleanTilt() {
  List<Shot> log=Tilt(true, 0, 0);
  int clicks=Clicks(log), starts=Starts(log), cancels=Cancels(log);
  EqInt(clicks, 1, "one click");
  EqInt(starts, 1, "one early candidate");
  EqInt(cancels, 0, "clean tilt does not cancel");
  Shot start=Find(log, true, false);
  Check(start.t>0, "candidate has a time");
  Check(start.right<HeadMouseTilt.DepthDeg, "freeze before full depth");
  Check(start.right>0, "freeze after the tilt begins");
  EqDouble(start.anchorRight, 0, "anchor is the aim right");
  Check(start.freeze&&start.candidate&&!start.cancel, "start freezes");
  Shot click=FindClick(log);
  Check(click.freeze&&click.candidate&&!click.started&&!click.cancel, "click sample still frozen");
  Check(click.t>start.t, "click is after the freeze");
  Check(Math.Abs(click.right)<=HeadMouseTilt.ReturnDeg, "click is on the return");
  int i=IndexOfClick(log);
  Check(i+1<log.Count, "sample after click");
  Check(!log[i+1].freeze&&!log[i+1].candidate&&log[i+1].code==HeadMouseTilt.None, "freeze drops after the click");
  int whileOut=0;
  for (int k=0; k<i; k++) if (log[k].right>HeadMouseTilt.ReturnDeg&&log[k].code==HeadMouseTilt.LeftClick) whileOut++;
  EqInt(whileOut, 0, "no click on the way out");
 }

 static void TiltWhileAimed() {
  HeadMouseTilt n=Live();
  double step=HeadMouseTilt.SlewDegPerSec*0.02*0.5;
  double pitch=0;
  long t=40;
  for (int i=0; i<40; i++) { pitch-=step; n.Update(0,pitch,0,t,true); t+=20; }
  List<Shot> log=new List<Shot>();
  FeedTilt(n, log, t, 0, pitch, true);
  EqInt(Clicks(log), 1, "tilt while aimed down clicks once");
  EqInt(Starts(log), 1, "aimed tilt still freezes early");

  n=Live();
  pitch=0; t=40;
  for (int i=0; i<40; i++) { pitch+=step; n.Update(0,pitch,0,t,true); t+=20; }
  log=new List<Shot>();
  FeedTilt(n, log, t, 0, pitch, true);
  EqInt(Clicks(log), 1, "tilt while aimed up clicks once");
  EqInt(Starts(log), 1, "chin-up aimed tilt still freezes early");
 }

 // A single left AirPod still uses the WPods axis. A slow yaw aim moves the
 // right axis slowly, so it must not block or cancel a real tilt from there.
 static void YawedAim() {
  HeadMouseTilt n=Live();
  double step=HeadMouseTilt.SlewDegPerSec*0.02*0.5;
  double yaw=0;
  long t=40;
  for (int i=0; i<40; i++) { yaw+=step; n.Update(yaw,0,0,t,true); t+=20; }
  List<Shot> log=new List<Shot>();
  FeedTilt(n, log, t, yaw, 0, true);
  EqInt(Clicks(log), 1, "tilt while yawed to the left clicks once");
  EqInt(Starts(log), 1, "yawed tilt still freezes early");
 }

 static void NodAlone() {
  List<Shot> log=new List<Shot>();
  HeadMouseTilt n=Live();
  long t=40;
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) {
   log.Add(Take(n, 0, shape[i], 0, t, true));
   t+=20;
  }
  EqInt(Clicks(log), 0, "nod alone is not a click");
  EqInt(Starts(log), 0, "nod alone does not freeze");

  n=Live();
  log=new List<Shot>();
  t=40;
  for (int i=0; i<shape.Length; i++) {
   log.Add(Take(n, 0, -shape[i], 0, t, true));
   t+=20;
  }
  EqInt(Clicks(log), 0, "chin up alone is not a click");
  EqInt(Starts(log), 0, "chin up alone does not freeze");
 }

 static void LeftTilt() {
  List<Shot> log=new List<Shot>();
  HeadMouseTilt n=Live();
  long t=40;
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) {
   log.Add(Take(n, 0, 0, shape[i], t, true));
   t+=20;
  }
  EqInt(Clicks(log), 0, "left tilt on wpods does not click");
  EqInt(Starts(log), 0, "left tilt on wpods does not freeze");

  n=Live(false);
  log=new List<Shot>();
  t=40;
  for (int i=0; i<shape.Length; i++) {
   log.Add(Take(n, 0, 0, -shape[i], t, false));
   t+=20;
  }
  EqInt(Clicks(log), 0, "left tilt off wpods does not click");
  EqInt(Starts(log), 0, "left tilt off wpods does not freeze");
 }

 static void FastLookHolds() {
  HeadMouseTilt n=Live();
  double step=Math.Max(HeadMouseTilt.MinRightDegPerSec+20, 80)*0.02;
  int starts=0, clicks=0, cancels=0;
  bool froze=false;
  double roll=0;
  long t=40;
  for (int i=0; i<12; i++) {
   roll-=step;
   int c=n.Update(0,0,roll,t,true);
   if (n.Started) starts++;
   if (n.Freeze) froze=true;
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   t+=20;
  }
  for (int i=0; i<40; i++) {
   int c=n.Update(0,0,roll,t,true);
   if (n.Started) starts++;
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   t+=20;
  }
  EqInt(starts, 1, "fast look freezes once");
  Check(froze, "fast look sets freeze");
  EqInt(cancels, 1, "held look cancels");
  EqInt(clicks, 0, "held look does not click");
 }

 static void Incomplete() {
  HeadMouseTilt n=Live();
  int clicks=0, cancels=0, starts=0;
  n.Update(0,0,-6,40,true);
  if (n.Started) starts++;
  long t=60;
  for (int i=0; i<8; i++) { n.Update(0,0,-18,t,true); if (n.Started) starts++; t+=20; }
  while (t<40+HeadMouseTilt.WindowMs+80) {
   int c=n.Update(0,0,-18,t,true);
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
   if (n.Started) starts++;
   t+=20;
  }
  n.Update(0,0,0,t,true);
  EqInt(starts, 1, "incomplete tilt freezes");
  EqInt(cancels, 1, "incomplete tilt cancels");
  EqInt(clicks, 0, "incomplete tilt does not click");
 }

 static void Shallow() {
  HeadMouseTilt n=Live();
  int clicks=0, cancels=0;
  long[] ts={40,60,80,100,140,180,220,300};
  double[] rs={5,9,10,10,2,1,0,0};
  for (int i=0; i<ts.Length; i++) {
   int c=n.Update(0,0,-rs[i],ts[i],true);
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(cancels, 1, "shallow tilt cancels");
  EqInt(clicks, 0, "shallow tilt does not click");
 }

 static void Spike() {
  HeadMouseTilt n=Live();
  int clicks=0, cancels=0;
  n.Update(0,0,-16,40,true);
  for (long t=60; t<=400; t+=20) {
   int c=n.Update(0,0,0,t,true);
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(cancels, 1, "spike cancels");
  EqInt(clicks, 0, "spike does not click");
 }

 static void Shake() {
  HeadMouseTilt n=Live();
  int clicks=0, starts=0;
  long t=40;
  for (int i=0; i<30; i++) {
   double right=(i%2==0?3:-1);
   double pitch=(i%2==0?22:-22);
   int c=n.Update(0,pitch,-right,t,true);
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Started) starts++;
   t+=20;
  }
  EqInt(clicks, 0, "shake does not click");
  EqInt(starts, 0, "shake does not start a tilt");

  n=Live();
  clicks=0; int cancels=0;
  n.Update(0,0,-6,40,true);
  n.Update(0,0,-16,60,true);
  int c2=n.Update(0,-25,-18,80,true);
  if (c2==HeadMouseTilt.LeftClick) clicks++;
  if (n.Cancel) cancels++;
  for (long u=100; u<=500; u+=20) {
   int c=n.Update(0,0,0,u,true);
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(cancels, 1, "pitch during a wpods tilt cancels");
  EqInt(clicks, 0, "pitch during a wpods tilt does not click");

  List<Shot> still=new List<Shot>();
  HeadMouseTilt other=Live(false);
  FeedTilt(other, still, 40, 30, 0, false);
  EqInt(Clicks(still), 1, "non-wpods yaw is not a shake");

  HeadMouseTilt rolled=Live();
  int rc=0, rs=0;
  rolled.Update(0,0,-6,40,true);
  rolled.Update(0,0,20,60,true);
  if (rolled.Cancel) rc++;
  for (long u=80; u<=400; u+=20) {
   int c=rolled.Update(0,0,0,u,true);
   if (c==HeadMouseTilt.LeftClick) rs++;
   if (rolled.Cancel) rc++;
  }
  Check(rc>=1, "roll shake cancels");
  EqInt(rs, 0, "roll shake does not click");
 }

 static void Bounce() {
  HeadMouseTilt n=Live();
  long[] ts={40,60,80,100,140,160,180,220,260,300,340};
  double[] rs={6,16,18,10,2,12,18,8,2,0,0};
  int clicks=0, cancels=0;
  for (int i=0; i<ts.Length; i++) {
   int c=n.Update(0,0,-rs[i],ts[i],true);
   if (c==HeadMouseTilt.LeftClick) clicks++;
   if (n.Cancel) cancels++;
  }
  EqInt(clicks, 0, "bounce does not click");
  EqInt(cancels, 1, "bounce cancels");

  List<Shot> again=Tilt(true, 0, 0);
  EqInt(Clicks(again), 1, "a later clean tilt still clicks once");
 }

 static void Cooldown() {
  List<Shot> log=new List<Shot>();
  HeadMouseTilt n=Live();
  long t=FeedTilt(n, log, 40, 0, 0, true);
  EqInt(Clicks(log), 1, "first tilt clicks");
  long clickAt=FindClick(log).t;
  int extra=0;
  long u=clickAt+20;
  double[] shape=Shape();
  while (u<clickAt+HeadMouseTilt.CooldownMs) {
   for (int i=0; i<shape.Length&&u<clickAt+HeadMouseTilt.CooldownMs; i++) {
    int c=n.Update(0,0,-shape[i],u,true);
    if (c==HeadMouseTilt.LeftClick) extra++;
    u+=20;
   }
  }
  EqInt(extra, 0, "cooldown swallows the next tilt");
  n.Update(0,0,0,clickAt+HeadMouseTilt.CooldownMs,true);
  List<Shot> second=new List<Shot>();
  FeedTilt(n, second, clickAt+HeadMouseTilt.CooldownMs+20, 0, 0, true);
  EqInt(Clicks(second), 1, "tilt after cooldown clicks once");
 }

 static void InvalidStaleDisarm() {
  HeadMouseTilt n=Live();
  n.Update(0,0,-6,40,true);
  Check(n.Freeze, "freeze before a bad sample");
  EqInt(n.Update(double.NaN,0,0,60,true), HeadMouseTilt.None, "nan returns none");
  Check(n.Cancel&&!n.Freeze, "nan cancels the freeze");
  EqInt(n.Update(0,0,0,80,true), HeadMouseTilt.None, "next finite sample calibrates");
  List<Shot> after=new List<Shot>();
  FeedTilt(n, after, 100, 0, 0, true);
  EqInt(Clicks(after), 1, "tilt after nan still clicks");

  n=Live();
  n.Update(0,0,-6,40,true);
  EqInt(n.Update(0,double.PositiveInfinity,0,60,true), HeadMouseTilt.None, "inf");
  Check(n.Cancel, "inf cancels");
  n=Live();
  n.Update(0,0,-6,40,true);
  EqInt(n.Update(0,0,361,60,true), HeadMouseTilt.None, "over 360");
  Check(n.Cancel&&!n.Freeze, "over 360 cancels");

  n=Live();
  n.Update(0,0,-6,40,true);
  n.Update(0,0,-16,60,true);
  EqInt(n.Update(0,0,-16,60,true), HeadMouseTilt.None, "duplicate timestamp");
  Check(n.Freeze&&!n.Cancel&&!n.Started, "duplicate keeps the freeze and adds no edge");
  int dupClicks=0;
  for (int i=0; i<10; i++) if (n.Update(0,0,-16,60,true)==HeadMouseTilt.LeftClick) dupClicks++;
  EqInt(dupClicks, 0, "duplicates do not click");

  n=Live();
  n.Update(0,0,-6,40,true);
  EqInt(n.Update(0,0,0,40+HeadMouseTilt.StaleMs+20,true), HeadMouseTilt.None, "stale");
  Check(n.Cancel&&!n.Freeze, "stale cancels");
  after=new List<Shot>();
  FeedTilt(n, after, 40+HeadMouseTilt.StaleMs+40, 0, 0, true);
  EqInt(Clicks(after), 1, "tilt after stale clicks");

  n=Live();
  n.Update(0,0,-6,40,true);
  EqInt(n.Update(0,0,-16,20,true), HeadMouseTilt.None, "rewind");
  Check(n.Cancel&&!n.Freeze, "rewind cancels");

  n=Live();
  n.Update(0,0,-6,40,true);
  Check(n.Disarm(), "disarm reports the cancelled freeze");
  Check(!n.Armed&&!n.Freeze&&n.Cancel, "disarm drops the freeze");
  after=new List<Shot>();
  FeedTilt(n, after, 80, 0, 0, true);
  EqInt(Clicks(after), 0, "disarmed detector ignores a tilt");
  EqInt(Starts(after), 0, "disarmed detector does not freeze");
  n.Arm();
  Check(n.Armed, "arm again");
  after=new List<Shot>();
  n.Update(0,0,0,400,true);
  FeedTilt(n, after, 420, 0, 0, true);
  EqInt(Clicks(after), 1, "tilt after arm clicks");

  n=Live();
  n.Update(0,0,-6,40,true);
  Check(n.Reset(), "reset reports the cancelled freeze");
  Check(n.Armed&&!n.Freeze, "reset stays armed");
  n.Update(0,0,0,80,true);
  after=new List<Shot>();
  FeedTilt(n, after, 100, 0, 0, true);
  EqInt(Clicks(after), 1, "tilt after reset clicks");

  n=Live();
  n.Update(0,0,-6,40,true);
  EqInt(n.Update(0,0,-16,60,false), HeadMouseTilt.None, "wpods flag flip");
  Check(n.Cancel&&!n.Freeze, "source flip cancels");
 }

 static void Packets() {
  HeadMouseTilt n=Live();
  n.Update(0,0,-6,40,true);
  Check(n.Freeze, "packet test froze");
  EqInt(n.PushPacket(null,60,true), HeadMouseTilt.None, "null packet");
  Check(n.Cancel&&!n.Freeze, "null packet cancels");
  EqInt(n.PushPacket(new byte[8],80,true), HeadMouseTilt.None, "short packet");

  byte[] packet=new byte[48];
  Buffer.BlockCopy(BitConverter.GetBytes(0.0),0,packet,24,8);
  Buffer.BlockCopy(BitConverter.GetBytes(0.0),0,packet,32,8);
  Buffer.BlockCopy(BitConverter.GetBytes(0.0),0,packet,40,8);
  n.Arm();
  EqInt(n.PushPacket(packet,100,true), HeadMouseTilt.None, "zero packet calibrates");
  Check(!n.Started&&!n.Freeze, "zero packet is quiet");
 }

 // Live WPods sign: right = -(yaw + roll), so a right tilt on the roll axis is
 // negative roll. Shape here is the right-axis excursion over 20 ms samples.
 static double[] Shape() {
  return new double[]{0,4,10,16,18,12,6,2,1,0,0,0,0};
 }

 static List<Shot> Tilt(bool wpods, double yaw, double pitch) {
  List<Shot> log=new List<Shot>();
  HeadMouseTilt n=Live(wpods);
  FeedTilt(n, log, 40, yaw, pitch, wpods);
  return log;
 }

 static long FeedTilt(HeadMouseTilt n, List<Shot> log, long t, double yaw, double pitch, bool wpods) {
  double[] shape=Shape();
  for (int i=0; i<shape.Length; i++) {
   double roll=wpods?-shape[i]:shape[i];
   log.Add(Take(n, yaw, pitch, roll, t, wpods));
   t+=20;
  }
  return t;
 }

 static HeadMouseTilt Live() { return Live(true); }

 static HeadMouseTilt Live(bool wpods) {
  HeadMouseTilt n=new HeadMouseTilt();
  n.Update(0,0,0,0,wpods);
  n.Update(0,0,0,20,wpods);
  return n;
 }

 static Shot Take(HeadMouseTilt n, double yaw, double pitch, double roll, long t, bool wpods) {
  int code=n.Update(yaw,pitch,roll,t,wpods);
  Shot s;
  s.t=t; s.code=code;
  s.right=wpods?-(yaw+roll):roll;
  s.started=n.Started; s.freeze=n.Freeze; s.candidate=n.Candidate; s.cancel=n.Cancel;
  s.anchorRight=n.AnchorRightDeg;
  return s;
 }

 struct Shot {
  public long t;
  public int code;
  public double right, anchorRight;
  public bool started, freeze, candidate, cancel;
 }

 static int Clicks(List<Shot> log) {
  int n=0;
  for (int i=0; i<log.Count; i++) if (log[i].code==HeadMouseTilt.LeftClick) n++;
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
  for (int i=0; i<log.Count; i++) if (log[i].code==HeadMouseTilt.LeftClick) return log[i];
  return log[0];
 }
 static int IndexOfClick(List<Shot> log) {
  for (int i=0; i<log.Count; i++) if (log[i].code==HeadMouseTilt.LeftClick) return i;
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
