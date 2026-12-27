using System;

// Standalone checks for HeadMouseMotion. Synthetic clocks only, no OS input.
// Compile with the .NET Framework csc used by outputs/Build.ps1, both files, exe in temp.
class HeadMouseMotionTests {
 static int bad, checks;

#if !AIRBRIDGE_TEST
 static int Main() { return Run(); }
#endif

 public static int Run() {
  bad=0; checks=0;
  NeutralAndSigns();
  PacketInput();
  Jitter();
  SlowMove();
  Smoothing();
  BoundedSpeed();
  FastLookCatchUp();
  YawWrap();
  InvalidReset();
  StaleBackwardsDuplicate();
  ResetClears();
  CalibrationRange();
  CalibrationFailure();
  CalibrationValidation();
  CalibratedSteering();
  CalibrationSurvives();
  ObserveOnlyCalibration();
  if (bad==0) Console.WriteLine("PASS "+checks);
  else Console.WriteLine("bad="+bad+" checks="+checks);
  return bad;
 }

 static void NeutralAndSigns() {
  HeadMouseMotion m=new HeadMouseMotion();
  int dx, dy;
  bool moved=m.Update(0, 0, 0, 0, true, out dx, out dy);
  Check(!moved, "idle move flag");
  No(dx, dy, "idle");

  m=new HeadMouseMotion();
  moved=m.Update(0, 20, 0, 100, true, out dx, out dy);
  Check(!moved, "first sample neutral flag");
  No(dx, dy, "first sample neutral");
  moved=m.Update(0, 20, 0, 120, true, out dx, out dy);
  Check(!moved, "same pose neutral flag");
  No(dx, dy, "same pose stays neutral");

  // WPods: right = -(yaw + roll). Raw yaw down is pointer right.
  m=Cal(true, 0, 0, 0, 0);
  m.Update(-10, 0, 0, 20, true, out dx, out dy);
  Check(dx>0&&dy==0, "wpods yaw right");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(10, 0, 0, 20, true, out dx, out dy);
  Check(dx<0&&dy==0, "wpods yaw left");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(-10, 0, 5, 20, true, out dx, out dy);
  // left = -10 + 5 = -5, right = +5 -> right
  Check(dx>0&&dy==0, "wpods yaw plus roll right");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(4, 0, 6, 20, true, out dx, out dy);
  // left = 10, right = -10 -> left
  Check(dx<0&&dy==0, "wpods yaw plus roll left");

  // Non-WPods: right = roll; yaw is ignored.
  m=Cal(false, 0, 0, 0, 0);
  m.Update(30, 0, 0, 20, false, out dx, out dy);
  No(dx, dy, "non-wpods ignores yaw");

  m=Cal(false, 0, 0, 0, 0);
  m.Update(0, 0, 10, 20, false, out dx, out dy);
  Check(dx>0&&dy==0, "non-wpods roll right");

  m=Cal(false, 0, 0, 0, 0);
  m.Update(0, 0, -10, 20, false, out dx, out dy);
  Check(dx<0&&dy==0, "non-wpods roll left");

  // Live WPods pitch positive is chin-up -> pointer up (-dy).
  m=Cal(true, 0, 0, 0, 0);
  m.Update(0, 10, 0, 20, true, out dx, out dy);
  Check(dy<0&&dx==0, "wpods pitch up");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(0, -10, 0, 20, true, out dx, out dy);
  Check(dy>0&&dx==0, "wpods pitch down");

  m=Cal(false, 0, 0, 0, 0);
  m.Update(0, 10, 0, 20, false, out dx, out dy);
  Check(dy<0&&dx==0, "non-wpods pitch up");

  m=Cal(false, 0, 0, 0, 0);
  m.Update(0, -10, 0, 20, false, out dx, out dy);
  Check(dy>0&&dx==0, "non-wpods pitch down");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(-10, 10, 0, 20, true, out dx, out dy);
  Check(dx>0&&dy<0, "diagonal up right");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(10, -10, 0, 20, true, out dx, out dy);
  Check(dx<0&&dy>0, "diagonal down left");
 }

 static void PacketInput() {
  byte[] packet=new byte[48];
  PutDouble(packet, 24, -5);
  PutDouble(packet, 32, 5);
  PutDouble(packet, 40, 0);
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  bool moved=m.PushPacket(packet, 20, true, out dx, out dy);
  Check(moved, "packet moves");
  Check(dx>0&&dy<0, "packet signs");

  HeadMouseMotion n=Cal(true, 0, 0, 0, 0);
  int ux, uy;
  n.Update(-5, 5, 0, 20, true, out ux, out uy);
  EqInt(dx, ux, "packet dx matches update");
  EqInt(dy, uy, "packet dy matches update");

  byte[] rollOnly=new byte[48];
  PutDouble(rollOnly, 40, 8);
  HeadMouseMotion r=Cal(false, 0, 0, 0, 0);
  moved=r.PushPacket(rollOnly, 20, false, out dx, out dy);
  Check(moved&&dx>0&&dy==0, "packet roll offset");

  moved=m.PushPacket(null, 40, true, out dx, out dy);
  Check(!moved, "null packet flag");
  No(dx, dy, "null packet");
  moved=m.PushPacket(new byte[47], 40, true, out dx, out dy);
  Check(!moved, "short packet flag");
  No(dx, dy, "short packet");
  moved=m.PushPacket(packet, 60, true, out dx, out dy);
  Check(!moved, "packet after bad is neutral");
  No(dx, dy, "packet neutral");
 }

 static void Jitter() {
  HeadMouseMotion m=Cal(true, 5, 10, 0, 0);
  int dx, dy;
  bool any=false;
  for (int i=0; i<200; i++) {
   double j=(i%2==0?1:-1)*0.3;
   long t=20+i*20;
   bool moved=m.Update(5+j, 10-j, 0, t, true, out dx, out dy);
   if (moved||dx!=0||dy!=0) any=true;
  }
  Check(!any, "jitter inside dead zone emits nothing");

  m=Cal(false, 0, 0, 5, 0);
  any=false;
  for (int i=0; i<200; i++) {
   double j=(i%2==0?1:-1)*0.25;
   long t=20+i*20;
   if (m.Update(0, 0, 5+j, t, false, out dx, out dy)||dx!=0||dy!=0) any=true;
  }
  Check(!any, "non-wpods jitter emits nothing");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(-0.5, 0, 0, 20, true, out dx, out dy);
  No(dx, dy, "dead zone edge holds");
  m.Update(-0.6, 0, 0, 40, true, out dx, out dy);
  Check(dx>0, "past dead zone emits");

  // Jitter must not shift the anchor: same move as a clean run.
  m=Cal(true, 5, 10, 0, 0);
  for (int i=0; i<200; i++) {
   double j=(i%2==0?1:-1)*0.3;
   long t=20+i*20;
   m.Update(5+j, 10-j, 0, t, true, out dx, out dy);
  }
  HeadMouseMotion clean=Cal(true, 5, 10, 0, 4000);
  int mx, my, cx, cy;
  m.Update(-5, 10, 0, 4020, true, out mx, out my);
  clean.Update(-5, 10, 0, 4020, true, out cx, out cy);
  Check(mx>0&&mx==cx&&my==cy, "jitter leaves anchor unchanged");
 }

 static void SlowMove() {
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  long t=0;
  int sum=0, first=-1;
  for (int i=0; i<200; i++) {
   t+=20;
   m.Update(-i*0.1, 0, 0, t, true, out dx, out dy);
   Check(dx>=0, "slow move never reverses");
   EqInt(dy, 0, "slow move dy");
   if (dx!=0&&first<0) first=i;
   sum+=dx;
  }
  EqInt(first, 6, "dead zone delays slow move");
  for (int i=0; i<100; i++) {
   t+=20;
   m.Update(-20.0, 0, 0, t, true, out dx, out dy);
   Check(dx>=0, "slow tail never reverses");
   sum+=dx;
  }
  // 19.9 deg moved, with up to one 0.5 deg dead-zone offset held back: 194..199 px.
  Check(sum>=193&&sum<=200, "slow move total pixels");
 }

 static void Smoothing() {
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  long t=0;
  int[] steps=new int[60];
  int total=0;
  for (int i=0; i<60; i++) {
   t+=20;
   m.Update(-(i+1)*1.0, 0, 0, t, true, out dx, out dy);
   steps[i]=dx;
   total+=dx;
   EqInt(dy, 0, "smooth dy");
   Check(dx>=0, "smooth nonnegative");
  }
  Check(steps[0]>0&&steps[0]<steps[59], "smoothing ramps output");
  int steady=0;
  for (int i=50; i<60; i++) steady+=steps[i];
  Check(steady>=95&&steady<=105, "steady pixel rate");
  for (int i=0; i<60; i++) {
   t+=20;
   m.Update(-60.0, 0, 0, t, true, out dx, out dy);
   Check(dx>=0, "decay nonnegative");
   if (i>=20) EqInt(dx, 0, "decay settled");
   total+=dx;
  }
  // 60 deg * 10 px/deg = 600 px total, smoothing only changes timing.
  Check(Math.Abs(total-600)<=1, "smoothing preserves total pixels");
 }

 static void BoundedSpeed() {
  // Swing 100 deg each 20 ms sample, staying inside the valid +-360 range.
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  long t=0;
  int maxAbs=0, sum=0;
  for (int i=0; i<100; i++) {
   t+=20;
   double yaw=(i%2==0)?-50.0:50.0;
   m.Update(yaw, 0, 0, t, true, out dx, out dy);
   EqInt(dy, 0, "bounded dy");
   Check(dx!=0&&(dx>0)==(i%2==0), "bounded alternating sign");
   int a=Math.Abs(dx);
   if (a>maxAbs) maxAbs=a;
   sum+=a;
  }
  Check(maxAbs<=19, "per-step pixel cap");
  Check(sum>=1798&&sum<=1801, "2s total hits 1800 px cap");

  m=Cal(true, 0, 0, 0, 0);
  t=0;
  double longest=0;
  for (int i=0; i<50; i++) {
   t+=20;
   double v=(i%2==0)?-50.0:50.0;
   m.Update(v, v, 0, t, true, out dx, out dy);
   Check(dx!=0&&dy!=0&&(dx>0)==(i%2==0)&&(dy>0)==(i%2==0), "diagonal bounded signs");
   double mag=Math.Sqrt((double)dx*dx+(double)dy*dy);
   if (mag>longest) longest=mag;
  }
  Check(longest<=19.5, "diagonal vector cap");
 }

 static void FastLookCatchUp() {
  // A 90 deg look in one 20 ms sample is capped per step, but the unpaid pixels
  // stay owed so the pointer catches up to the full 900 px afterwards.
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  bool moved=m.Update(-90, 0, 0, 20, true, out dx, out dy);
  Check(moved&&dx>0&&dx<=19, "fast look first step capped");
  EqInt(dy, 0, "fast look dy");
  int sum=dx, maxStep=dx;
  bool reverse=false;
  for (int i=0; i<200; i++) {
   long t=40+i*20;
   moved=m.Update(-90, 0, 0, t, true, out dx, out dy);
   if (dx<0) reverse=true;
   if (dx>maxStep) maxStep=dx;
   sum+=dx;
   EqInt(dy, 0, "fast look catch up dy");
  }
  Check(!reverse, "fast look catch up never reverses");
  Check(maxStep<=19, "fast look catch up stays capped");
  Check(sum>=899&&sum<=901, "fast look catches up to 900 px");
  moved=m.Update(-90, 0, 0, 4040, true, out dx, out dy);
  Check(!moved, "caught up look settles");

  // A 30 deg look spread over four capped samples still reaches 300 px.
  m=Cal(true, 0, 0, 0, 0);
  sum=0;
  for (int i=0; i<4; i++) {
   m.Update(-7.5, 0, 0, 20+i*20, true, out dx, out dy);
   sum+=dx;
  }
  for (int i=0; i<100; i++) {
   m.Update(-30, 0, 0, 100+i*20, true, out dx, out dy);
   sum+=dx;
  }
  Check(sum>=299&&sum<=301, "30 deg fast look catches up to 300 px");

  // Looking there and back nets out after the owed pixels settle.
  m=Cal(true, 0, 0, 0, 0);
  m.Update(-90, 0, 0, 20, true, out dx, out dy);
  sum=dx;
  for (int i=0; i<200; i++) {
   m.Update(0, 0, 0, 40+i*20, true, out dx, out dy);
   sum+=dx;
  }
  Check(sum>=-1&&sum<=1, "fast look there and back nets out");
 }

 static void YawWrap() {
  HeadMouseMotion m=Cal(true, -179.5, 0, 0, 0);
  int dx, dy;
  long t=0;
  int sum=0;
  bool anyNeg=false;
  for (int i=0; i<100; i++) {
   t+=20;
   m.Update(179.5, 0, 0, t, true, out dx, out dy);
   if (dx<0) anyNeg=true;
   sum+=dx;
   EqInt(dy, 0, "wrap right dy");
  }
  Check(sum>=9&&sum<=11, "yaw wrap short right 1 degree");
  Check(!anyNeg, "yaw wrap right only");

  m=Cal(true, 179.5, 0, 0, 0);
  t=0;
  sum=0;
  bool anyPos=false;
  for (int i=0; i<100; i++) {
   t+=20;
   m.Update(-179.5, 0, 0, t, true, out dx, out dy);
   if (dx>0) anyPos=true;
   sum+=dx;
   EqInt(dy, 0, "wrap left dy");
  }
  Check(sum<=-9&&sum>=-11, "yaw wrap short left 1 degree");
  Check(!anyPos, "yaw wrap left only");
 }

 static void InvalidReset() {
  InvalidResets(double.NaN, 0, 0, true, "nan yaw");
  InvalidResets(0, double.NaN, 0, true, "nan pitch");
  InvalidResets(0, 0, double.NaN, true, "nan roll");
  InvalidResets(double.PositiveInfinity, 0, 0, true, "pos inf yaw");
  InvalidResets(0, double.NegativeInfinity, 0, true, "neg inf pitch");
  InvalidResets(0, 0, double.PositiveInfinity, true, "pos inf roll");
  InvalidResets(361, 0, 0, true, "yaw over 360");
  InvalidResets(0, -361, 0, true, "pitch under -360");
  InvalidResets(0, 0, 360.5, true, "roll over 360");
  InvalidResets(350, 0, 11, true, "wpods left over 360");
  InvalidResets(0, 0, -361, false, "non-wpods roll over 360");
 }

 static void InvalidResets(double yaw, double pitch, double roll, bool wpods, string name) {
  HeadMouseMotion m=Cal(wpods, 0, 0, 0, 0);
  int dx, dy;
  m.Update(0, 0, -5, 20, wpods, out dx, out dy);
  bool moved=m.Update(yaw, pitch, roll, 40, wpods, out dx, out dy);
  Check(!moved, name+" flag");
  No(dx, dy, name+" emits nothing");
  moved=m.Update(0, 0, -30, 60, wpods, out dx, out dy);
  Check(!moved, name+" next sample neutral flag");
  No(dx, dy, name+" next sample neutral");
  moved=m.Update(0, 0, -40, 80, wpods, out dx, out dy);
  Check(moved, name+" moves after reset");
  int want=wpods?1:-1;
  Check(dx*want>0, name+" direction after reset");
  EqInt(dy, 0, name+" dy after reset");
 }

 static void StaleBackwardsDuplicate() {
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  m.Update(0, 0, -1, 20, true, out dx, out dy);
  bool moved=m.Update(0, 0, -20, 521, true, out dx, out dy);
  Check(!moved, "stale gap flag");
  No(dx, dy, "stale gap emits nothing");
  moved=m.Update(0, 0, -20, 541, true, out dx, out dy);
  Check(!moved, "same pose after stale neutral");
  No(dx, dy, "same pose after stale");
  moved=m.Update(0, 0, -20.8, 561, true, out dx, out dy);
  Check(moved&&dx>0, "moves relative to stale neutral");

  m=Cal(true, 0, 0, 0, 0);
  moved=m.Update(0, 0, -2, 500, true, out dx, out dy);
  Check(moved&&dx>0, "500ms gap is fresh");

  m=Cal(true, 0, 0, 0, 0);
  moved=m.Update(0, 0, -2, 501, true, out dx, out dy);
  Check(!moved, "501ms gap resets");
  No(dx, dy, "501ms gap neutral");

  m=Cal(true, 0, 0, 0, 1000);
  m.Update(0, 0, -1, 1020, true, out dx, out dy);
  Check(dx>0, "before rewind moves");
  moved=m.Update(0, 0, -20, 900, true, out dx, out dy);
  Check(!moved, "rewind flag");
  No(dx, dy, "rewind emits nothing");
  moved=m.Update(0, 0, -20, 920, true, out dx, out dy);
  Check(!moved, "same pose after rewind neutral");
  moved=m.Update(0, 0, -20.8, 940, true, out dx, out dy);
  Check(moved&&dx>0, "moves relative to rewind neutral");

  m=new HeadMouseMotion();
  moved=m.Update(0, 0, 0, -1000, true, out dx, out dy);
  Check(!moved, "negative calibrate flag");
  No(dx, dy, "negative calibrate");
  moved=m.Update(0, 0, -1, -980, true, out dx, out dy);
  Check(moved&&dx>0, "negative clock moves");

  m=Cal(true, 0, 0, 0, 100);
  moved=m.Update(0, 0, -2, 100, true, out dx, out dy);
  Check(!moved, "duplicate at calibrate ignored");
  No(dx, dy, "duplicate at calibrate");
  moved=m.Update(0, 0, -2, 120, true, out dx, out dy);
  Check(moved&&dx>0, "original neutral kept after duplicate");

  m=Cal(true, 0, 0, 0, 0);
  m.Update(0, 0, -1, 20, true, out dx, out dy);
  moved=m.Update(0, 0, -30, 20, true, out dx, out dy);
  Check(!moved, "duplicate mid-stream ignored");
  No(dx, dy, "duplicate mid-stream");
  moved=m.Update(0, 0, -30, 40, true, out dx, out dy);
  Check(moved&&dx>0, "anchor and clock kept after duplicate");
 }

 static void ResetClears() {
  HeadMouseMotion m=Cal(true, 0, 0, 0, 0);
  int dx, dy;
  m.Update(0, 0, -5, 20, true, out dx, out dy);
  Check(dx>0, "pre reset moves");
  m.Reset();
  bool moved=m.Update(0, 0, -50, 5000, true, out dx, out dy);
  Check(!moved, "reset neutral flag");
  No(dx, dy, "reset neutral output");
  moved=m.Update(0, 0, -50.8, 5020, true, out dx, out dy);
  Check(moved&&dx>0, "moves after reset relative to new neutral");
 }

 static void CalibrationRange() {
  HeadMouseMotion m=new HeadMouseMotion();
  int dx, dy;
  Check(!m.HasCalibration, "starts uncalibrated");
  double rMin, rMax, pMin, pMax;
  Check(!m.GetCalibration(out rMin, out rMax, out pMin, out pMax), "get without calibration is false");
  m.BeginCalibration();
  long t=0;
  for (int i=0; i<100; i++) {
   t+=20;
   double right=30-i*0.6, pitch=-20+i*0.4;
   m.Update(-right, pitch, 0, t, true, out dx, out dy);
  }
  Check(m.EndCalibration(), "full sweep calibrates");
  Check(m.HasCalibration, "has calibration after sweep");
  Check(m.GetCalibration(out rMin, out rMax, out pMin, out pMax), "get calibration after sweep");
  EqDouble(rMin, -29.4, "right min");
  EqDouble(rMax, 30.0, "right max");
  EqDouble(pMin, -20.0, "pitch min");
  EqDouble(pMax, 19.6, "pitch max");
 }

 static void CalibrationFailure() {
  HeadMouseMotion m=new HeadMouseMotion();
  int dx, dy;
  m.BeginCalibration();
  for (int i=0; i<10; i++) m.Update(0, 0, -(i+1), 20+i*20, true, out dx, out dy);
  Check(!m.EndCalibration(), "too few samples fails");
  Check(!m.HasCalibration, "no calibration after too few samples");

  m=new HeadMouseMotion();
  m.BeginCalibration();
  for (int i=0; i<60; i++) m.Update(0, 0, -5, 20+i*20, true, out dx, out dy);
  Check(!m.EndCalibration(), "tiny span fails");
  Check(!m.HasCalibration, "no calibration after tiny span");

  // A failed re-capture keeps the old working range.
  m=new HeadMouseMotion();
  m.SetCalibration(-30, 30, -20, 20);
  m.BeginCalibration();
  for (int i=0; i<5; i++) m.Update(0, 0, -(i+1), 20+i*20, true, out dx, out dy);
  Check(!m.EndCalibration(), "failed recapture fails");
  Check(m.HasCalibration, "old range survives a failed recapture");
  double rMin, rMax, pMin, pMax;
  Check(m.GetCalibration(out rMin, out rMax, out pMin, out pMax), "get after failed recapture");
  EqDouble(rMin, -30, "old right min kept");
  EqDouble(rMax, 30, "old right max kept");
 }

 // Observe feeds the capture window without steering, so calibration can run
 // before Head Mouse is on. The sweep must land, the pointer must not move,
 // and observing outside a capture window must do nothing.
 static void ObserveOnlyCalibration() {
  HeadMouseMotion m=new HeadMouseMotion();
  m.SetScreenSpan(1920,1080);
  Check(!m.EndCalibration(), "no capture without begin");

  byte[] packet=new byte[48];
  for (int i=0; i<60; i++) {
   PutDouble(packet, 24, 5+i*0.7);
   PutDouble(packet, 32, -12+i*0.4);
   PutDouble(packet, 40, 5+i*0.7);
   m.Observe(packet,true);
  }
  Check(!m.EndCalibration(), "observe without begin captures nothing");

  m=new HeadMouseMotion();
  m.BeginCalibration();
  for (int i=0; i<60; i++) {
   PutDouble(packet, 24, 5+i*0.7);
   PutDouble(packet, 32, -12+i*0.4);
   PutDouble(packet, 40, 5+i*0.7);
   m.Observe(packet,true);
  }
  Check(m.EndCalibration(), "observed sweep calibrates");
  Check(m.HasCalibration, "observed sweep has range");
  double rMin, rMax, pMin, pMax;
  Check(m.GetCalibration(out rMin, out rMax, out pMin, out pMax), "observed get");
  Check(rMax-rMin>10&&pMax-pMin>8, "observed spans wide enough");

  // Observed samples never steer: Update was never called, so a fresh neutral
  // is the only output and no pixels leave the motion.
  int dx, dy;
  bool moved=m.Update(0, 0, 0, 20, true, out dx, out dy);
  Check(!moved, "observe never made the first steering sample non-neutral");
  No(dx, dy, "observe emitted no pixels");

  // Invalid packets are ignored mid-capture.
  m=new HeadMouseMotion();
  m.BeginCalibration();
  for (int i=0; i<60; i++) {
   PutDouble(packet, 24, 5+i*0.7);
   PutDouble(packet, 32, -12+i*0.4);
   PutDouble(packet, 40, 5+i*0.7);
   m.Observe(packet,true);
  }
  m.Observe(null,true);
  m.Observe(new byte[47],true);
  Check(m.EndCalibration(), "bad packets did not spoil the observed sweep");

  // Non-WPods: yaw is ignored, roll sweeps the right axis.
  m=new HeadMouseMotion();
  m.BeginCalibration();
  for (int i=0; i<60; i++) {
   PutDouble(packet, 24, 100+i*0.5);
   PutDouble(packet, 32, -12+i*0.4);
   PutDouble(packet, 40, 5+i*0.7);
   m.Observe(packet,false);
  }
  Check(m.EndCalibration(), "non-wpods observed sweep calibrates");
  Check(m.GetCalibration(out rMin, out rMax, out pMin, out pMax), "non-wpods observed get");
  EqDouble(rMin, 5.0, "non-wpods observed right min");
  EqDouble(rMax, 5+59*0.7, "non-wpods observed right max");
 }

 static void CalibrationValidation() {
  HeadMouseMotion m=new HeadMouseMotion();
  m.SetCalibration(-30, 30, -20, 20);
  Check(m.HasCalibration, "set calibration applies");
  double rMin, rMax, pMin, pMax;
  m.SetCalibration(30, -30, -20, 20);
  m.GetCalibration(out rMin, out rMax, out pMin, out pMax);
  EqDouble(rMin, -30, "inverted range ignored");
  m.SetCalibration(double.NaN, 30, -20, 20);
  m.GetCalibration(out rMin, out rMax, out pMin, out pMax);
  EqDouble(rMin, -30, "nan range ignored");
  m.SetCalibration(0, 4, -20, 20);
  m.GetCalibration(out rMin, out rMax, out pMin, out pMax);
  EqDouble(rMin, -30, "short span ignored");
  m.SetCalibration(-200, 200, -20, 20);
  m.GetCalibration(out rMin, out rMax, out pMin, out pMax);
  EqDouble(rMin, -30, "oversized span ignored");
  m.SetCalibration(-30, 30, 20, -20);
  m.GetCalibration(out rMin, out rMax, out pMin, out pMax);
  EqDouble(pMin, -20, "inverted pitch range ignored");
 }

 // Calibrated range -30..30 right, -20..20 pitch; screen 660x440 makes both
 // base rates exactly 10 px/deg. Edge boost is 1.0, so edges run at 2x.
 static void CalibratedSteering() {
  int dx, dy;
  HeadMouseMotion m=Calib();
  m.Update(0, 0, 0, 0, true, out dx, out dy);
  int center=Sum(m, -1, 0, 0, 20, 200);
  Check(center>=9&&center<=11, "center 1 degree is about 10 px");
  Check(center>0, "center direction right");

  HeadMouseMotion e=Calib();
  e.Update(0, 0, -28, 0, true, out dx, out dy);
  int edge=Sum(e, 0, 0, -29, 20, 200);
  Check(edge>=17&&edge<=19, "edge 1 degree is about 17.7 px");
  Check(edge>center*1.7, "edge boost is clearly higher than center");

  HeadMouseMotion c=Calib();
  c.Update(0, 0, -32, 0, true, out dx, out dy);
  int beyond=Sum(c, 0, 0, -33, 20, 200);
  Check(beyond>=19&&beyond<=21, "beyond the range clamps to the edge gain");

  HeadMouseMotion s=Calib();
  s.Update(0, 0, 0, 0, true, out dx, out dy);
  s.Update(-5, 0, 0, 20, true, out dx, out dy);
  Check(dx>0&&dy==0, "calibrated right sign");
  s=Calib();
  s.Update(0, 0, 0, 0, true, out dx, out dy);
  s.Update(0, 5, 0, 20, true, out dx, out dy);
  Check(dy<0&&dx==0, "calibrated up sign");

  HeadMouseMotion p=Calib();
  p.Update(0, -16, 0, 0, true, out dx, out dy);
  int pitchEdge=Sum(p, 0, -17, 0, 20, 200);
  Check(pitchEdge>=15&&pitchEdge<=17, "pitch edge boost applies");
  Check(pitchEdge>0, "pitch edge direction down");

  HeadMouseMotion d=new HeadMouseMotion();
  d.SetCalibration(-30, 30, -20, 20);
  d.SetScreenSpan(0, 0);
  d.SetScreenSpan(-1, 1080);
  d.Update(0, 0, 0, 0, true, out dx, out dy);
  int fallback=Sum(d, -1, 0, 0, 20, 200);
  Check(fallback>=28&&fallback<=31, "default screen span stands in");
 }

 static void CalibrationSurvives() {
  int dx, dy;
  HeadMouseMotion m=Calib();
  Check(m.HasCalibration, "calibrated before reset");
  m.Update(0, 0, -5, 20, true, out dx, out dy);
  m.Reset();
  Check(m.HasCalibration, "range survives reset");
  m.Update(0, 0, 0, 5000, true, out dx, out dy);
  int after=Sum(m, -1, 0, 0, 5020, 200);
  Check(after>=9&&after<=11, "calibrated steering after reset");

  m=Calib();
  m.Update(0, 0, 0, 20, true, out dx, out dy);
  m.Update(0, 0, 0, 521, true, out dx, out dy);
  Check(m.HasCalibration, "range survives a stale gap");
  int staleAfter=Sum(m, -1, 0, 0, 541, 200);
  Check(staleAfter>=9&&staleAfter<=11, "calibrated steering after stale");

  m=Calib();
  m.BeginCalibration();
  Check(m.HasCalibration, "range kept during capture");
  long t=0;
  for (int i=0; i<100; i++) {
   t+=20;
   double right=-20+i*0.4, pitch=10-i*0.2;
   m.Update(-right, pitch, 0, t, true, out dx, out dy);
  }
  Check(m.EndCalibration(), "recapture succeeds");
  double rMin, rMax, pMin, pMax;
  Check(m.GetCalibration(out rMin, out rMax, out pMin, out pMax), "get after recapture");
  EqDouble(rMin, -20.0, "recaptured right min");
  EqDouble(rMax, 19.6, "recaptured right max");
 }

 static HeadMouseMotion Calib() {
  HeadMouseMotion m=new HeadMouseMotion();
  m.SetCalibration(-30, 30, -20, 20);
  m.SetScreenSpan(660, 440);
  return m;
 }

 static int Sum(HeadMouseMotion m, double yaw, double pitch, double roll, long t, int samples) {
  int dx, dy, sum=0;
  for (int i=0; i<samples; i++) {
   m.Update(yaw, pitch, roll, t+i*20, true, out dx, out dy);
   sum+=dx+dy;
  }
  return sum;
 }

 static HeadMouseMotion Cal(bool wpods, double yaw, double pitch, double roll, long t) {
  HeadMouseMotion m=new HeadMouseMotion();
  int dx, dy;
  m.Update(yaw, pitch, roll, t, wpods, out dx, out dy);
  return m;
 }

 static void PutDouble(byte[] packet, int offset, double value) {
  byte[] bytes=BitConverter.GetBytes(value);
  Array.Copy(bytes, 0, packet, offset, 8);
 }

 static void No(int dx, int dy, string name) {
  EqInt(dx, 0, name+" dx");
  EqInt(dy, 0, name+" dy");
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
