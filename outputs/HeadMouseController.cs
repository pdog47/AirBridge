using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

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

// Connects HeadMouseMotion and HeadMouseNod to the pointer.
//
// Pitch sign matches those two helpers: on live WPods hardware pitch rises when
// the chin lifts, so a chin-down nod is a negative pitch change. Do not negate it.
//
// Space is a clutch, polled with GetAsyncKeyState(VK_SPACE). It is not a hotkey,
// so the key still reaches the focused app.
//  Space up:   head motion steers. The nod stays disarmed, so a chin-down cannot click.
//  Space down:  motion resets, the pointer holds (a rapid chin-down already on
//               screen is undone back to the pre-nod point), and the nod arms.
//  Space held:  the pointer stays on that target. A completed nod sends one left
//               click there. Further nods can click again after the nod cooldown.
//  Space up:    the nod is disarmed (an open nod is cancelled, so it cannot click
//               on the way out) and motion rebases. That sample does not move the
//               pointer. The next pose steers from there.
//
// If the real pointer is somewhere other than where the controller last put it,
// something else moved it. That sample cancels any pending click, holds the new
// point instead of pulling back, and the nod starts clean so the interrupted
// dip cannot click.
//
// Invalid packets, stale gaps, rewinds and a WPods flag change reset both helpers.
// The next finite sample is neutral. Duplicate timestamps do nothing at all.
// Reset() clears every pending edge, target, history entry and suppression, leaves
// the nod disarmed until Space is held again, and leaves the next sample neutral.
public sealed class HeadMouseController {
 const int HistoryCapacity=128;
 const long PreTriggerMaxMs=250;
 const int VK_SPACE=0x20;

 struct Spot {
  public long Ms;
  public double Pitch, Right;
  public int X, Y;
 }

 readonly HeadMouseMotion motion=new HeadMouseMotion();
 readonly HeadMouseNod nod=new HeadMouseNod();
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
  if (nod.Armed) nod.Disarm();
 }

 public void Reset() {
  nod.Reset();
  if (nod.Armed) nod.Disarm();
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

  bool gap=hasStamp&&(nowMs<lastStamp||nowMs-lastStamp>HeadMouseNod.StaleMs||wpods!=lastWpods);
  if (gap) {
   nod.Reset();
   if (nod.Armed) nod.Disarm();
   motion.Reset();
   ClearPending();
   history.Clear();
   hasExpected=false;
   clutch=false;
  }

  bool physical=hasExpected&&(curX!=expectedX||curY!=expectedY);
  if (physical) {
   bool wasHeld=clutch||frozen;
   Suppress(nowMs,wasHeld);
   if (wasHeld) motion.Reset();
   ClearPending();
   history.Clear();
   expectedX=curX; expectedY=curY; hasExpected=true;
   clutch=false;
  }

  if (!space&&clutch) {
   ReleaseClutch(packet,nowMs,wpods,curX,curY);
   return;
  }
  if (space) {
   if (!clutch) EngageClutch(packet,nowMs,wpods,curX,curY,!physical&&!gap);
   else HoldClutch(packet,nowMs,wpods,pitch,right,curX,curY);
   return;
  }

  if (nod.Armed) nod.Disarm();
  Steer(packet,nowMs,wpods,pitch,right,curX,curY);
 }

 bool QuerySpace() {
  if (SpaceHeld!=null) {
   try { return SpaceHeld(); }
   catch { return false; }
  }
  return (GetAsyncKeyState(VK_SPACE)&0x8000)!=0;
 }

 // Down edge. Reset motion, hold the pre-nod point, and arm a clean detector.
 void EngageClutch(byte[] packet, long nowMs, bool wpods, int curX, int curY, bool useHistory) {
  motion.Reset();
  int tx=curX, ty=curY;
  if (useHistory) FindPreTriggerTarget(nowMs,ref tx,ref ty);
  Clamp(ref tx,ref ty);
  if (tx!=curX||ty!=curY) {
   if (SafeMove(tx,ty)) { curX=tx; curY=ty; }
   else { tx=curX; ty=curY; }
  }
  targetX=tx; targetY=ty; frozen=true; clutch=true;
  history.Clear();
  suppressed=false; suppressReturn=false;
  if (nod.Armed) nod.Disarm();
  nod.Arm();
  nod.PushPacket(packet,nowMs,wpods);
  expectedX=tx; expectedY=ty; hasExpected=true;
  Stamp(nowMs,wpods);
 }

 // Space still down. Keep the held point and allow one click per completed nod.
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
  int code=nod.PushPacket(packet,nowMs,wpods);
  if (code==HeadMouseNod.LeftClick) PerformClick();
  expectedX=targetX; expectedY=targetY; hasExpected=true;
  Stamp(nowMs,wpods);
 }

 // Up edge. Cancel the nod and make this pose the new neutral, with no jump.
 void ReleaseClutch(byte[] packet, long nowMs, bool wpods, int curX, int curY) {
  if (nod.Armed) nod.Disarm();
  motion.Reset();
  ClearPending();
  history.Clear();
  clutch=false;
  int dx, dy;
  motion.PushPacket(packet,nowMs,wpods,out dx,out dy);
  expectedX=curX; expectedY=curY; hasExpected=true;
  Stamp(nowMs,wpods);
 }

 void Steer(byte[] packet, long nowMs, bool wpods, double pitch, double right, int curX, int curY) {
  ClearPending();
  clutch=false;
  int dx, dy;
  motion.PushPacket(packet,nowMs,wpods,out dx,out dy);
  if (dx!=0||dy!=0) {
   int nx=curX+dx, ny=curY+dy;
   Clamp(ref nx,ref ny);
   if (SafeMove(nx,ny)) { curX=nx; curY=ny; }
  }
  expectedX=curX; expectedY=curY; hasExpected=true;
  AddHistory(nowMs,pitch,right,curX,curY);
  Stamp(nowMs,wpods);
 }

 void FailPacket() {
  nod.Reset();
  if (nod.Armed) nod.Disarm();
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
   suppressPitch=nod.AnchorPitchDeg;
   suppressRight=nod.AnchorRightDeg;
  }
  suppressReturn=useAnchor;
  suppressUntilMs=nowMs>long.MaxValue-HeadMouseNod.CooldownMs?long.MaxValue:nowMs+HeadMouseNod.CooldownMs;
  suppressed=true;
  if (nod.Armed) nod.Disarm();
 }

 void MaybeArm(double pitch, double right, long nowMs) {
  if (nod.Armed) { suppressed=false; suppressReturn=false; return; }
  if (!suppressed) { nod.Arm(); return; }
  bool timeUp=nowMs>=suppressUntilMs;
  bool returned=suppressReturn
   &&Math.Abs(pitch-suppressPitch)<=HeadMouseNod.ReturnDeg
   &&Math.Abs(Wrap180(right-suppressRight))<=HeadMouseNod.ReturnDeg;
  if (timeUp||returned) {
   nod.Arm();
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

 void AddHistory(long nowMs, double pitch, double right, int x, int y) {
  Spot spot;
  spot.Ms=nowMs; spot.Pitch=pitch; spot.Right=right; spot.X=x; spot.Y=y;
  history.Add(spot);
  if (history.Count>HistoryCapacity) history.RemoveAt(0);
 }

 // Walk back over the rapid chin-down that is already on screen and take the
 // pointer position just before it. Chin-down is a negative pitch rate, faster
 // than SlewDegPerSec. A rise, a slow aim, and motion older than PreTriggerMaxMs
 // stay where they are.
 void FindPreTriggerTarget(long nowMs, ref int x, ref int y) {
  if (history.Count==0) return;
  int i=history.Count-1;
  while (i>0) {
   Spot cur=history[i], prev=history[i-1];
   if (nowMs-prev.Ms>PreTriggerMaxMs) break;
   long dt=cur.Ms-prev.Ms;
   if (dt<=0) break;
   double rate=(cur.Pitch-prev.Pitch)*1000.0/dt;
   if (rate>=-HeadMouseNod.SlewDegPerSec) break;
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
