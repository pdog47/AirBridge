using System;

// Head mouse. Turns tracker angles into relative Windows pointer motion in pixels.
// Inputs are raw tracker degrees (packet offsets 24, 32, 40): yaw, pitch, roll.
// WPods left is yaw+roll, other sources -roll; positive is left. Right is -left.
// On live WPods hardware pitch rises when the chin lifts (positive is up), so
// pointer up (-dy) follows rising pitch and pointer down (+dy) follows a drop.
// Output is whole pixels: +dx right, +dy down (Windows relative mouse input).
// The first finite sample after Reset is neutral and emits nothing. Offsets from
// the last accepted pose inside DeadZoneDeg are held for jitter suppression; once
// an axis passes it, the whole offset is owed to the pointer. Yaw wraps at +-180
// deg; pitch does not wrap. Owed pixels are paid out with a first-order lag
// (SmoothMs) at a pixel speed capped at MaxPixelsPerSec. When the cap clips a
// fast look, the unpaid pixels stay owed (clamped to MaxOwedPx per axis) so the
// pointer catches up after the head stops. Fractional pixels carry over.
// Non-finite samples, angles over 360 deg, a gap over StaleMs, or time moving
// backward call Reset; the sample that showed a gap or rewind becomes the new
// neutral. Duplicate timestamps emit nothing and change nothing. Update returns
// true when dx or dy is non-zero. No OS calls.
class HeadMouseMotion {
 public const double DeadZoneDeg=0.5, PixelsPerDeg=10, SmoothMs=45, MaxPixelsPerSec=900, MaxOwedPx=1800;
 public const long StaleMs=500;

 double anchorRight, anchorUp, owedX, owedY, carryX, carryY;
 long lastMs;
 bool calibrated;

 public void Reset() {
  anchorRight=anchorUp=owedX=owedY=carryX=carryY=0;
  lastMs=0;
  calibrated=false;
 }

 public bool Update(double yawDeg, double pitchDeg, double rollDeg, long nowMs, bool wpods, out int dx, out int dy) {
  dx=dy=0;
  if (Bad(yawDeg)||Bad(pitchDeg)||Bad(rollDeg)) { Reset(); return false; }
  double left=wpods?yawDeg+rollDeg:-rollDeg;
  if (Bad(left)) { Reset(); return false; }
  double right=-left, up=pitchDeg;

  if (!calibrated) {
   Calibrate(right, up, nowMs);
   return false;
  }
  if (nowMs<lastMs||nowMs-lastMs>StaleMs) {
   Reset();
   Calibrate(right, up, nowMs);
   return false;
  }
  if (nowMs==lastMs) return false;
  long elapsed=nowMs-lastMs;
  lastMs=nowMs;

  double offRight=Wrap180(right-anchorRight);
  double offUp=up-anchorUp;
  if (Math.Abs(offRight)>DeadZoneDeg) { anchorRight+=offRight; owedX+=offRight*PixelsPerDeg; }
  if (Math.Abs(offUp)>DeadZoneDeg) { anchorUp+=offUp; owedY-=offUp*PixelsPerDeg; }
  if (owedX>MaxOwedPx) owedX=MaxOwedPx;
  else if (owedX<-MaxOwedPx) owedX=-MaxOwedPx;
  if (owedY>MaxOwedPx) owedY=MaxOwedPx;
  else if (owedY<-MaxOwedPx) owedY=-MaxOwedPx;

  double seconds=elapsed/1000.0;
  double alpha=1.0-Math.Exp(-elapsed/SmoothMs);
  double payX=owedX*alpha, payY=owedY*alpha;
  double speed=Math.Sqrt(payX*payX+payY*payY)/seconds;
  if (speed>MaxPixelsPerSec) {
   double scale=MaxPixelsPerSec/speed;
   payX*=scale; payY*=scale;
  }
  owedX-=payX; owedY-=payY;
  carryX+=payX; carryY+=payY;
  dx=Take(ref carryX);
  dy=Take(ref carryY);
  return dx!=0||dy!=0;
 }

 public bool PushPacket(byte[] packet, long nowMs, bool wpods, out int dx, out int dy) {
  dx=dy=0;
  if (packet==null||packet.Length!=48) { Reset(); return false; }
  return Update(BitConverter.ToDouble(packet,24),BitConverter.ToDouble(packet,32),BitConverter.ToDouble(packet,40),nowMs,wpods,out dx,out dy);
 }

 void Calibrate(double right, double up, long nowMs) {
  anchorRight=right; anchorUp=up;
  owedX=owedY=carryX=carryY=0;
  lastMs=nowMs;
  calibrated=true;
 }

 static bool Bad(double v) { return double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>360; }

 static double Wrap180(double deg) {
  deg=deg%360.0;
  if (deg<=-180.0) deg+=360.0;
  else if (deg>180.0) deg-=360.0;
  return deg;
 }

 // Whole pixels, halves away from zero; keeps the remainder.
 static int Take(ref double carry) {
  double v=carry;
  int whole=v>=0?(int)Math.Floor(v+0.5):-(int)Math.Floor(-v+0.5);
  carry=v-whole;
  return whole;
 }
}
