using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.IO;

// One user preference, independent of pose data and screen order.
static class AirDirection {
 static readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirBridge","reverse-air-x.enabled");
#if AIRBRIDGE_TEST
 public static bool Reversed;
#else
 public static bool Reversed=File.Exists(path);
#endif
 public static int Sign {get{return Reversed?-1:1;}}
 public static bool Toggle(){
#if !AIRBRIDGE_TEST
  try{
   if(Reversed)File.Delete(path);
   else{Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,"enabled");}
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
#endif
  Reversed=!Reversed;return true;
 }
}

// Reverse the bundled tracker's signed Y-X-Z decomposition. Comparing rotations
// relative to the grip avoids Euler wrap at +/-180 and an assumed "upright" bud.
sealed class AirMouseMap {
 public static Quaternion Pose(double yaw,double pitch,double roll){
  const double rad=Math.PI/180;
  return Quaternion.CreateFromYawPitchRoll((float)(-yaw*rad),(float)(roll*rad),(float)(-pitch*rad));
 }
 public static Vector3 Delta(Quaternion center,Quaternion pose){
  var q=Quaternion.Conjugate(center)*pose;
  return new Vector3(q.X,q.Y,q.Z)*(q.W<0?-1:1);
 }
 readonly Quaternion center;
 readonly Vector3[] corners=new Vector3[4];
 readonly Vector3 normal;
 bool directional;
 // Rotate the same local pointing axis at calibration and at runtime.
 // Project onto the tangent plane at center. A local twist leaves this ray fixed.
 Vector3 Direction(Quaternion pose){
  var ray=Vector3.Transform(normal,Quaternion.Conjugate(center)*pose);
  return Vector3.Cross(normal,ray)/Math.Max(.25f,Vector3.Dot(normal,ray));
 }
 public static AirMouseMap Pointing(Rectangle bounds,IList<Quaternion> poses,Vector3? common=null){
  var map=Fit(bounds,poses);
  if(map==null)return null;
  if(common.HasValue)map=new AirMouseMap(bounds,poses,common);
  map.directional=true;
  for(int i=0;i<4;i++)
   map.corners[i]=i+1<poses.Count?map.Direction(poses[i+1]):-map.corners[i-2];
  for(int i=0;i<4;i++){
   var a=map.corners[i];var b=map.corners[(i+1)%4];
   if(!(a.Length()>.03f&&map.Area(a,b)>.1f*a.Length()*b.Length()))return null;
  }
  return map;
 }
 // New profiles learn a pointing direction perpendicular to the two wrist
 // sweeps. Tracking that ray removes twists around the pointing axis.
 readonly Vector3 forward,right,down;
 readonly float determinant;
 public int Horizontal=100,Vertical=100;
 // Which bud this profile was calibrated holding: 'L', 'R', or 0 for a
 // pre-0.17.1 profile that never said. Unspecified profiles are not applied.
 public char Bud;
 // Axis signs proven by the corner verification. -1 flips that axis so
 // pointing bottom-right always lands bottom-right.
 public int SignX=1,SignY=1;
 public string BudName{get{return BudLabel(Bud);}}
 public static string BudLabel(char bud){
  return bud=='L'?"Left AirPod":bud=='R'?"Right AirPod":"AirPod";
 }
 public static Point GuideTarget(Rectangle screen,int step){
  var p=Target(screen,0);
  if(step==1)p.X+=screen.Width/3;
  if(step==2)p.Y+=screen.Height/3;
  return p;
 }
 Vector3 Ray(Quaternion pose){
  return Vector3.Transform(forward,Quaternion.Conjugate(center)*pose);
 }
 AirMouseMap(Rectangle screen,Quaternion origin,Quaternion horizontal,Quaternion vertical){
  Screen=screen;center=origin;
  forward=Vector3.Normalize(Vector3.Cross(Delta(origin,horizontal),Delta(origin,vertical)));
  right=Ray(horizontal)-forward;down=Ray(vertical)-forward;
  determinant=Vector3.Dot(forward,Vector3.Cross(right,down));
 }
 public static AirMouseMap Aim(Rectangle screen,IList<Quaternion> points){
  if(points.Count!=3)return null;
  var m=new AirMouseMap(screen,points[0],points[1],points[2]);
  float x=m.right.Length(),y=m.down.Length();
  if(!(x>.035f&&y>.035f&&x<1.3f&&y<1.3f&&m.determinant>.3f*x*y))return null;
  return m;
 }
 static double Reach(double v){
  // Gentle center for fine aiming, increasing gain near the limits.
  return v*(.92+.32*Math.Min(1,Math.Abs(v)));
 }
 static readonly Vector2[] signs={new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};
 public readonly Rectangle Screen;
 public Point? Origin;
 public static int Margin(Rectangle screen){return Math.Min(48,Math.Min(screen.Width,screen.Height)/12);}
 public static Point Target(Rectangle screen,int step){
  if(step==0)return new Point(screen.Left+screen.Width/2,screen.Top+screen.Height/2);
  int m=Margin(screen);
  return new Point(signs[step-1].X<0?screen.Left+m:screen.Right-1-m,
                   signs[step-1].Y<0?screen.Top+m:screen.Bottom-1-m);
 }
 AirMouseMap(Rectangle screen,IList<Quaternion> points,Vector3? axis=null){
  Screen=screen;center=points[0];
  corners[0]=Delta(center,points[1]);corners[1]=Delta(center,points[2]);
  corners[2]=points.Count>3?Delta(center,points[3]):-corners[0];
  corners[3]=points.Count>4?Delta(center,points[4]):-corners[1];
  normal=axis??Vector3.Normalize(Vector3.Cross(corners[0]-corners[2],corners[1]-corners[3]));
 }
 float Area(Vector3 a,Vector3 b){return Vector3.Dot(normal,Vector3.Cross(a,b));}
 public static AirMouseMap Fit(Rectangle screen,IList<Quaternion> points){
  if(points.Count<3||points.Count>5)return null;
  var map=new AirMouseMap(screen,points);
  for(int i=0;i<4;i++){
   Vector3 a=map.corners[i],b=map.corners[(i+1)%4];
   // Reject collapsed, reversed or almost collinear sectors, including NaN.
   if(!(a.Length()>.025f&&a.Length()<.85f&&map.Area(a,b)>.14f*a.Length()*b.Length()))return null;
  }
  return map;
 }
 // Each adjacent pair and the center span one triangle. Extrapolate past the
 // inset targets to reach the outermost pixels, then clip to the virtual
 // desktop. Steering projects the result onto a visible monitor pixel.
 AirMouseMap[] panels;
 public static AirMouseMap Panels(Rectangle bounds,Rectangle[] screens,IList<Quaternion> poses,char bud){
  if(screens.Length==0||poses.Count!=5*screens.Length||(bud!='L'&&bud!='R'))return null;
  var maps=new AirMouseMap[screens.Length];
  for(int i=0;i<maps.Length;i++){
   if(!bounds.Contains(screens[i])||screens[i].Width<100||screens[i].Height<100)return null;
   maps[i]=Fit(screens[i],poses.Skip(i*5).Take(5).ToArray());
   if(maps[i]==null)return null;
  }
  // Use one grip axis so twisting cannot change the winning monitor.
  var axis=Vector3.Zero;
  foreach(var panel in maps)axis+=Vector3.Dot(panel.normal,maps[0].normal)<0?-panel.normal:panel.normal;
  axis=Vector3.Normalize(axis);
  var rays=new AirMouseMap[maps.Length];
  for(int i=0;i<maps.Length;i++){
   var local=poses.Skip(i*5).Take(5).ToArray();
   rays[i]=Pointing(screens[i],local,Vector3.Dot(maps[i].normal,axis)<0?-axis:axis);
  }
  return new AirMouseMap(bounds,poses){panels=rays.All(m=>m!=null)?rays:maps,Bud=bud};
 }
 // Compare the angular distance outside each panel's calibrated triangles.
 // Inside a panel, prefer the closest center if the measured regions overlap.
 double Score(Quaternion pose){
  var d=directional?Direction(pose):Delta(center,pose);
  for(int i=0;i<4;i++){
   int j=(i+1)%4;
   float a=Area(d,corners[j]),b=Area(corners[i],d);
   if(a<-.0000001f||b<-.0000001f)continue;
   float t=(a+b)/Area(corners[i],corners[j]);
   return Math.Max(0,t-1)*d.Length()+.05*d.Length()+.15*Math.Abs(Vector3.Dot(d,normal));
  }
  return double.MaxValue;
 }
 public Point Map(Quaternion pose){
  if(panels!=null){
   var best=panels[0];double score=best.Score(pose);
   for(int i=1;i<panels.Length;i++){
    double next=panels[i].Score(pose);
    if(next<score){score=next;best=panels[i];}
   }
   return best.Map(pose);
  }
  if(determinant>0){
   var offset=Ray(pose)-forward;
   double x=Vector3.Dot(forward,Vector3.Cross(offset,down))/determinant;
   double y=Vector3.Dot(forward,Vector3.Cross(right,offset))/determinant;
   return Pixel(Screen,Origin??Target(Screen,0),Reach(AirDirection.Sign*SignX*x*Horizontal/100),Reach(SignY*y*Vertical/100));
  }
  var d=directional?Direction(pose):Delta(center,pose);
  for(int i=0;i<4;i++){
   int j=(i+1)%4;
   float a=Area(d,corners[j]),b=Area(corners[i],d);
   if(a<-.0000001f||b<-.0000001f)continue;
   var v=(a*signs[i]+b*signs[j])/Area(corners[i],corners[j]);
   return Pixel(Screen,AirDirection.Sign*SignX*v.X,SignY*v.Y);
  }
  return Target(Screen,0);
 }
 public Point Map(double yaw,double pitch,double roll){return Map(Pose(yaw,pitch,roll));}
 public static Point Pixel(Rectangle screen,double x,double y){
  return Pixel(screen,Target(screen,0),x,y);
 }
 static Point Pixel(Rectangle screen,Point c,double x,double y){
  var edge=Target(screen,1);
  int px=c.X+(int)Math.Round(x*(x<0?c.X-edge.X:screen.Right-1-Margin(screen)-c.X));
  int py=c.Y+(int)Math.Round(y*(y<0?c.Y-edge.Y:screen.Bottom-1-Margin(screen)-c.Y));
  return new Point(Math.Max(screen.Left,Math.Min(screen.Right-1,px)),Math.Max(screen.Top,Math.Min(screen.Bottom-1,py)));
 }
 public static string Serialize(IList<Quaternion> points){
  return string.Join(",",points.SelectMany(q=>new[]{q.X,q.Y,q.Z,q.W}).Select(v=>v.ToString("R",CultureInfo.InvariantCulture)));
 }
 public static AirMouseMap Load(Rectangle screen,string data){
  if(data.StartsWith("targets1|"))return TargetGuide.Load(screen,data);
  var fields=data.Split('|');
  if(fields.Length!=1&&fields.Length!=3&&fields.Length!=6)return null;
  var parts=fields[0].Split(',');
  if(parts.Length!=20&&parts.Length!=12)return null;
  var points=new List<Quaternion>();
  for(int i=0;i<parts.Length;i+=4){
   var v=new float[4];
   for(int j=0;j<4;j++)
    if(!float.TryParse(parts[i+j],NumberStyles.Float,CultureInfo.InvariantCulture,out v[j]))return null;
   var q=new Quaternion(v[0],v[1],v[2],v[3]);
   if(!(Math.Abs(q.LengthSquared()-1)<.001f))return null;
   points.Add(Quaternion.Normalize(q));
  }
  AirMouseMap result=points.Count==5?Fit(screen,points):Aim(screen,points);
  if(result==null||fields.Length==1)return result;
  if(!int.TryParse(fields[1],out result.Horizontal)||!int.TryParse(fields[2],out result.Vertical)||
     result.Horizontal<50||result.Horizontal>200||result.Vertical<50||result.Vertical>200)return null;
  if(fields.Length==3)return result;
  if(fields[3]!="L"&&fields[3]!="R")return null;
  result.Bud=fields[3][0];
  if(!int.TryParse(fields[4],out result.SignX)||!int.TryParse(fields[5],out result.SignY)||
     (result.SignX!=1&&result.SignX!=-1)||(result.SignY!=1&&result.SignY!=-1))return null;
  return result;
 }
}

sealed class AirMouseFilter {
 public const double MinCutoffHz=1.1;   // smoothing at rest
 public const double Beta=0.006;        // cutoff gain per px/s of speed
 public const double DerivativeCutoffHz=1.0;
 public const double DeadbandPx=2.5;    // resting-hand drift guard
 double x,y,dx,dy;long last;bool seeded;
 public bool Seeded{get{return seeded;}}
 public double X{get{return x;}}
 public double Y{get{return y;}}
 public void Reset(){seeded=false;dx=dy=0;}
 public void Seed(double px,double py){x=px;y=py;dx=dy=0;seeded=true;last=-1;}
 static double Alpha(double cutoffHz,double dtSeconds){
  return 1.0-Math.Exp(-2*Math.PI*cutoffHz*dtSeconds);
 }
 public void Filter(long now,double targetX,double targetY,out double outX,out double outY){
  if(!seeded||last<0||now<last||now-last>500){Seed(targetX,targetY);last=now;outX=x;outY=y;return;}
  if(now==last){outX=x;outY=y;return;}
  double dt=Math.Max(1,Math.Min(100,now-last))/1000.0;last=now;
  double dist=Math.Sqrt((targetX-x)*(targetX-x)+(targetY-y)*(targetY-y));
  double speed=Math.Sqrt(dx*dx+dy*dy);
  if(dist<=DeadbandPx&&speed<40){dx*=0.8;dy*=0.8;outX=x;outY=y;return;}
  double aD=Alpha(DerivativeCutoffHz,dt);
  dx+=aD*((targetX-x)/dt-dx);dy+=aD*((targetY-y)/dt-dy);
  double cutoff=MinCutoffHz+Beta*Math.Sqrt(dx*dx+dy*dy);
  double a=Alpha(cutoff,dt);
  x+=(targetX-x)*a;y+=(targetY-y)*a;
  outX=x;outY=y;
 }
}

// Corner verification: point at each virtual-desktop corner and prove the
// mapped cursor lands in that corner's quadrant, bottom-right included.
// A consistently opposite axis is inverted and gets flipped, then the
// round runs again. Pure logic so tests can simulate every inversion.

#if AIRBRIDGE_TEST
static class AirMouseVerify {
 // targets/mapped order: top-left, top-right, bottom-right, bottom-left.
 // Returns true only when every quadrant is right and bottom-right is
 // within an eighth-desktop of its target. flipX/flipY report an axis
 // that landed opposite on at least three corners.
 public static bool Evaluate(Rectangle screen,Point[] targets,Point[] mapped,
   out bool flipX,out bool flipY){
  flipX=flipY=false;
  if(targets==null||mapped==null||targets.Length!=4||mapped.Length!=4)return false;
  var center=AirMouseMap.Target(screen,0);
  int deadX=Math.Max(8,screen.Width/16),deadY=Math.Max(8,screen.Height/16);
  int wrongX=0,wrongY=0;bool quadrants=true;
  for(int i=0;i<4;i++){
   int wantX=Math.Sign(targets[i].X-center.X),wantY=Math.Sign(targets[i].Y-center.Y);
   int dx=mapped[i].X-center.X,dy=mapped[i].Y-center.Y;
   if(Math.Abs(dx)<=deadX||Math.Sign(dx)!=wantX){quadrants=false;if(Math.Abs(dx)>deadX)wrongX++;}
   if(Math.Abs(dy)<=deadY||Math.Sign(dy)!=wantY){quadrants=false;if(Math.Abs(dy)>deadY)wrongY++;}
  }
  flipX=wrongX>=3;flipY=wrongY>=3;
  if(flipX||flipY||!quadrants)return false;
  return Math.Abs(mapped[2].X-targets[2].X)<=screen.Width/8&&
         Math.Abs(mapped[2].Y-targets[2].Y)<=screen.Height/8;
 }
}

// Only moves the pointer. Click detection and normal steering never receive
// calibration packets. Phases: 0 choose bud, 1 wrist poses, 2 aim and
// sensitivity, 3 corner verification, 4 verified and ready to save.
sealed class AirMouseCalibration {
 // Capture window and tremor tolerance: a natural pinch grip is never
 // statue-still, so poses are a robust average of the last ~450 ms and
 // only a real move (not tremor) is rejected.
 public const long CaptureWindowMs=450;
 public const double MaxSpread=0.055; // RMS pose delta, ~6 degrees
 readonly ICursorSink sink;
 readonly Rectangle screen;
 readonly CursorBounds[] displays;
 readonly Queue<Tuple<long,Quaternion>> recent=new Queue<Tuple<long,Quaternion>>();
 readonly List<Quaternion> points=new List<Quaternion>();
 readonly Point[] verifyMapped=new Point[4];
 Quaternion? initial;
 // Preview baseline: averaged over a short settle after bud choice or
 // restart, never a single first sample taken while picking the bud up.
 // Auto-recenters if the preview ring saturates at an edge, so a bad
 // starting orientation cannot pin the ring in a corner.
 Quaternion? previewBase;
 Quaternion settleSum;int settleCount;long settleStart=-1;
 long saturatedSince=-1;
 readonly AirMouseFilter filter=new AirMouseFilter();
 AirMouseMap map;
 long last=-1000;
 public double LastYaw,LastPitch,LastRoll;
 public bool HasMotion;
 public Point CursorPoint {get;private set;}
 public int Step {get{return points.Count;}}
 public int Phase {get;private set;}
 public char Bud {get;private set;}
 public string BudName {get{return AirMouseMap.BudLabel(Bud);}}
 public int VerifyStep {get;private set;}
 // True when recent samples are steady enough that Space will capture.
 public bool Steady {get;private set;}
 public double Spread {get;private set;}
 public string Note {get;private set;}
 public Point VerifyTarget {get{return AirMouseMap.Target(screen,VerifyStep+1);}}
 public string Data {get{return AirMouseMap.Serialize(points)+(map==null?"":"|"+map.Horizontal+"|"+map.Vertical+"|"+(Bud==0?"-":Bud.ToString())+"|"+map.SignX+"|"+map.SignY);}}
 public string Sensitivity {get{return "← / →   Horizontal "+map.Horizontal+"%       ↓ / ↑   Vertical "+map.Vertical+"%";}}
 public void Adjust(int x,int y){
  if(map==null||Phase!=2)return;
  map.Horizontal=Math.Max(50,Math.Min(200,map.Horizontal+x));
  map.Vertical=Math.Max(50,Math.Min(200,map.Vertical+y));
 }
 public AirMouseCalibration(Rectangle bounds,ICursorSink cursor):this(bounds,cursor,null){}
 // bounds is the virtual desktop. displays are the physical monitors inside
 // it; the preview ring is projected onto visible pixels across the gaps,
 // exactly where steering will put the real cursor.
 public AirMouseCalibration(Rectangle bounds,ICursorSink cursor,Rectangle[] monitors){
  screen=bounds;sink=cursor;
  displays=monitors==null?null:Array.ConvertAll(monitors,
   m=>new CursorBounds(m.Left,m.Top,m.Width,m.Height));
  Restart();
 }
 public void Restart(){
  points.Clear();recent.Clear();initial=null;map=null;last=-1000;
  Phase=0;Bud=(char)0;VerifyStep=0;Note=null;HasMotion=false;Steady=false;Spread=0;filter.Reset();
  ResetPreview();
  CursorPoint=AirMouseMap.Target(screen,0);
 }
 void ResetPreview(){
  previewBase=null;settleSum=new Quaternion();settleCount=0;
  settleStart=-1;saturatedSince=-1;
 }
 public bool ChooseBud(char bud){
  if(Phase!=0||(bud!='L'&&bud!='R'))return false;
  Bud=bud;Phase=1;recent.Clear();ResetPreview();
  Note="Calibrating the "+BudName+".";
  return true;
 }
 public bool Fresh(long now){return now>=last&&now-last<=180;}
 public void Sample(long now,double yaw,double pitch,double roll){
  if(!(Math.Abs(yaw)<=360&&Math.Abs(pitch)<=360&&Math.Abs(roll)<=360))return;
  var q=AirMouseMap.Pose(yaw,pitch,roll);
  LastYaw=yaw;LastPitch=pitch;LastRoll=roll;HasMotion=true;
  if(!Fresh(now))recent.Clear();
  if(!initial.HasValue)initial=q;
  // Settle: average the first ~300 ms of fresh samples into the preview
  // baseline. Ring rests at center while settling.
  if(map==null&&!previewBase.HasValue){
   if(settleStart<0||now-settleStart>1000){settleStart=now;settleSum=new Quaternion();settleCount=0;}
   // Skip the first 100 ms: that sample may be mid-pickup.
   if(now-settleStart>=100){
    settleSum+=settleCount>0&&Quaternion.Dot(settleSum,q)<0?-q:q;settleCount++;
   }
   if(now-settleStart>=300&&settleCount>=4)
    previewBase=Quaternion.Normalize(settleSum);
  }
  while(recent.Count>0&&now-recent.Peek().Item1>CaptureWindowMs)recent.Dequeue();
  recent.Enqueue(Tuple.Create(now,q));
  Point aim;
  if(map!=null)aim=map.Map(q);
  else if(!previewBase.HasValue)aim=AirMouseMap.Target(screen,0);
  else{
   // Use the measured horizontal axis as soon as it is available.
   // Soft gains: a comfortable wrist turn moves the ring about halfway
   // from center to edge instead of slamming a corner.
   var d=AirMouseMap.Delta(previewBase.Value,q);
   // No vertical preview until the down pose is captured: in a tilted
   // pinch the raw pitch sign can read inverted, and showing it makes
   // the user compensate and capture an upside-down pose. The map
   // learns vertical from the down pose itself.
   double x=(d.X+d.Y)*4,y=0;
   if(Step==2){
    var axis=AirMouseMap.Delta(points[0],points[1]);
    x=Vector3.Dot(d,axis)/axis.LengthSquared();
   }
   // Saturated at an edge for over 2.5 s in bud/wrist phases means the
   // baseline orientation was wrong; recenter on the current pose.
   if(Math.Abs(x)>.98||Math.Abs(y)>.98){
    if(saturatedSince<0)saturatedSince=now;
    else if(now-saturatedSince>2500){
     previewBase=q;saturatedSince=-1;x=0;y=0;
     Note="Preview recentered. Aim at center and capture.";
    }
   }else saturatedSince=-1;
   aim=AirMouseMap.Pixel(screen,x,y);
  }
  if(!Fresh(now))filter.Reset();
  last=now;
  double fx,fy;filter.Filter(now,aim.X,aim.Y,out fx,out fy);
  CursorPoint=new Point((int)Math.Round(fx),(int)Math.Round(fy));
  UpdateSteady(now);
  if(displays!=null){
   int px=CursorPoint.X,py=CursorPoint.Y;
   HeadMouseController.Project(displays,ref px,ref py);
   CursorPoint=new Point(px,py);
  }
  sink.MoveTo(CursorPoint.X,CursorPoint.Y);
 }
 // Robust pose average over the capture window: two passes, second
 // pass drops outlier samples, so tremor averages out instead of
 // rejecting the capture. Spread is RMS delta from the mean.
 Quaternion RobustAverage(out double spread,out long spanMs){
  spread=0;spanMs=0;
  // Settled suffix: samples since the last big move, so the previous
  // pose never contaminates this one. Falls back to the whole window
  // (which then reads as unsteady) if the suffix is too short.
  var all=new List<Tuple<long,Quaternion>>(recent);
  var newest=all[all.Count-1].Item2;
  int start=all.Count-1;
  while(start>0&&AirMouseMap.Delta(newest,all[start-1].Item2).Length()<=0.09f)start--;
  if(all.Count-start<5||all[all.Count-1].Item1-all[start].Item1<180)start=0;
  var first=all[start].Item2;
  Quaternion sum=new Quaternion();int n=0;
  for(int i=start;i<all.Count;i++){
   var q=all[i].Item2;
   sum+=Quaternion.Dot(first,q)<0?-q:q;n++;
  }
  var mean=Quaternion.Normalize(sum);
  sum=new Quaternion();int kept=0;double squares=0;
  for(int i=start;i<all.Count;i++){
   var q=all[i].Item2;
   double d=AirMouseMap.Delta(mean,q).Length();
   if(d>0.09&&n>6)continue; // outlier: a flinch, not the pose
   sum+=Quaternion.Dot(mean,q)<0?-q:q;kept++;squares+=d*d;
  }
  spread=kept>0?Math.Sqrt(squares/kept):0;
  spanMs=all[all.Count-1].Item1-all[start].Item1;
  return kept>0?Quaternion.Normalize(sum):mean;
 }
 void UpdateSteady(long now){
  Steady=false;Spread=0;
  if(!Fresh(now)||recent.Count<5)return;
  double spread;long span;RobustAverage(out spread,out span);Spread=spread;
  Steady=span>=180&&spread<=MaxSpread;
 }
 string Average(long now,out Quaternion pose){
  pose=Quaternion.Identity;
  if(!Fresh(now))return "Waiting for AirPods motion";
  if(recent.Count<5)return "Hold steady for a moment and try again";
  double spread;long span;pose=RobustAverage(out spread,out span);Spread=spread;
  if(span<180)return "Hold steady for a moment and try again";
  if(spread>MaxSpread)return "Almost \u2014 hold still a moment, tremor is fine";
  return null;
 }
 public string Capture(long now){
  if(Phase==0)return "Choose the Left or Right AirPod first";
  if(Phase==4)return Fresh(now)?null:"Waiting for AirPods motion";
  if(Phase==2){
   if(!Fresh(now))return "Waiting for AirPods motion";
   Phase=3;VerifyStep=0;recent.Clear();
   Note="Point AT each corner like a remote. Ignore the ring.";
   return null;
  }
  Quaternion next;
  string error=Average(now,out next);
  if(error!=null)return error;
  if(Phase==3){
   verifyMapped[VerifyStep]=map.Map(next);
   VerifyStep++;recent.Clear();
   if(VerifyStep<4)return null;
   var targets=new Point[4];
   for(int i=0;i<4;i++)targets[i]=AirMouseMap.Target(screen,i+1);
   bool flipX,flipY;
   if(AirMouseVerify.Evaluate(screen,targets,verifyMapped,out flipX,out flipY)){
    Phase=4;Note="Verified: bottom-right pointing lands bottom-right.";
    return null;
   }
   VerifyStep=0;
   if(flipX||flipY){
    if(flipX)map.SignX=-map.SignX;
    if(flipY)map.SignY=-map.SignY;
    Note="That axis was inverted, so it is flipped. Point at the corners again.";
    return null;
   }
   return "A corner landed in the wrong region. Point at each corner again.";
  }
  if(points.Any(p=>AirMouseMap.Delta(p,next).Length()<=.018f))return "Aim farther from the previous points";
  if(Step==1&&AirMouseMap.Delta(points[0],next).Length()>.65f)return "Use a smaller turn to the right";
  points.Add(next);
  if(Step==1){previewBase=next;saturatedSince=-1;}
  if(Step>=3){
   var fit=AirMouseMap.Aim(screen,points);
   if(fit==null){points.RemoveAt(Step-1);return "Point down from center. Keep the same pinch grip or press Backspace to restart.";}
   fit.Bud=Bud;map=fit;Phase=2;
  }
  recent.Clear();
  return null;
 }
}

#endif
