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
// Each valid packet is handled in this order:
//  1. Nod decides. On Started the target is the pointer position at the nod's
//     anchor pose, not after the first few degrees of chin-down. Any pointer
//     motion applied between the anchor and Started is undone, then the target
//     stays frozen through the click sample. No motion deltas are applied while
//     frozen.
//  2. Otherwise motion turns the pose delta into whole pixels and the sink moves
//     inside the virtual-screen bounds.
// On Cancel, or when Freeze falls after a click, motion is reset and the current
// sample becomes the new neutral pose, so leaving a nod never jumps the pointer.
// A left click is sent at most once per candidate, at the frozen target, with a
// paired down and up.
//
// If the real pointer is somewhere other than where the controller last put it,
// something else moved it (physical mouse, touchpad, another app). That sample
// cancels any pending click and disarms the nod briefly, so an accidental click
// cannot fire at the stale target. The nod arms again after the cooldown, or
// sooner once the head is back near the pre-nod anchor.
//
// Invalid packets, stale gaps, rewinds and a WPods flag change reset both helpers.
// The next finite sample is neutral. Duplicate timestamps do nothing at all.
// Reset() clears every pending edge, target, history entry and suppression, keeps
// Head Mouse armed, and leaves the next sample neutral.
public sealed class HeadMouseController {
 const int HistoryCapacity=128;
 const long PreTriggerMaxMs=250;

 struct Spot {
  public long Ms;
  public double Pitch, Right;
  public int X, Y;
 }

 readonly HeadMouseMotion motion=new HeadMouseMotion();
 readonly HeadMouseNod nod=new HeadMouseNod();
 readonly ICursorSink sink;
 readonly List<Spot> history=new List<Spot>();

 bool hasStamp;
 long lastStamp;
 bool lastWpods;

 bool frozen;
 int targetX, targetY;
 bool clicked;

 bool hasExpected;
 int expectedX, expectedY;

 bool suppressed;
 long suppressUntilMs;
 bool suppressReturn;
 double suppressPitch, suppressRight;

 public HeadMouseController() : this(new WindowsCursorSink()) {}

 public HeadMouseController(ICursorSink sink) {
  if (sink==null) throw new ArgumentNullException("sink");
  this.sink=sink;
 }

 public void Reset() {
  nod.Reset();
  if (!nod.Armed) nod.Arm();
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
 }

 public void PushPacket(byte[] packet, long nowMs, bool wpods) {
  double pitch, right;
  if (!Decode(packet,wpods,out pitch,out right)) { FailPacket(); return; }
  if (hasStamp&&nowMs==lastStamp) return;

  int curX, curY;
  if (!TryRead(out curX, out curY)) {
   bool wasFrozen=frozen;
   if (wasFrozen) Suppress(nowMs,true);
   FailPacket();
   return;
  }

  if (hasStamp&&(nowMs<lastStamp||nowMs-lastStamp>HeadMouseNod.StaleMs||wpods!=lastWpods)) {
   nod.Reset();
   motion.Reset();
   ClearPending();
   history.Clear();
   hasExpected=false;
  }

  if (hasExpected&&(curX!=expectedX||curY!=expectedY)) {
   bool wasFrozen=frozen;
   Suppress(nowMs,wasFrozen);
   if (wasFrozen) motion.Reset();
   ClearPending();
   history.Clear();
   expectedX=curX; expectedY=curY; hasExpected=true;
  }

  MaybeArm(pitch,right,nowMs);
  bool wasFrozenBefore=frozen;
  int code=nod.PushPacket(packet,nowMs,wpods);

  if (nod.Freeze) {
   if (nod.Started) {
    int tx=curX, ty=curY;
    FindPreTriggerTarget(nowMs,ref tx,ref ty);
    Clamp(ref tx,ref ty);
    if (tx!=curX||ty!=curY) {
     if (SafeMove(tx,ty)) { curX=tx; curY=ty; }
     else { tx=curX; ty=curY; }
    }
    targetX=tx; targetY=ty; frozen=true; clicked=false;
    expectedX=tx; expectedY=ty; hasExpected=true;
    history.Clear();
    Stamp(nowMs,wpods);
    return;
   }

   if (!frozen||curX!=targetX||curY!=targetY) {
    Suppress(nowMs,true);
    motion.Reset();
    ClearPending();
    history.Clear();
    hasExpected=true; expectedX=curX; expectedY=curY;
    Stamp(nowMs,wpods);
    return;
   }

   if (code==HeadMouseNod.LeftClick&&!clicked) {
    clicked=true;
    PerformClick();
   }
   Stamp(nowMs,wpods);
   return;
  }

  if (nod.Cancel||wasFrozenBefore||frozen) {
   motion.Reset();
   history.Clear();
  }
  ClearPending();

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
  motion.Reset();
  ClearPending();
  history.Clear();
  hasExpected=false;
  hasStamp=false;
 }

 void ClearPending() {
  frozen=false;
  clicked=false;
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

 // Walk back over the rapid chin-down run that led into Started and take the
 // pointer position just before it. Slow aiming edges (rate at or below the
 // nod's SlewDegPerSec), lateral aiming at the same pitch, and motion older
 // than PreTriggerMaxMs are left alone.
 void FindPreTriggerTarget(long nowMs, ref int x, ref int y) {
  if (history.Count==0) return;
  int i=history.Count-1;
  while (i>0) {
   Spot cur=history[i], prev=history[i-1];
   if (nowMs-prev.Ms>PreTriggerMaxMs) break;
   long dt=cur.Ms-prev.Ms;
   if (dt<=0) break;
   double rate=(cur.Pitch-prev.Pitch)*1000.0/dt;
   if (rate<=HeadMouseNod.SlewDegPerSec) break;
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
