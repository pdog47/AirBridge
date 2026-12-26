using System;

// Standalone checks for HeadDialMotion. Synthetic clocks only.
// Compile with the .NET Framework csc used by outputs/Build.ps1, both files, exe in temp.
class HeadDialMotionTests {
 static int bad, checks;

 static int Main() {
  Slots();
  Boundaries();
  DeadZone();
  MagnitudeHysteresis();
  AngleHysteresis();
  StaleAndBackwards();
  InvalidSamples();
  LatchAndReset();
  Wrap();
  if (bad==0) Console.WriteLine("PASS "+checks);
  else Console.WriteLine("bad="+bad+" checks="+checks);
  return bad;
 }

 static void Slots() {
  string[] names=new string[]{"volume up","next track","play/pause","volume down","previous track","mute"};
  for (int slot=0; slot<6; slot++) {
   HeadDialMotion m=new HeadDialMotion();
   EqInt(m.Selected, -1, names[slot]+" idle selected");
   EqDouble(m.Progress, 0, names[slot]+" idle progress");
   EqInt(m.Update(0, 0, 0), -1, names[slot]+" calibrate");
   double yaw, pitch;
   Offset(slot*60.0, 20.0, out yaw, out pitch);
   double prev=0;
   for (long t=100; t<=2000; t+=100) {
    int r=m.Update(yaw, pitch, t);
    Check(m.Progress>=-1e-12&&m.Progress<=1, names[slot]+" progress in range");
    if (t<900) {
     EqInt(r, -1, names[slot]+" before");
     EqInt(m.Selected, -1, names[slot]+" uncommitted");
     EqInt(m.Aim, slot, names[slot]+" aim");
     Check(m.Progress+1e-9>=prev, names[slot]+" progress rises");
     prev=m.Progress;
    } else if (t==900) {
     EqInt(r, slot, names[slot]+" fire");
     EqInt(m.Selected, slot, names[slot]+" selected");
     EqInt(m.Aim, slot, names[slot]+" aim latched");
     EqDouble(m.Progress, 1, names[slot]+" full");
    } else {
     EqInt(r, -1, names[slot]+" once");
     EqInt(m.Selected, slot, names[slot]+" stays");
     EqDouble(m.Progress, 1, names[slot]+" stays full");
    }
   }
   EqDouble(prev, 0.875, names[slot]+" progress at 700ms held");
  }
 }

 static void Boundaries() {
  EqInt(Arm(20, 0), HeadDialMotion.PlayPause, "pure right edge");
  EqInt(Arm(-20, 0), HeadDialMotion.Mute, "pure left edge");
  EqInt(Arm(0, 20), HeadDialMotion.VolumeUp, "pure up");
  EqInt(Arm(0, -20), HeadDialMotion.VolumeDown, "pure down");
 }

 static int Arm(double yaw, double pitch) {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  int r=m.Update(yaw, pitch, 100);
  EqInt(r, -1, "arm returns -1");
  return m.Aim;
 }

 static void DeadZone() {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  int fires=0;
  for (long t=100; t<=3000; t+=100) if (m.Update(0, 11, t)>=0) fires++;
  EqInt(fires, 0, "inside dead zone");
  EqInt(m.Aim, -1, "dead aim");
  EqInt(m.Selected, -1, "dead selected");
  EqDouble(m.Progress, 0, "dead progress");

  m=new HeadDialMotion();
  m.Update(0, 0, 0);
  for (long t=100; t<=3000; t+=100) if (m.Update(0, 9, t)>=0) fires++;
  EqInt(m.Aim, -1, "below enter does not arm");

  m=new HeadDialMotion();
  m.Update(0, 0, 0);
  EqInt(m.Update(0, 12, 100), -1, "enter sample");
  EqInt(m.Aim, HeadDialMotion.VolumeUp, "enter at 12 degrees");
  EqDouble(m.Progress, 0, "enter progress");
 }

 static void MagnitudeHysteresis() {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  int r=-1;
  for (long t=200; t<=900; t+=100) r=m.Update(0, 9, t);
  EqInt(r, HeadDialMotion.VolumeUp, "hold between exit and enter still selects");
  EqInt(m.Selected, HeadDialMotion.VolumeUp, "selected after soft relax");

  m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  m.Update(0, 20, 400);
  r=m.Update(0, 0, 500);
  EqInt(r, -1, "center cancels");
  EqInt(m.Aim, -1, "center clears aim");
  EqDouble(m.Progress, 0, "center clears progress");
  EqInt(m.Selected, -1, "center does not select");

  m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  int early=0;
  for (long t=200; t<=900; t+=100) if (m.Update(0, 7, t)>=0) early++;
  EqInt(early, 0, "below exit cancels the hold");
  EqInt(m.Aim, -1, "dropped aim");
  m.Update(0, 20, 1000);
  int got=-1; long when=-1; int fires=0;
  for (long t=1100; t<=2000; t+=100) {
   int x=m.Update(0, 20, t);
   if (x>=0) { fires++; got=x; when=t; }
  }
  EqInt(fires, 1, "rearm fires once");
  EqInt(got, HeadDialMotion.VolumeUp, "rearm index");
  EqInt((int)when, 1800, "rearm waits a fresh 800ms");
 }

 static void AngleHysteresis() {
  HeadDialMotion m=Fresh();
  int r=-1;
  for (long t=200; t<=900; t+=100) {
   double yaw, pitch;
   Offset(36, 20, out yaw, out pitch);
   r=m.Update(yaw, pitch, t);
  }
  EqInt(r, HeadDialMotion.VolumeUp, "36 degrees stays on volume up");
  EqInt(m.Selected, HeadDialMotion.VolumeUp, "sticky selected");

  m=Fresh();
  r=-1;
  int early=0;
  for (long t=200; t<=900; t+=100) {
   double yaw, pitch;
   Offset(42, 20, out yaw, out pitch);
   int x=m.Update(yaw, pitch, t);
   if (x>=0) early++;
   r=x;
  }
  EqInt(early, 0, "42 degrees restarts the hold");
  EqInt(m.Aim, HeadDialMotion.NextTrack, "slid to next track");
  EqDouble(m.Progress, 700.0/800.0, "restarted progress");
  double ny, np;
  Offset(42, 20, out ny, out np);
  EqInt(m.Update(ny, np, 1000), HeadDialMotion.NextTrack, "next track after a full new hold");
 }

 static HeadDialMotion Fresh() {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  return m;
 }

 static void StaleAndBackwards() {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  for (int i=0; i<20; i++) EqInt(m.Update(0, 20, 100), -1, "same timestamp");
  EqDouble(m.Progress, 0, "clock did not advance");
  EqInt(m.Update(0, 20, 900), -1, "stale jump does not select");
  EqInt(m.Selected, -1, "stale selected");
  EqDouble(m.Progress, 0, "stale progress");
  EqInt(m.Aim, HeadDialMotion.VolumeUp, "stale keeps the wedge");
  int fires=0; int got=-1;
  for (long t=1000; t<=1700; t+=100) {
   int r=m.Update(0, 20, t);
   if (r>=0) { fires++; got=r; }
  }
  EqInt(fires, 1, "fresh hold fires once");
  EqInt(got, HeadDialMotion.VolumeUp, "fresh hold index");

  m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  m.Update(0, 20, 400);
  EqDouble(m.Progress, 300.0/800.0, "progress before rewind");
  EqInt(m.Update(0, 20, 200), -1, "rewind");
  EqDouble(m.Progress, 0, "rewind clears progress");
  m.Update(0, 20, 600);
  fires=0; got=-1;
  for (long t=700; t<=1000; t+=100) {
   int r=m.Update(0, 20, t);
   if (r>=0) { fires++; got=r; }
  }
  EqInt(fires, 1, "after rewind fires once");
  EqInt(got, HeadDialMotion.VolumeUp, "after rewind index");

  m=new HeadDialMotion();
  EqInt(m.Update(0, 0, -1000), -1, "negative calibrate");
  fires=0; got=-1; long when=0;
  for (long t=-900; t<=-100; t+=100) {
   int r=m.Update(0, 20, t);
   if (r>=0) { fires++; got=r; when=t; }
  }
  EqInt(fires, 1, "negative clock fires once");
  EqInt(got, HeadDialMotion.VolumeUp, "negative clock index");
  EqInt((int)when, -100, "negative clock at 800ms");
 }

 static void InvalidSamples() {
  HeadDialMotion m=new HeadDialMotion();
  EqInt(m.Update(double.NaN, 0, 0), -1, "nan yaw");
  EqInt(m.Update(0, double.NaN, 1), -1, "nan pitch");
  EqInt(m.Update(double.PositiveInfinity, 0, 2), -1, "pos inf");
  EqInt(m.Update(0, double.NegativeInfinity, 3), -1, "neg inf");
  EqInt(m.Selected, -1, "invalid did not select");
  EqDouble(m.Progress, 0, "invalid progress");
  EqInt(m.Update(0, 20, 100), -1, "first finite calibrates");
  int fires=0;
  for (long t=200; t<=2000; t+=100) if (m.Update(0, 20, t)>=0) fires++;
  EqInt(fires, 0, "calibrated pose is neutral");
  EqInt(m.Aim, -1, "still centered");
  fires=0; int got=-1; long when=0;
  for (long t=2100; t<=4000; t+=100) {
   int r=m.Update(0, 40, t);
   if (r>=0) { fires++; got=r; when=t; }
  }
  EqInt(fires, 1, "real look fires once");
  EqInt(got, HeadDialMotion.VolumeUp, "real look index");
  EqInt((int)when, 2900, "real look dwell");

  m=new HeadDialMotion();
  m.Update(0, 0, 0);
  m.Update(0, 20, 100);
  EqInt(m.Update(double.NaN, double.NaN, 200), -1, "nan during hold");
  EqInt(m.Aim, HeadDialMotion.VolumeUp, "nan keeps aim");
  EqInt(m.Selected, -1, "nan does not commit");
  int last=-1;
  for (long t=300; t<=900; t+=100) last=m.Update(0, 20, t);
  EqInt(last, HeadDialMotion.VolumeUp, "hold survives a bad sample");
  EqInt(m.Update(double.NaN, 1, 1000), -1, "nan after latch");
  EqInt(m.Selected, HeadDialMotion.VolumeUp, "latch survives nan");
  EqDouble(m.Progress, 1, "latch progress survives nan");
 }

 static void LatchAndReset() {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  int fires=0;
  for (long t=100; t<=900; t+=100) {
   int r=m.Update(0, 20, t);
   if (r>=0) fires++;
  }
  EqInt(fires, 1, "single fire");
  fires=0;
  for (long t=1000; t<=4000; t+=100) if (m.Update(0, -30, t)>=0) fires++;
  EqInt(fires, 0, "latch ignores a new look");
  EqInt(m.Selected, HeadDialMotion.VolumeUp, "latch keeps volume up");
  EqDouble(m.Progress, 1, "latch progress");

  m.Update(0, 20, 100);
  m.Update(0, 20, 500);
  m.Reset();
  EqInt(m.Selected, -1, "reset selected");
  EqInt(m.Aim, -1, "reset aim");
  EqDouble(m.Progress, 0, "reset progress");
  EqInt(m.Update(0, 20, 600), -1, "reset calibrates again");
  fires=0;
  for (long t=700; t<=2500; t+=100) if (m.Update(0, 20, t)>=0) fires++;
  EqInt(fires, 0, "new neutral does not select");
  fires=0; int got=-1; long when=0;
  for (long t=2600; t<=4000; t+=100) {
   int r=m.Update(0, -20, t);
   if (r>=0) { fires++; got=r; when=t; }
  }
  EqInt(fires, 1, "after reset fires once");
  EqInt(got, HeadDialMotion.VolumeDown, "after reset index");
  EqInt((int)when, 3400, "after reset dwell");
 }

 static void Wrap() {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(170, 0, 0);
  int fires=0; int got=-1;
  for (long t=100; t<=2000; t+=100) {
   int r=m.Update(-170, 20, t);
   if (r>=0) { fires++; got=r; }
  }
  EqInt(fires, 1, "yaw wrap fires once");
  EqInt(got, HeadDialMotion.NextTrack, "yaw wrap is a short right look");

  m=new HeadDialMotion();
  m.Update(0, 170, 0);
  fires=0; got=-1;
  for (long t=100; t<=2000; t+=100) {
   int r=m.Update(0, -170, t);
   if (r>=0) { fires++; got=r; }
  }
  EqInt(fires, 1, "pitch wrap fires once");
  EqInt(got, HeadDialMotion.VolumeUp, "pitch wrap is a short look up");

  EqInt(HoldOffset(740, 20), HeadDialMotion.NextTrack, "yaw 740 wraps to next");
  EqInt(HoldOffset(-700, 20), HeadDialMotion.NextTrack, "yaw -700 wraps to next");
  EqInt(HoldStraight(170, 530), HeadDialMotion.VolumeUp, "full turns of yaw stay volume up");
 }

 static int HoldOffset(double yaw, double pitch) {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(0, 0, 0);
  int fires=0; int got=-1;
  for (long t=100; t<=2000; t+=100) {
   int r=m.Update(yaw, pitch, t);
   if (r>=0) { fires++; got=r; }
  }
  EqInt(fires, 1, "wrapped hold once");
  return got;
 }

 static int HoldStraight(double neutralYaw, double yaw) {
  HeadDialMotion m=new HeadDialMotion();
  m.Update(neutralYaw, 0, 0);
  int fires=0; int got=-1;
  for (long t=100; t<=2000; t+=100) {
   int r=m.Update(yaw, 20, t);
   if (r>=0) { fires++; got=r; }
  }
  EqInt(fires, 1, "straight hold once");
  return got;
 }

 static void Offset(double clockwiseDeg, double mag, out double yaw, out double pitch) {
  double r=clockwiseDeg*Math.PI/180.0;
  yaw=mag*Math.Sin(r);
  pitch=mag*Math.Cos(r);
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
