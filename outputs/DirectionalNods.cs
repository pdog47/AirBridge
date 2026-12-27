using System;

// Nod down / nod up. Push returns Down (0) for negative pitch (chin down),
// Up (1) for positive pitch (chin up), or -1. Raw tracker pitch on live WPods
// hardware is positive chin-up and negative chin-down, the same live sign
// HeadMouseMotion uses. Returning to center is not a gesture. A second same-direction
// peak inside Motion's 1550 ms window produces nothing, so Double nod stays with Motion.Push.
class DirectionalNods {
 public const int Down=0, Up=1;
 public int threshold=20;
 int stage, sign, pending=-1;
 long start, rest=-1, settled=-1;
 const int RestMs=200, WindowMs=1550, SecondMs=220;

 public void Reset(){stage=0;pending=-1;rest=-1;settled=-1;}

 public int Push(long t, double yaw, double pitch, double roll){
  if(double.IsNaN(yaw)||double.IsNaN(pitch)||double.IsNaN(roll)||double.IsInfinity(yaw)||double.IsInfinity(pitch)||double.IsInfinity(roll)){
   stage=0;pending=-1;rest=-1;settled=-1;return -1;}
  double band=threshold*.42;
  bool center=Math.Max(Math.Abs(yaw),Math.Max(Math.Abs(pitch),Math.Abs(roll)))<band;
  bool pitchHit=Math.Abs(pitch)>=threshold&&Math.Abs(yaw)<threshold;

  if(stage>=2&&t-start>WindowMs){
   int result=stage==3?pending:-1;
   long kept=settled;
   stage=0;pending=-1;settled=-1;
   if(result>=0){rest=center?(kept>=0?kept:t):-1;return result;}
   rest=-1;
  }

  if(stage<=1){
   if(center){if(rest<0)rest=t;stage=1;return -1;}
   if(rest<0||t-rest<RestMs){rest=-1;stage=0;return -1;}
   if(pitchHit){Begin(t,pitch>=0?1:-1);return -1;}
   rest=-1;stage=0;return -1;
  }

  if(stage==2){
   if(center){stage=3;settled=t;}
   return -1;
  }

  if(stage==3){
   // Same test Motion uses to arm the second half of a double nod, including a peak held past 220 ms.
   if(pitch*sign>=threshold&&t-start>=SecondMs){stage=4;pending=-1;settled=-1;return -1;}
   if(center){if(settled<0)settled=t;return -1;}
   if(pitch*sign<=-threshold&&Math.Abs(yaw)<threshold&&settled>=0&&t-settled>=RestMs){
    int result=pending;Begin(t,pitch>=0?1:-1);return result;}
   settled=-1;return -1;
  }

  return -1;
 }

 void Begin(long t, int pitchSign){
  stage=2;sign=pitchSign;pending=pitchSign>0?Up:Down;start=t;rest=-1;settled=-1;
 }
}
