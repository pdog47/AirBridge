using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// AirPods Pro 3 shell taps: a short, mostly horizontal impulse followed by
// a rebound. Slow turns, isolated bad samples and sustained offsets fail.
public sealed class EarbudTap {
 public enum Result { None, Hold, Click }
 long last,steady,start,blocked;
 double yaw,pitch,roll,peak,prior;
 bool seeded,pending;
 int hits;
 public void Reset(){seeded=pending=false;}
 public Result Push(long t,double y,double p,double r){
  if(!seeded||t<=last||t-last>75){
   Reset();seeded=true;steady=last=t;yaw=y;pitch=p;roll=r;return Result.None;
  }
  last=t;
  double dy=y-yaw,dp=p-pitch,dr=r-roll;
  double distance=Math.Sqrt(dy*dy+dp*dp+dr*dr);
  if(!pending){
   if(t>=blocked&&t-steady>=180&&distance>=.58&&distance<=5&&
      Math.Abs(dp)<distance*.5&&dy*dr>0&&Math.Abs(dr)>.12&&Math.Abs(dy)>.4){
    pending=true;start=t;peak=prior=distance;hits=1;return Result.Hold;
   }
   if(distance>.18)steady=t;
   yaw=y;pitch=p;roll=r;return Result.None;
  }
  if(t-start>165||distance>5||Math.Abs(dp)>1.15){
   Reset();return Result.None;
  }
  if(distance>.65)hits++;
  peak=Math.Max(peak,distance);
  bool returned=distance<peak*.57&&Math.Abs(distance-prior)<.32;
  prior=distance;
  if(t-start<45||!returned)return Result.Hold;
  Reset();
  if(hits<2||peak<1.02)return Result.None;
  blocked=t+650;
  return Result.Click;
 }
}

// Screen rectangle in virtual-desktop pixels. Width and height are positive.
public struct CursorBounds {
 public int Left, Top, Width, Height;
 public CursorBounds(int left, int top, int width, int height) {
  Left=left; Top=top; Width=width; Height=height;
 }
}

// The only side effects HeadMouseController is allowed: read and move the pointer,
// and send a left button down and up. Tests use a fake implementation; there is no
// live input in the checks.
public interface ICursorSink {
 CursorBounds Bounds { get; }
 bool TryGetPosition(out int x, out int y);
 bool MoveTo(int x, int y);
 bool LeftDown();
 bool LeftUp();
}

// Real Windows sink. Positions are virtual-desktop pixels (negative allowed on
// monitors left of or above the primary). Left button events are paired by the
// controller: LeftUp is called once for every LeftDown that returns true.
public sealed class WindowsCursorSink : ICursorSink {
 [StructLayout(LayoutKind.Sequential)]
 struct POINT { public int X, Y; }

 [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT point);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
 [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
 [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

 const int SM_CXSCREEN=0, SM_CYSCREEN=1;
 const int SM_XVIRTUALSCREEN=76, SM_YVIRTUALSCREEN=77, SM_CXVIRTUALSCREEN=78, SM_CYVIRTUALSCREEN=79;
 const uint LeftDownFlag=0x0002, LeftUpFlag=0x0004;

 public CursorBounds Bounds {
  get {
   int x=GetSystemMetrics(SM_XVIRTUALSCREEN), y=GetSystemMetrics(SM_YVIRTUALSCREEN);
   int w=GetSystemMetrics(SM_CXVIRTUALSCREEN), h=GetSystemMetrics(SM_CYVIRTUALSCREEN);
   if (w<=0||h<=0) {
    x=0; y=0;
    w=GetSystemMetrics(SM_CXSCREEN); h=GetSystemMetrics(SM_CYSCREEN);
   }
   if (w<=0||h<=0) { w=1; h=1; }
   return new CursorBounds(x,y,w,h);
  }
 }

 public bool TryGetPosition(out int x, out int y) {
  POINT point;
  if (!GetCursorPos(out point)) { x=0; y=0; return false; }
  x=point.X; y=point.Y;
  return true;
 }

 public bool MoveTo(int x, int y) { return SetCursorPos(x,y); }

 public bool LeftDown() {
  mouse_event(LeftDownFlag,0,0,0,UIntPtr.Zero);
  return true;
 }

 public bool LeftUp() {
  mouse_event(LeftUpFlag,0,0,0,UIntPtr.Zero);
  return true;
 }
}

// Connects HeadMouseMotion and HeadMouseTilt to the pointer.
//
// Pitch sign matches those two helpers: on live WPods hardware pitch rises when
// the chin lifts, and a right head tilt moves the pointer-right axis up. Do not
// negate either.
//
// Space is a clutch, polled with GetAsyncKeyState(VK_SPACE). It is not a hotkey,
// so the key still reaches the focused app.
//  Space up:   head motion steers. The tilt stays disarmed, so a right tilt cannot click.
//  Space down:  motion resets, the pointer holds (a rapid right swing already on
//               screen is undone back to the pre-tilt point when it is still
//               rising), and the tilt detector arms.
//  Space held:  the pointer stays on that target. A completed right tilt sends
//               one left click there. Further tilts can click again after the
//               tilt cooldown.
//  Space up:    the tilt is disarmed (an open tilt is cancelled, so it cannot
//               click on the way out) and motion rebases. That sample does not
//               move the pointer. The next pose steers from there.
//
// If the real pointer is somewhere other than where the controller last put it,
// something else moved it. That sample cancels any pending click, holds the new
// point instead of pulling back, and the tilt starts clean so the interrupted
// swing cannot click.
//
// Invalid packets, stale gaps, rewinds and a WPods flag change reset both helpers.
// The next finite sample is neutral. Duplicate timestamps do nothing at all.
// Reset() clears every pending edge, target, history entry and suppression, leaves
// the tilt disarmed until Space is held again, and leaves the next sample neutral.
//
// Calibration passthroughs. SetScreenSpan forwards the virtual-screen size to
// HeadMouseMotion (the constructor also forwards the sink's bounds once).
// BeginCalibration / EndCalibration run a capture; the app shows the result.
// GetCalibration / SetCalibration persist and restore the stored head range.
// All of them delegate to HeadMouseMotion; see that class for the rules.
//
// With a stored range and a screen span the motion is absolute: the pointer
// glides toward where the head points inside the calibrated frame (see
// HeadMouseMotion.AbsoluteUpdate), the Space clutch freezes it the same way,
// and an external physical move re-pins the lag so the pointer is not pulled
// back. Uncalibrated, the motion is relative as described above.
public sealed class HeadMouseController {
 const int HistoryCapacity=128;
 const long PreTriggerMaxMs=250;
 const int VK_SPACE=0x20;

 struct Spot {
  public long Ms;
  public double Pitch, Right,Turn;
  public int X, Y;
 }

 readonly HeadMouseMotion motion=new HeadMouseMotion();
 readonly EarbudTap tap=new EarbudTap();
 bool tapEnabled;
 public bool TapEnabled {set{tapEnabled=value;tap.Reset();}}
 bool SettledBeforeTap(int x,int y){
  if(history.Count<2)return false;
  long end=history[history.Count-1].Ms;
  for(int i=history.Count-1;i>=0;i--){
   var p=history[i];long dx=x-p.X,dy=y-p.Y;
   if(dx*dx+dy*dy>24*24)return false;
   if(end-p.Ms>=100)return true;
  }
  return false;
 }
 public bool UseTurnAxis { set { motion.UseTurnAxis=value; } }
 public bool Precision {set{motion.Precision=value;}}
 int dwellMs,anchorX,anchorY;
 long dwellSince,lastDwell;
 long excursion=-1;
 bool anchored,waitingForMove;
 long settleUntil;
 public int DwellPercent {get;private set;}
 public int DwellMs {
  set{if(value!=dwellMs){dwellMs=value>=500&&value<=5000?value:0;CancelDwell();}}
 }
 public Func<bool> DwellBlocked;
 long lastVoice=-1000;
 public bool VoiceClick(long now){
  if(!hasExpected||!hasStamp||now<lastStamp||now-lastStamp>150||now-lastVoice<850||
     clutch||frozen||QuerySpace()||dwellMs!=0||(DwellBlocked!=null&&DwellBlocked()))return false;
  int x,y;
  if(!TryRead(out x,out y)||x!=expectedX||y!=expectedY)return false;
  // Ignore speech during a sweep or just after an external pointer move.
  long newer=now;
  if(history.Count==0)return false;
  Spot latest=history[history.Count-1];
  for(int i=history.Count-1;i>=0;i--){
   var p=history[i];long dx=x-p.X,dy=y-p.Y;
   if(newer-p.Ms>150||dx*dx+dy*dy>24*24)return false;
   // A monitor edge can pin the cursor while the head is still turning.
   if(Math.Abs(Wrap180(latest.Turn-p.Turn))>5||Math.Abs(latest.Pitch-p.Pitch)>5)return false;
   if(now-p.Ms>=180){
    lastVoice=now;PerformClick();return true;
   }
   newer=p.Ms;
  }
  return false;
 }
 void CancelDwell(){
  anchored=false;waitingForMove=true;DwellPercent=0;excursion=-1;
 }
 void Hover(long now,int x,int y){
  if(dwellMs==0||DwellBlocked!=null&&DwellBlocked()){CancelDwell();return;}
  if(now-lastDwell>160||now<lastDwell)CancelDwell();
  lastDwell=now;
  if(!anchored)settleUntil=now+400;
  if(now<settleUntil){
   anchored=true;anchorX=x;anchorY=y;return;
  }
  long dx=x-anchorX,dy=y-anchorY;
  long distance=dx*dx+dy*dy;
  int radius=waitingForMove?28:18;
  // Let the steering filter settle before fixing the center of the dwell.
  if(!waitingForMove&&now-dwellSince<=140&&distance<=18*18){
   anchorX=x;anchorY=y;return;
  }
  // Brief tremors pause the countdown. Never fire while outside the target.
  if(!waitingForMove&&distance>18*18&&distance<=28*28){
   if(excursion<0)excursion=now;
   if(now-excursion<=250)return;
  }
  if(excursion>=0){dwellSince+=now-excursion;excursion=-1;}
  if(!anchored||distance>radius*radius){
   if(anchored)waitingForMove=false;
   anchored=true;anchorX=x;anchorY=y;dwellSince=now;DwellPercent=0;
   return;
  }
  if(waitingForMove)return;
  DwellPercent=(int)((now-dwellSince)*100/dwellMs);
  if(DwellPercent<100)return;
  CancelDwell();
  anchored=true;anchorX=x;anchorY=y;settleUntil=now;
  int cx,cy;
  if(TryRead(out cx,out cy)&&cx==x&&cy==y)PerformClick();
 }
 bool handheld;
 internal void SetAirMouse(AirMouseMap map){
  handheld=true;motion.SetAirMouse(map);
  // Displays stays every physical screen (PrepareHeadMouse sets it). The map
  // spans the virtual desktop; Project lands the pointer on visible pixels
  // when the aim crosses a gap between monitors.
 }
 public bool SetGuide(double[] g){return motion.SetGuide(g);}
 public CursorBounds[] Displays;
 // Keep the filter in continuous desktop coordinates across monitor gaps.
 // Only the actual Windows pointer is projected onto a visible pixel.
 public static void Project(CursorBounds[] screens,ref int x,ref int y){
  if(screens==null)return;
  int bx=x,by=y;long best=long.MaxValue;
  foreach(var b in screens){
   int px=Math.Max(b.Left,Math.Min(x,b.Left+b.Width-1));
   int py=Math.Max(b.Top,Math.Min(y,b.Top+b.Height-1));
   long dx=px-x,dy=py-y,d=dx*dx+dy*dy;
   if(d<best){best=d;bx=px;by=py;}
  }
  x=bx;y=by;
 }
 readonly HeadMouseTilt tilt=new HeadMouseTilt();
 readonly ICursorSink sink;
 readonly List<Spot> history=new List<Spot>();

 // Test seam. Null polls the real Space key. A throw is treated as Space up.
 public Func<bool> SpaceHeld;

 bool hasStamp;
 long lastStamp;
 bool lastWpods;

 bool clutch;
 bool frozen;
 int targetX, targetY;

 bool hasExpected;
 int expectedX, expectedY;

 bool suppressed;
 long suppressUntilMs;
 bool suppressReturn;
 double suppressPitch, suppressRight;

 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

 public HeadMouseController() : this(new WindowsCursorSink()) {}

 public HeadMouseController(ICursorSink sink) {
  if (sink==null) throw new ArgumentNullException("sink");
  this.sink=sink;
  if (tilt.Armed) tilt.Disarm();
  CursorBounds b;
  try { b=sink.Bounds; }
  catch { b=new CursorBounds(0,0,0,0); }
  if (b.Width>0&&b.Height>0) motion.SetScreenSpan(b.Left,b.Top,b.Width,b.Height);
 }

 public void Reset() {
  tap.Reset();
  CancelDwell();
  tilt.Reset();
  if (tilt.Armed) tilt.Disarm();
  motion.Reset();
  ClearPending();
  history.Clear();
  hasStamp=false;
  lastStamp=0;
  lastWpods=false;
  hasExpected=false;
  expectedX=expectedY=0;
  suppressed=false;
  suppressUntilMs=0;
  suppressReturn=false;
  suppressPitch=suppressRight=0;
  clutch=false;
 }

 public void SetScreenSpan(int widthPx, int heightPx) { motion.SetScreenSpan(widthPx,heightPx); }

 public void SetRangeScale(double scale) { motion.SetRangeScale(scale); }

 public void BeginCalibration() { motion.BeginCalibration(); }

 public bool EndCalibration() { return motion.EndCalibration(); }

 // Feeds the calibration capture without steering or clicking, for calibrating
 // before Head Mouse is on. See HeadMouseMotion.Observe.
 public void ObservePacket(byte[] packet, bool wpods) { motion.Observe(packet,wpods); }

 public bool HasCalibration { get { return motion.HasCalibration; } }

 public bool GetCalibration(out double rightMin, out double rightMax, out double pitchMin, out double pitchMax) {
  return motion.GetCalibration(out rightMin,out rightMax,out pitchMin,out pitchMax);
 }

 public void SetCalibration(double rightMin, double rightMax, double pitchMin, double pitchMax) {
  motion.SetCalibration(rightMin,rightMax,pitchMin,pitchMax);
 }

 public void PushPacket(byte[] packet, long nowMs, bool wpods) {
  bool space=QuerySpace();
  double pitch, right;
  if (!Decode(packet,wpods,out pitch,out right)) { FailPacket(); return; }
  if (hasStamp&&nowMs==lastStamp) return;

  int curX, curY;
  if (!TryRead(out curX, out curY)) {
   if (clutch||frozen) Suppress(nowMs,true);
   FailPacket();
   return;
  }

  bool gap=hasStamp&&(nowMs<lastStamp||nowMs-lastStamp>HeadMouseTilt.StaleMs||wpods!=lastWpods);
  if (gap) {
   tilt.Reset();
   if (tilt.Armed) tilt.Disarm();
   motion.Reset();
   ClearPending();
   history.Clear();
   hasExpected=false;
   clutch=false;
  }

  bool physical=hasExpected&&(curX!=expectedX||curY!=expectedY);
  if(handheld||!tapEnabled||!wpods||space||clutch||physical||gap||dwellMs!=0||
     (DwellBlocked!=null&&DwellBlocked()))tap.Reset();
  else{
   var result=tap.Push(nowMs,BitConverter.ToDouble(packet,24),pitch,BitConverter.ToDouble(packet,40));
   if(result!=EarbudTap.Result.None){
    // Never steer on the impact. A real mouse move invalidates the target.
    Stamp(nowMs,wpods);
    if(result==EarbudTap.Result.Click){
     int x,y;
     if(hasExpected&&TryRead(out x,out y)&&x==expectedX&&y==expectedY&&SettledBeforeTap(x,y))PerformClick();
    }
    return;
   }
  }
  if(space||clutch||physical||gap)CancelDwell();
  if (physical) {
   bool wasHeld=clutch||frozen;
   Suppress(nowMs,wasHeld);
   if (wasHeld) motion.Reset();
   ClearPending();
   history.Clear();
   expectedX=curX; expectedY=curY; hasExpected=true;
   clutch=false;
   motion.Rebase(curX,curY);
  }

  if (!space&&clutch) {
   ReleaseClutch(packet,nowMs,wpods,curX,curY);
   return;
  }
  if (space&&handheld) {
   // Freeze without the head-tilt detector or pre-tilt rollback.
   clutch=true;history.Clear();
   expectedX=curX;expectedY=curY;hasExpected=true;
   Stamp(nowMs,wpods);return;
  }
  if (space) {
   if (!clutch) EngageClutch(packet,nowMs,wpods,pitch,right,curX,curY,!physical&&!gap);
   else HoldClutch(packet,nowMs,wpods,pitch,right,curX,curY);
   return;
  }

  if (tilt.Armed) tilt.Disarm();
  Steer(packet,nowMs,wpods,pitch,right,curX,curY);
  if(!physical&&!gap)Hover(nowMs,expectedX,expectedY);
 }

 bool QuerySpace() {
  if (SpaceHeld!=null) {
   try { return SpaceHeld(); }
   catch { return false; }
  }
  return (GetAsyncKeyState(VK_SPACE)&0x8000)!=0;
 }

 // Down edge. Reset motion, hold the pre-tilt point, and arm a clean detector.
 // A rapid right swing already on screen is undone only when it is still rising
 // at this sample; a held aim stays where it is.
 void EngageClutch(byte[] packet, long nowMs, bool wpods, double pitch, double right, int curX, int curY, bool useHistory) {
  motion.Reset();
  int tx=curX, ty=curY;
  if (useHistory&&RisingNow(right,nowMs)) FindPreTriggerTarget(nowMs,ref tx,ref ty);
  Clamp(ref tx,ref ty);
  if (tx!=curX||ty!=curY) {
   if (SafeMove(tx,ty)) { curX=tx; curY=ty; }
   else { tx=curX; ty=curY; }
  }
  targetX=tx; targetY=ty; frozen=true; clutch=true;
  history.Clear();
  suppressed=false; suppressReturn=false;
  if (tilt.Armed) tilt.Disarm();
  tilt.Arm();
  tilt.PushPacket(packet,nowMs,wpods);
  expectedX=tx; expectedY=ty; hasExpected=true;
  Stamp(nowMs,wpods);
 }

 // Space still down. Keep the held point and allow one click per completed tilt.
 void HoldClutch(byte[] packet, long nowMs, bool wpods, double pitch, double right, int curX, int curY) {
  MaybeArm(pitch,right,nowMs);
  if (!frozen) { targetX=curX; targetY=curY; frozen=true; }
  if (curX!=targetX||curY!=targetY) {
   Suppress(nowMs,true);
   motion.Reset();
   ClearPending();
   targetX=curX; targetY=curY; frozen=true; clutch=true;
   expectedX=curX; expectedY=curY; hasExpected=true;
   Stamp(nowMs,wpods);
   return;
  }
  int code=tilt.PushPacket(packet,nowMs,wpods);
  if (code==HeadMouseTilt.LeftClick) PerformClick();
  expectedX=targetX; expectedY=targetY; hasExpected=true;
  Stamp(nowMs,wpods);
 }

 // Up edge. Cancel the tilt and make this pose the new neutral, with no jump.
 void ReleaseClutch(byte[] packet, long nowMs, bool wpods, int curX, int curY) {
  if (tilt.Armed) tilt.Disarm();
  motion.Reset();
  ClearPending();
  history.Clear();
  clutch=false;
  motion.Seed(curX,curY);
  int dx, dy;
  motion.PushPacket(packet,nowMs,wpods,out dx,out dy);
  expectedX=curX; expectedY=curY; hasExpected=true;
  Stamp(nowMs,wpods);
 }

 void Steer(byte[] packet, long nowMs, bool wpods, double pitch, double right, int curX, int curY) {
  ClearPending();
  clutch=false;
  motion.Seed(curX,curY);
  int dx, dy;
  motion.PushPacket(packet,nowMs,wpods,out dx,out dy);
  if (dx!=0||dy!=0) {
   int nx=curX+dx, ny=curY+dy;
   if(motion.Absolute){
    nx=motion.AbsoluteX;ny=motion.AbsoluteY;
    Project(Displays,ref nx,ref ny);
   }
   Clamp(ref nx,ref ny);
   if (SafeMove(nx,ny)) { curX=nx; curY=ny; }
   else CancelDwell();
  }
  expectedX=curX; expectedY=curY; hasExpected=true;
  double turn=wpods?BitConverter.ToDouble(packet,40)-BitConverter.ToDouble(packet,24):right;
  AddHistory(nowMs,pitch,right,turn,curX,curY);
  Stamp(nowMs,wpods);
 }

 void FailPacket() {
  tap.Reset();
  CancelDwell();
  tilt.Reset();
  if (tilt.Armed) tilt.Disarm();
  motion.Reset();
  ClearPending();
  history.Clear();
  hasExpected=false;
  hasStamp=false;
  clutch=false;
 }

 void ClearPending() {
  frozen=false;
  targetX=targetY=0;
 }

 void Stamp(long nowMs, bool wpods) {
  hasStamp=true;
  lastStamp=nowMs;
  lastWpods=wpods;
 }

 void Suppress(long nowMs, bool useAnchor) {
  if (useAnchor) {
   suppressPitch=tilt.AnchorPitchDeg;
   suppressRight=tilt.AnchorRightDeg;
  }
  suppressReturn=useAnchor;
  suppressUntilMs=nowMs>long.MaxValue-HeadMouseTilt.CooldownMs?long.MaxValue:nowMs+HeadMouseTilt.CooldownMs;
  suppressed=true;
  if (tilt.Armed) tilt.Disarm();
 }

 void MaybeArm(double pitch, double right, long nowMs) {
  if (tilt.Armed) { suppressed=false; suppressReturn=false; return; }
  if (!suppressed) { tilt.Arm(); return; }
  bool timeUp=nowMs>=suppressUntilMs;
  bool returned=suppressReturn
   &&Math.Abs(pitch-suppressPitch)<=HeadMouseTilt.ReturnDeg
   &&Math.Abs(Wrap180(right-suppressRight))<=HeadMouseTilt.ReturnDeg;
  if (timeUp||returned) {
   tilt.Arm();
   suppressed=false;
   suppressReturn=false;
  }
 }

 void PerformClick() {
  bool down=false;
  try { down=sink.LeftDown(); }
  catch { down=false; }
  if (!down) return;
  try { sink.LeftUp(); }
  catch { }
 }

 void AddHistory(long nowMs, double pitch, double right,double turn, int x, int y) {
  Spot spot;
  spot.Turn=turn;
  spot.Ms=nowMs; spot.Pitch=pitch; spot.Right=right; spot.X=x; spot.Y=y;
  history.Add(spot);
  if (history.Count>HistoryCapacity) history.RemoveAt(0);
 }

 // True when the right axis is still rising faster than an aim at this sample.
 bool RisingNow(double right, long nowMs) {
  if (history.Count==0) return false;
  Spot last=history[history.Count-1];
  long dt=nowMs-last.Ms;
  if (dt<=0||dt>HeadMouseTilt.StaleMs) return false;
  return Wrap180(right-last.Right)*1000.0/dt>HeadMouseTilt.SlewDegPerSec;
 }

 // Walk back over the rapid right-axis rise that is already on screen and take
 // the pointer position just before it. A right tilt is a fast rise on the
 // pointer-right axis, faster than SlewDegPerSec. A fall, a slow aim, and motion
 // older than PreTriggerMaxMs stay where they are.
 void FindPreTriggerTarget(long nowMs, ref int x, ref int y) {
  if (history.Count==0) return;
  int i=history.Count-1;
  while (i>0) {
   Spot cur=history[i], prev=history[i-1];
   if (nowMs-prev.Ms>PreTriggerMaxMs) break;
   long dt=cur.Ms-prev.Ms;
   if (dt<=0) break;
   double rate=Wrap180(cur.Right-prev.Right)*1000.0/dt;
   if (rate<=HeadMouseTilt.SlewDegPerSec) break;
   i--;
  }
  x=history[i].X; y=history[i].Y;
 }

 bool TryRead(out int x, out int y) {
  try { return sink.TryGetPosition(out x, out y); }
  catch { x=0; y=0; return false; }
 }

 bool SafeMove(int x, int y) {
  try { return sink.MoveTo(x,y); }
  catch { return false; }
 }

 void Clamp(ref int x, ref int y) {
  CursorBounds b;
  try { b=sink.Bounds; }
  catch { return; }
  if (b.Width<=0||b.Height<=0) return;
  int maxX=b.Left+b.Width-1, maxY=b.Top+b.Height-1;
  if (x<b.Left) x=b.Left;
  else if (x>maxX) x=maxX;
  if (y<b.Top) y=b.Top;
  else if (y>maxY) y=maxY;
 }

 static bool Decode(byte[] packet, bool wpods, out double pitch, out double right) {
  pitch=0; right=0;
  if (packet==null||packet.Length!=48) return false;
  double yaw=BitConverter.ToDouble(packet,24);
  double p=BitConverter.ToDouble(packet,32);
  double roll=BitConverter.ToDouble(packet,40);
  if (Bad(yaw)||Bad(p)||Bad(roll)) return false;
  double left=wpods?yaw+roll:-roll;
  if (Bad(left)) return false;
  pitch=p;
  right=-left;
  return true;
 }

 static bool Bad(double v) {
  return double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>360;
 }

 static double Wrap180(double deg) {
  deg=deg%360.0;
  if (deg<=-180.0) deg+=360.0;
  else if (deg>180.0) deg-=360.0;
  return deg;
 }
}
