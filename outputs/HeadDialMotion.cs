using System;

// Head dial. Wedges run clockwise from the top, 60 degrees each, centered on
// 0, 60, 120, 180, 240 and 300: volume up, next track, play/pause, volume down,
// previous track, mute. The clockwise edge belongs to the next wedge, so a pure
// right look (90) is play/pause and a pure left look (270) is mute.
// The first finite sample is neutral. Positive yaw is right. Positive pitch is up.
// Offsets wrap to the short arc. Inside the dead zone Update keeps returning -1.
// Leaving a wedge takes EnterDeg to arm and ExitDeg to drop, and the armed wedge
// sticks until the look is more than half a wedge plus HysteresisDeg from its center.
// A fresh hold of DwellMs returns that index once, then latches until Reset.
// Non-finite samples are ignored. A gap over StaleMs, or time moving backward,
// restarts the hold and cannot select.
class HeadDialMotion {
 public const int VolumeUp=0, NextTrack=1, PlayPause=2, VolumeDown=3, PreviousTrack=4, Mute=5;
 public const long DwellMs=800, StaleMs=500;
 public const double EnterDeg=12, ExitDeg=8, HysteresisDeg=8;

 int selected=-1, candidate=-1;
 double progress, neutralYaw, neutralPitch;
 long dwellStart, lastMs;
 bool calibrated, latched;

 public int Selected { get { return selected; } }
 // Armed wedge while holding, the latched index after a selection, otherwise -1.
 public int Aim { get { return latched ? selected : candidate; } }
 public double Progress { get { return progress; } }

 public void Reset() {
  selected=candidate=-1;
  progress=0;
  calibrated=latched=false;
  dwellStart=lastMs=0;
 }

 public int Update(double yawDeg, double pitchDeg, long nowMs) {
  if (Bad(yawDeg)||Bad(pitchDeg)) return -1;
  if (!calibrated) {
   neutralYaw=yawDeg; neutralPitch=pitchDeg;
   calibrated=true; lastMs=nowMs;
   return -1;
  }
  double dy=Wrap180(yawDeg-neutralYaw), dp=Wrap180(pitchDeg-neutralPitch);
  if (Bad(dy)||Bad(dp)) return -1;
  double mag=Math.Sqrt(dy*dy+dp*dp);
  if (Bad(mag)) return -1;
  if (nowMs<lastMs||nowMs-lastMs>StaleMs) {
   lastMs=nowMs;
   if (!latched&&candidate>=0) { dwellStart=nowMs; progress=0; }
   return -1;
  }
  lastMs=nowMs;
  if (latched) return -1;

  if (candidate<0) {
   if (mag<EnterDeg) { progress=0; return -1; }
   candidate=Sector(dy, dp); dwellStart=nowMs; progress=0;
   return -1;
  }
  if (mag<ExitDeg) { candidate=-1; progress=0; return -1; }
  int sector=Sector(dy, dp);
  if (sector!=candidate&&AngDist(dy, dp, candidate)>30.0+HysteresisDeg) {
   candidate=sector; dwellStart=nowMs; progress=0;
   return -1;
  }
  long held=nowMs-dwellStart;
  if (held<0) held=0;
  if (held>=DwellMs) {
   selected=candidate; latched=true; progress=1;
   return selected;
  }
  progress=held/(double)DwellMs;
  return -1;
 }

 static bool Bad(double v) { return double.IsNaN(v)||double.IsInfinity(v); }

 static double Wrap180(double deg) {
  deg=deg%360.0;
  if (deg<=-180.0) deg+=360.0;
  else if (deg>180.0) deg-=360.0;
  return deg;
 }

 // Clockwise degrees from straight up. atan2(yaw, pitch) is that angle.
 static int Sector(double dy, double dp) {
  double ang=Math.Atan2(dy, dp)*(180.0/Math.PI);
  if (ang<0) ang+=360.0;
  int slot=(int)((ang+30.0)/60.0);
  if (slot<0||slot>5) return 0;
  return slot;
 }

 static double AngDist(double dy, double dp, int slot) {
  double ang=Math.Atan2(dy, dp)*(180.0/Math.PI);
  double center=slot*60.0;
  if (center>180.0) center-=360.0;
  return Math.Abs(Wrap180(ang-center));
 }
}
