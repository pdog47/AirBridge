using System;

// Head mouse. Turns tracker angles into Windows pointer motion in pixels.
// Inputs are raw tracker degrees (packet offsets 24, 32, 40): yaw, pitch, roll.
// The Pro 3 turn axis is yaw-roll. Tilt still uses yaw+roll for clicks.
// Camera trackers keep roll near zero and use yaw for left/right; the app
// copies yaw into the roll slot before decoding, so roll-mode decode
// (left = -roll = -yaw, right = yaw) makes camera yaw steer left/right.
// OpenTrack's webcam reports right turns as positive yaw; a tracker with the
// opposite convention is flipped in OpenTrack's Mapping window instead.
// On live WPods hardware pitch rises when the chin lifts (positive is up), so
// pointer up (-dy) follows rising pitch and pointer down (+dy) follows a drop.
// Output is whole pixels: +dx right, +dy down (Windows relative mouse input).
// No OS calls.
//
// Calibration. BeginCalibration() opens a capture window: every valid sample's
// wrapped right axis and raw pitch feed running min/max while steering keeps
// working unchanged. EndCalibration() closes the window and, when the capture
// has enough travel (MinCalSamples samples, spans of at least MinRightSpanDeg
// and MinPitchSpanDeg), stores that range as the calibrated head frame. A
// failed capture changes nothing: any previously stored range stays.
//
// With a stored range and a screen span, steering is absolute: the calibrated
// head frame maps onto the screen, so looking at a screen position puts the
// pointer there. The central rangeScale share of the frame maps onto the
// screen (see SetRangeScale), so a smaller scale puts the whole screen on
// less neck travel. norm(angle) is the position inside the range clamped to
// [0,1]; the target is screenLeft + norm * (screenWidth - 1), and the same for pitch
// against the height (rising pitch = up). The pointer chases the target with a
// first-order lag (PosSmoothMs) so it glides instead of jumping, capped at
// a screen-scaled speed so a fresh enable cannot fling it across the screen, and
// the target holds while it moves less than PosDeadZonePx, which keeps resting
// jitter off the pointer. The lag is on position, not movement, so when the
// head stops the pointer stops: there is no tail and no flying. Seed(x,y) pins
// the lag to the pointer's current spot (the controller calls it on every
// sample; it only applies while unseeded), and the first sample after seeding
// is neutral, so enabling, releasing the Space clutch and stale gaps never
// jump the pointer. Rebase(x,y) re-pins mid-stream, used when something else
// moved the pointer physically. Angles beyond the stored range clamp to the
// screen edge. SetCalibration restores a persisted range (values validated:
// finite, each span within [5, 360] deg); GetCalibration copies it back.
//
// Without a stored range, or without a screen span, steering is relative:
// the first finite sample after Reset is neutral and emits nothing. Offsets
// from the last accepted pose inside DeadZoneDeg are held for jitter
// suppression; once an axis passes it, the whole offset is owed to the
// pointer. Yaw wraps at +-180 deg; pitch does not wrap. Owed pixels are paid
// out with a first-order lag (SmoothMs) at a pixel speed capped at
// MaxPixelsPerSec. When the cap clips a fast look, the unpaid pixels stay
// owed (clamped to MaxOwedPx per axis) so the pointer catches up after the
// head stops. Fractional pixels carry over.
//
// Non-finite samples, angles over 360 deg, a gap over StaleMs, or time moving
// backward call Reset; the sample that showed a gap or rewind becomes the new
// neutral. Duplicate timestamps emit nothing and change nothing. Update returns
// true when dx or dy is non-zero. Reset and every internal reset keep the
// stored range, the screen span and the capture window; only BeginCalibration
// starts a fresh capture and only a successful EndCalibration replaces the
// range.
//
// Observe feeds the capture window without steering. It exists so the app can
// calibrate before Head Mouse is on: while the mode is off, samples are observed
// only, the pointer never moves, and a successful capture is stored for the
// next enable. Invalid packets are ignored.
class HeadMouseMotion {
 public const double DeadZoneDeg=0.5, PixelsPerDeg=10, SmoothMs=45, MaxPixelsPerSec=900, MaxOwedPx=1800;
 public bool UseTurnAxis;
 double Left(double yaw,double roll,bool wpods) {
  return wpods ? (UseTurnAxis ? yaw-roll : yaw+roll) : -roll;
 }
 public const long StaleMs=500;
 public const double PosSmoothMs=20, PosDeadZonePx=4, MinSpeedLimit=3500, SpansPerSecond=4;
 public const int MinCalSamples=40;
 public const double MinRightSpanDeg=10, MinPitchSpanDeg=8;

 double anchorRight, anchorUp, owedX, owedY, carryX, carryY;
 long lastMs;
 bool calibrated;
 bool capturing, hasRange;
 double calMinRight, calMaxRight, calMinPitch, calMaxPitch;
 double rangeMinRight, rangeMaxRight, rangeMinPitch, rangeMaxPitch;
 double rangeScale=1.0;
 long calSamples;
 int screenW, screenH, screenLeft, screenTop;
 bool seeded, absNeutral;
 double posX, posY, targetX, targetY;
 int roundX, roundY;
 double[] guide;
 public bool Precision;
 // Handheld targets use the same filter and stale-sample rules as head aiming.
 AirMouseMap air;
 readonly AirMouseFilter airFilter=new AirMouseFilter();
 public void SetAirMouse(AirMouseMap map){
  air=map;hasRange=true;Reset();
  var b=map.Screen;
  SetScreenSpan(b.Left,b.Top,b.Width,b.Height);
 }
 public int AbsoluteX {get{return roundX;}}
 public int AbsoluteY {get{return roundY;}}
 public bool Absolute {get{return hasRange&&seeded&&screenW>0&&screenH>0;}}
 // Center turn, center pitch, left, right, top, bottom, primary center X/Y.
 public bool SetGuide(double[] g) {
  if(g==null||(g.Length!=8&&g.Length!=20))return false;
  for(int i=8;i<g.Length;i+=6){
   for(int k=i;k<i+6;k++)if(double.IsNaN(g[k])||double.IsInfinity(g[k]))return false;
   if(!Straddles(g[i],g[i+1],g[i+2])||g[i+3]>=g[i+4])return false;
  }
  for(int i=0;i<8;i++)if(double.IsNaN(g[i])||double.IsInfinity(g[i])||(i<6&&Bad(g[i])))return false;
  if(!Straddles(g[0],g[2],g[3])||!Straddles(g[1],g[4],g[5]))return false;
  if(g[6]<screenLeft||g[6]>=screenLeft+screenW||g[7]<screenTop||g[7]>=screenTop+screenH)return false;
  guide=(double[])g.Clone();hasRange=true;Reset();return true;
 }
 static bool Straddles(double c,double a,double b) {
  return (a-c)*(b-c)<0&&Math.Min(Math.Abs(a-c),Math.Abs(b-c))>=2;
 }
 double MapAxis(double v,double c,double a,double b,double lo,double mid,double hi) {
  double d=(v-c)/rangeScale;
  return d*(a-c)>0 ? mid+(lo-mid)*Math.Min(1,d/(a-c)) : mid+(hi-mid)*Math.Min(1,d/(b-c));
 }

 public bool HasCalibration { get { return hasRange; } }

 public void Reset() {
  airFilter.Reset();
  anchorRight=anchorUp=owedX=owedY=carryX=carryY=0;
  lastMs=0;
  calibrated=false;
  seeded=false;
  absNeutral=false;
  posX=posY=targetX=targetY=0;
  roundX=roundY=0;
 }

 // Absolute mode: pin the position lag to the pointer's current spot. Only
 // applies while unseeded; relative mode ignores the position state entirely.
 // The first Update after seeding is neutral so the pointer never jumps.
 public void Seed(int x, int y) {
  if (seeded) return;
  if(air!=null)airFilter.Seed(x,y);
  posX=targetX=x; posY=targetY=y;
  roundX=x; roundY=y;
  seeded=true;
  absNeutral=true;
 }

 // Absolute mode: re-pin mid-stream after something else moved the pointer.
 public void Rebase(int x, int y) {
  if(air!=null)airFilter.Seed(x,y);
  posX=targetX=x; posY=targetY=y;
  roundX=x; roundY=y;
  seeded=true;
  absNeutral=true;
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
  guide=null;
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
  guide=null;
  rangeMinPitch=pitchMin; rangeMaxPitch=pitchMax;
  hasRange=true;
 }

 public void SetScreenSpan(int widthPx, int heightPx) { SetScreenSpan(0,0,widthPx,heightPx); }

 // Gaze range: the share of the calibrated sweep that maps onto the screen.
 // 1.0 uses the whole captured range; 0.5 puts the whole screen on the central
 // half, so less neck crosses it. Out-of-range values are ignored and Reset
 // keeps the scale, because it is a preference, not calibration state.
 public void SetRangeScale(double scale) {
  if (scale<0.1||scale>1.0||double.IsNaN(scale)) return;
  rangeScale=scale;
 }

 public void SetScreenSpan(int left, int top, int widthPx, int heightPx) {
  if (widthPx<=0||heightPx<=0) return;
  screenLeft=left; screenTop=top;
  screenW=widthPx; screenH=heightPx;
 }

 public bool Update(double yawDeg, double pitchDeg, double rollDeg, long nowMs, bool wpods, out int dx, out int dy) {
  dx=dy=0;
  if (Bad(yawDeg)||Bad(pitchDeg)||Bad(rollDeg)) { Reset(); return false; }
  if(air!=null){
   // Handheld only: One Euro smoothing eats pinch-grip tremor at rest
   // and gets out of the way on a fast sweep. Head Mouse is untouched.
   var p=air.Map(yawDeg,pitchDeg,rollDeg);
   double fx,fy;airFilter.Filter(nowMs,p.X,p.Y,out fx,out fy);
   return Glide(fx,fy,nowMs,out dx,out dy);
  }
  double left=Left(yawDeg,rollDeg,wpods);
  if (Bad(left)) { Reset(); return false; }
  double right=-left, up=pitchDeg;

  if (capturing) Track(Wrap180(right), up);

  if (hasRange&&screenW>0&&screenH>0) return AbsoluteUpdate(right,up,nowMs,out dx,out dy);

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
  double alpha=1.0-Math.Exp(-elapsed/(Precision&&Math.Abs(owedX)+Math.Abs(owedY)<30?95:SmoothMs));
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
  double left=Left(yaw,roll,wpods);
  if (Bad(left)) return;
  Track(Wrap180(-left),pitch);
 }

 // Absolute mode. The calibrated frame maps onto the screen: where the head
 // points inside the range is where the pointer targets. A pixel dead zone
 // holds the target against resting jitter, a first-order lag glides the
 // pointer toward it (no tail, no momentum), and a per-sample cap keeps a
 // distant target from flinging the pointer.
 bool AbsoluteUpdate(double right, double up, long nowMs, out int dx, out int dy) {
  // The effective window is the central rangeScale share of the captured
  // range, so a smaller scale puts the whole screen on less neck travel.
  double rC=(rangeMinRight+rangeMaxRight)/2.0, rHalf=(rangeMaxRight-rangeMinRight)/2.0*rangeScale;
  double tx=screenLeft+Norm(Wrap180(right),rC-rHalf,rC+rHalf)*(screenW-1);
  // Chin up (rising pitch) is pointer up, so the pitch norm is inverted.
  double pC=(rangeMinPitch+rangeMaxPitch)/2.0, pHalf=(rangeMaxPitch-rangeMinPitch)/2.0*rangeScale;
  double ty=screenTop+(1.0-Norm(up,pC-pHalf,pC+pHalf))*(screenH-1);
  if(guide!=null){
   tx=MapAxis(Wrap180(right),guide[0],guide[2],guide[3],screenLeft,guide[6],screenLeft+screenW-1);
   ty=MapAxis(up,guide[1],guide[4],guide[5],screenTop,guide[7],screenTop+screenH-1);
   if(guide.Length==20){
    // Blend from the primary reference to the side display's own pitch curve.
    int i=tx<guide[6]?8:14;
    double span=guide[i+5]-guide[6];
    if(Math.Abs(span)>1){
     // Complete the transition by the inner edge, before entering that display.
     double edge=2*guide[i+5]-(i==8?screenLeft:screenLeft+screenW);
     if((edge-guide[6])*span>0)span=edge-guide[6];
     double weight=Math.Max(0,Math.Min(1,(tx-guide[6])/span));
     double top=guide[i+3],bottom=guide[i+4];
     double local=MapAxis(up,guide[i],guide[i+1],guide[i+2],top,(top+bottom)/2,bottom);
     ty+=(local-ty)*weight;
    }
   }
  }
  return Glide(tx,ty,nowMs,out dx,out dy);
 }

 bool Glide(double tx,double ty,long nowMs,out int dx,out int dy) {
  dx=dy=0;
  if (!seeded) return false;
  if (absNeutral) { absNeutral=false; lastMs=nowMs; return false; }
  if (nowMs<lastMs||nowMs-lastMs>StaleMs) { Reset(); return false; }
  if (nowMs==lastMs) return false;
  long elapsed=nowMs-lastMs;
  lastMs=nowMs;

  // The dead zone holds the target against resting jitter; the lag below keeps
  // gliding toward the held target every sample, so the pointer always reaches
  // it and then rests (steps shrink to zero, which is the anti-tail property).
  // Motion on one axis must not admit noise on the other.
  if (Math.Abs(tx-targetX)>PosDeadZonePx||tx==screenLeft||tx==screenLeft+screenW-1) targetX=tx;
  if (Math.Abs(ty-targetY)>PosDeadZonePx||ty==screenTop||ty==screenTop+screenH-1) targetY=ty;

  // Dampen small corrections without slowing a cross-screen turn.
  double error=Math.Max(Math.Abs(targetX-posX),Math.Abs(targetY-posY));
  double smooth=Precision?PosSmoothMs+85*Math.Max(0,1-error/90):PosSmoothMs;
  double alpha=1.0-Math.Exp(-elapsed/smooth);
  double stepX=(targetX-posX)*alpha, stepY=(targetY-posY)*alpha;
  // Scale travel time to each dimension. Limit catch-up after a delayed frame.
  double seconds=Math.Min(elapsed,40)/1000.0;
  double capX=Math.Max(MinSpeedLimit,screenW*SpansPerSecond)*seconds;
  double capY=Math.Max(MinSpeedLimit,screenH*SpansPerSecond)*seconds;
  stepX=Math.Max(-capX,Math.Min(capX,stepX));
  stepY=Math.Max(-capY,Math.Min(capY,stepY));
  posX+=stepX; posY+=stepY;
  int nx=Round(posX), ny=Round(posY);
  dx=nx-roundX; dy=ny-roundY;
  roundX=nx; roundY=ny;
  return dx!=0||dy!=0;
 }

 static double Norm(double v, double min, double max) {
  double n=(v-min)/(max-min);
  if (n<0) return 0;
  if (n>1) return 1;
  return n;
 }

 static int Round(double v) { return v>=0?(int)Math.Floor(v+0.5):-(int)Math.Floor(-v+0.5); }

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
