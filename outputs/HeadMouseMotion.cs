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
//
// Calibration. BeginCalibration() opens a capture window: every valid sample's
// wrapped right axis and raw pitch feed running min/max while steering keeps
// working unchanged. EndCalibration() closes the window and, when the capture
// has enough travel (MinCalSamples samples, spans of at least MinRightSpanDeg
// and MinPitchSpanDeg), stores that range as the calibrated head frame. A
// failed capture changes nothing: any previously stored range stays.
// With a stored range, steering is calibrated: the per-axis base rate is
// PixelsPerDegX = screenWidth / (rightSpan + 2*pad) and the same for pitch with
// the screen height, where pad = PaddingFrac * span. The screen span comes from
// SetScreenSpan; until set, DefaultScreenW x DefaultScreenH stands in. The
// current head position inside the range then boosts the rate near the edges:
//   gain(n) = 1 + EdgeBoost * (2*n - 1)^2,  n = norm(angle) clamped to [0,1].
// So the center of the range steers at the base rate and both edges steer at
// 1 + EdgeBoost times it, which makes full-screen travel reachable. The gain is
// applied when offset pixels accrue, using the current wrapped right axis (or
// raw pitch). Dead zone, lag, speed cap and owed clamps are unchanged. Angles
// beyond the stored range clamp to the edge gain. SetCalibration restores a
// persisted range (values validated: finite, each span within [5, 360] deg);
// GetCalibration copies it back. Reset and every internal reset keep the stored
// range, the screen span and the capture window; only BeginCalibration starts a
// fresh capture and only a successful EndCalibration replaces the range.
//
// Observe feeds the capture window without steering. It exists so the app can
// calibrate before Head Mouse is on: while the mode is off, samples are observed
// only, the pointer never moves, and a successful capture is stored for the
// next enable. Invalid packets are ignored.
class HeadMouseMotion {
 public const double DeadZoneDeg=0.5, PixelsPerDeg=10, SmoothMs=45, MaxPixelsPerSec=900, MaxOwedPx=1800;
 public const long StaleMs=500;
 public const double EdgeBoost=1.0, PaddingFrac=0.05;
 public const int MinCalSamples=40;
 public const double MinRightSpanDeg=10, MinPitchSpanDeg=8;
 public const int DefaultScreenW=1920, DefaultScreenH=1080;

 double anchorRight, anchorUp, owedX, owedY, carryX, carryY;
 long lastMs;
 bool calibrated;
 bool capturing, hasRange;
 double calMinRight, calMaxRight, calMinPitch, calMaxPitch;
 double rangeMinRight, rangeMaxRight, rangeMinPitch, rangeMaxPitch;
 long calSamples;
 int screenW, screenH;

 public bool HasCalibration { get { return hasRange; } }

 public void Reset() {
  anchorRight=anchorUp=owedX=owedY=carryX=carryY=0;
  lastMs=0;
  calibrated=false;
 }

 public void BeginCalibration() {
  capturing=true;
  calSamples=0;
  calMinRight=calMaxRight=calMinPitch=calMaxPitch=double.NaN;
 }

 public bool EndCalibration() {
  capturing=false;
  if (calSamples<MinCalSamples) return false;
  double spanRight=calMaxRight-calMinRight, spanPitch=calMaxPitch-calMinPitch;
  if (spanRight<MinRightSpanDeg||spanPitch<MinPitchSpanDeg) return false;
  rangeMinRight=calMinRight; rangeMaxRight=calMaxRight;
  rangeMinPitch=calMinPitch; rangeMaxPitch=calMaxPitch;
  hasRange=true;
  return true;
 }

 public bool GetCalibration(out double rightMin, out double rightMax, out double pitchMin, out double pitchMax) {
  rightMin=rightMax=pitchMin=pitchMax=0;
  if (!hasRange) return false;
  rightMin=rangeMinRight; rightMax=rangeMaxRight;
  pitchMin=rangeMinPitch; pitchMax=rangeMaxPitch;
  return true;
 }

 public void SetCalibration(double rightMin, double rightMax, double pitchMin, double pitchMax) {
  if (Bad(rightMin)||Bad(rightMax)||Bad(pitchMin)||Bad(pitchMax)) return;
  double spanRight=rightMax-rightMin, spanPitch=pitchMax-pitchMin;
  if (spanRight<5||spanRight>360||spanPitch<5||spanPitch>360) return;
  rangeMinRight=rightMin; rangeMaxRight=rightMax;
  rangeMinPitch=pitchMin; rangeMaxPitch=pitchMax;
  hasRange=true;
 }

 public void SetScreenSpan(int widthPx, int heightPx) {
  if (widthPx<=0||heightPx<=0) return;
  screenW=widthPx; screenH=heightPx;
 }

 public bool Update(double yawDeg, double pitchDeg, double rollDeg, long nowMs, bool wpods, out int dx, out int dy) {
  dx=dy=0;
  if (Bad(yawDeg)||Bad(pitchDeg)||Bad(rollDeg)) { Reset(); return false; }
  double left=wpods?yawDeg+rollDeg:-rollDeg;
  if (Bad(left)) { Reset(); return false; }
  double right=-left, up=pitchDeg;

  if (capturing) Track(Wrap180(right), up);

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
  if (Math.Abs(offRight)>DeadZoneDeg) { anchorRight+=offRight; owedX+=offRight*PixelsRight(right); }
  if (Math.Abs(offUp)>DeadZoneDeg) { anchorUp+=offUp; owedY-=offUp*PixelsPitch(up); }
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

 // Calibration-only feed. While a capture window is open this adds the sample to
 // the running min/max and emits no pointer motion, so calibration can run with
 // Head Mouse off. Outside a capture window it does nothing.
 public void Observe(byte[] packet, bool wpods) {
  if (!capturing) return;
  if (packet==null||packet.Length!=48) return;
  double yaw=BitConverter.ToDouble(packet,24), pitch=BitConverter.ToDouble(packet,32), roll=BitConverter.ToDouble(packet,40);
  if (Bad(yaw)||Bad(pitch)||Bad(roll)) return;
  double left=wpods?yaw+roll:-roll;
  if (Bad(left)) return;
  Track(Wrap180(-left),pitch);
 }

 double PixelsRight(double right) {
  if (!hasRange) return PixelsPerDeg;
  double span=rangeMaxRight-rangeMinRight, denom=span*(1+2*PaddingFrac);
  double width=screenW>0?screenW:DefaultScreenW;
  return width/denom*Gain(Norm(Wrap180(right),rangeMinRight,rangeMaxRight));
 }

 double PixelsPitch(double pitch) {
  if (!hasRange) return PixelsPerDeg;
  double span=rangeMaxPitch-rangeMinPitch, denom=span*(1+2*PaddingFrac);
  double height=screenH>0?screenH:DefaultScreenH;
  return height/denom*Gain(Norm(pitch,rangeMinPitch,rangeMaxPitch));
 }

 static double Norm(double v, double min, double max) {
  double span=max-min, pad=PaddingFrac*span;
  double n=(v-(min-pad))/(span+2*pad);
  if (n<0) return 0;
  if (n>1) return 1;
  return n;
 }

 static double Gain(double n) {
  double t=2*n-1;
  return 1+EdgeBoost*t*t;
 }

 void Track(double right, double pitch) {
  if (calSamples==0) {
   calMinRight=calMaxRight=right;
   calMinPitch=calMaxPitch=pitch;
  } else {
   if (right<calMinRight) calMinRight=right;
   else if (right>calMaxRight) calMaxRight=right;
   if (pitch<calMinPitch) calMinPitch=pitch;
   else if (pitch>calMaxPitch) calMaxPitch=pitch;
  }
  calSamples++;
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
