using System;

// One left click from a deliberate chin-down nod while Head Mouse is on.
// Pure detector: no cursor motion and no OS input. Feed it the same tracker
// sample as HeadMouseMotion, and only while the pointer is active.
//
// Sign and units. Yaw, pitch and roll are raw tracker degrees (packet offsets 24,
// 32, 40). On live WPods hardware pitch rises when the chin lifts (positive is
// up), so a chin-down nod is a drop in pitch (negative change), the same live
// sign HeadMouseMotion uses. Do not pass a negated pitch. Time is milliseconds on
// one clock. A gap over StaleMs (500, same as HeadMouseMotion) or a backwards
// stamp resets. That sample becomes the new neutral. Cancel is set when a
// candidate was open.
// Horizontal aim uses HeadMouseMotion's right axis, in degrees:
//   right = -(wpods ? yaw + roll : -roll)
// Positive right is pointer-right. With wpods false, yaw alone is not horizontal.
// Roll is part of that axis. Pitch is not wrapped; the right axis wraps at +-180.
//
// Update returns LeftClick (0) once, or None (-1). Then read the edges:
//   Started   this sample began a candidate. Freeze the screen point now.
//   Candidate / Freeze   true from Started through the LeftClick sample.
//   Cancel    the candidate died. Do not click.
// AnchorPitchDeg is the aim pitch (raw tracker pitch; it drops during chin-down). AnchorYawDeg and
// AnchorRollDeg are the raw aim sample. AnchorRightDeg is the aim on the
// pointer-right axis. HasAnchor stays set until Reset, Disarm, or a bad sample.
//
// Freeze and rebase. Run Update before HeadMouseMotion.Update.
//   if Cancel, or Freeze just fell: motion.Reset().
//   if Freeze: do not apply pointer deltas. On LeftClick, one left click
//     at the screen point captured on Started.
//   else: motion.Update with this sample.
// HeadMouseMotion.Reset() on the way out makes the next pose neutral, so the nod is not a
// cursor jump. The screen point stays where it was when the nod began.
// Disarm() when the pointer turns off. It cancels a live freeze and ignores
// later samples until Arm(). Reset() clears the same way but stays armed
// (recenter while Head Mouse is still on). Default is armed.
//
// What is not a click. Slow and medium pitch (ordinary aiming) follows or
// waits and never starts. A fast look that does not come back cancels when
// WindowMs runs out. A shake is a horizontal excursion past HorizontalRejectDeg.
// A dip that never reaches DepthDeg, a one-frame spike, a second dip before
// the return has been still for DebounceMs, and any nod inside CooldownMs
// or SettleMs do not click. Non-finite values and angles over 360 reset.
class HeadMouseNod {
 public const int None=-1, LeftClick=0;
 public const double CandidateDeg=3, DepthDeg=14, ReturnDeg=4;
 public const double HorizontalQuietDeg=12, HorizontalRejectDeg=18, BounceDeg=6;
 public const double MinDownDegPerSec=50, SlewDegPerSec=32;
 public const long DebounceMs=80, CooldownMs=450, WindowMs=520, MinStrokeMs=80, SettleMs=200, StaleMs=500;

 const int Idle=0, Holding=1, Cooling=2, Settling=3;

 bool armed=true, calibrated, seenWpods;
 int phase;
 double neutralPitch, neutralRight, prevPitch, prevRight, peak;
 double seenYaw, seenRoll;
 long lastMs, startMs, markMs, debounceAt=-1;

 public bool Started { get; private set; }
 public bool Freeze { get; private set; }
 public bool Candidate { get; private set; }
 public bool Cancel { get; private set; }
 public bool Armed { get { return armed; } }
 public bool HasAnchor { get; private set; }
 public double AnchorPitchDeg { get; private set; }
 public double AnchorYawDeg { get; private set; }
 public double AnchorRollDeg { get; private set; }
 public double AnchorRightDeg { get; private set; }

 public bool Reset() {
  bool cancel=phase==Holding;
  bool stay=armed;
  Wipe();
  armed=stay;
  Cancel=cancel;
  return cancel;
 }

 public bool Disarm() {
  bool cancel=phase==Holding;
  Wipe();
  Cancel=cancel;
  return cancel;
 }

 public void Arm() {
  if (armed) return;
  Wipe();
  armed=true;
 }

 public int PushPacket(byte[] packet, long nowMs, bool wpods) {
  if (packet==null||packet.Length!=48) return Fail();
  return Update(BitConverter.ToDouble(packet,24),BitConverter.ToDouble(packet,32),BitConverter.ToDouble(packet,40),nowMs,wpods);
 }

 public int Update(double yawDeg, double pitchDeg, double rollDeg, long nowMs, bool wpods) {
  if (!armed) { Started=false; Cancel=false; return None; }
  double right;
  if (!Pose(yawDeg,pitchDeg,rollDeg,wpods,out right)) return Fail();
  if (!calibrated) {
   Started=false; Cancel=false;
   Adopt(nowMs,yawDeg,pitchDeg,rollDeg,wpods,right);
   return None;
  }
  if (nowMs==lastMs) { Started=false; Cancel=false; return None; }
  if (nowMs<lastMs||nowMs-lastMs>StaleMs||wpods!=seenWpods) {
   bool cancel=phase==Holding;
   Adopt(nowMs,yawDeg,pitchDeg,rollDeg,wpods,right);
   Cancel=cancel;
   return None;
  }

  Started=false;
  Cancel=false;
  long age=nowMs-lastMs;
  double seconds=age/1000.0;
  double pitchRate=(pitchDeg-prevPitch)/seconds;
  double rightRate=Wrap(right-prevRight)/seconds;

  if (phase==Cooling||phase==Settling) {
   long hold=phase==Cooling?CooldownMs:SettleMs;
   if (nowMs-markMs<hold) {
    Remember(nowMs,pitchDeg,right);
    Freeze=false; Candidate=false;
    return None;
   }
   Adopt(nowMs,yawDeg,pitchDeg,rollDeg,wpods,right);
   return None;
  }

  if (phase==Idle) {
   double down=neutralPitch-pitchDeg;
   double side=Math.Abs(Wrap(right-neutralRight));
   bool slow=Math.Abs(pitchRate)<=SlewDegPerSec&&Math.Abs(rightRate)<=SlewDegPerSec;
   if (down>=CandidateDeg&&pitchRate<=-MinDownDegPerSec&&side<=HorizontalQuietDeg) {
    AnchorPitchDeg=neutralPitch;
    AnchorYawDeg=seenYaw;
    AnchorRollDeg=seenRoll;
    AnchorRightDeg=neutralRight;
    HasAnchor=true;
    peak=down;
    startMs=nowMs;
    debounceAt=-1;
    phase=Holding;
    Started=true;
    Freeze=true;
    Candidate=true;
    Remember(nowMs,pitchDeg,right);
    return None;
   }
   if (slow) {
    neutralPitch=pitchDeg;
    neutralRight=right;
    seenYaw=yawDeg; seenRoll=rollDeg; seenWpods=wpods;
   }
   Remember(nowMs,pitchDeg,right);
   Freeze=false; Candidate=false;
   return None;
  }

  double dropped=AnchorPitchDeg-pitchDeg;
  if (dropped>peak) peak=dropped;
  if (Math.Abs(Wrap(right-AnchorRightDeg))>HorizontalRejectDeg) return CancelHold(nowMs,pitchDeg,right);
  bool back=Math.Abs(pitchDeg-AnchorPitchDeg)<=ReturnDeg;
  long held=nowMs-startMs;
  if (back&&held<MinStrokeMs) return CancelHold(nowMs,pitchDeg,right);
  if (back&&peak<DepthDeg) return CancelHold(nowMs,pitchDeg,right);
  if (back) {
   if (debounceAt<0) debounceAt=nowMs;
   else if (nowMs-debounceAt>=DebounceMs) {
    phase=Cooling;
    markMs=nowMs;
    Remember(nowMs,pitchDeg,right);
    Freeze=true;
    Candidate=true;
    return LeftClick;
   }
  } else {
   if (debounceAt>=0&&AnchorPitchDeg-pitchDeg>=BounceDeg) return CancelHold(nowMs,pitchDeg,right);
   if (debounceAt>=0) debounceAt=-1;
   if (held>WindowMs) return CancelHold(nowMs,pitchDeg,right);
  }
  Remember(nowMs,pitchDeg,right);
  Freeze=true;
  Candidate=true;
  return None;
 }

 int Fail() {
  bool cancel=phase==Holding;
  bool stay=armed;
  Wipe();
  armed=stay;
  Cancel=cancel;
  Started=false;
  return None;
 }

 int CancelHold(long nowMs, double pitchDeg, double right) {
  phase=Settling;
  markMs=nowMs;
  debounceAt=-1;
  Remember(nowMs,pitchDeg,right);
  Freeze=false;
  Candidate=false;
  Cancel=true;
  return None;
 }

 void Adopt(long nowMs, double yawDeg, double pitchDeg, double rollDeg, bool wpods, double right) {
  neutralPitch=pitchDeg;
  neutralRight=right;
  seenYaw=yawDeg; seenRoll=rollDeg; seenWpods=wpods;
  phase=Idle;
  peak=0;
  debounceAt=-1;
  Remember(nowMs,pitchDeg,right);
  calibrated=true;
  Freeze=false;
  Candidate=false;
  Started=false;
  Cancel=false;
 }

 void Remember(long nowMs, double pitchDeg, double right) {
  prevPitch=pitchDeg;
  prevRight=right;
  lastMs=nowMs;
 }

 void Wipe() {
  armed=false;
  calibrated=false;
  phase=Idle;
  peak=0;
  debounceAt=-1;
  neutralPitch=neutralRight=prevPitch=prevRight=0;
  seenYaw=seenRoll=0;
  lastMs=startMs=markMs=0;
  Started=Freeze=Candidate=Cancel=false;
  HasAnchor=false;
  AnchorPitchDeg=AnchorYawDeg=AnchorRollDeg=AnchorRightDeg=0;
 }

 static bool Pose(double yaw, double pitch, double roll, bool wpods, out double right) {
  right=0;
  if (Bad(yaw)||Bad(pitch)||Bad(roll)) return false;
  double left=wpods?yaw+roll:-roll;
  if (Bad(left)) return false;
  right=-left;
  return true;
 }

 static bool Bad(double v) { return double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>360; }

 static double Wrap(double deg) {
  deg=deg%360.0;
  if (deg<=-180.0) deg+=360.0;
  else if (deg>180.0) deg-=360.0;
  return deg;
 }
}
