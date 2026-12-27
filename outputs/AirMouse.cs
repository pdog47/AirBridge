using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Numerics;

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
 static readonly Vector2[] signs={new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};
 public readonly Rectangle Screen;
 public static int Margin(Rectangle screen){return Math.Min(48,Math.Min(screen.Width,screen.Height)/12);}
 public static Point Target(Rectangle screen,int step){
  if(step==0)return new Point(screen.Left+screen.Width/2,screen.Top+screen.Height/2);
  int m=Margin(screen);
  return new Point(signs[step-1].X<0?screen.Left+m:screen.Right-1-m,
                   signs[step-1].Y<0?screen.Top+m:screen.Bottom-1-m);
 }
 AirMouseMap(Rectangle screen,IList<Quaternion> points){
  Screen=screen;center=points[0];
  corners[0]=Delta(center,points[1]);corners[1]=Delta(center,points[2]);
  corners[2]=points.Count>3?Delta(center,points[3]):-corners[0];
  corners[3]=points.Count>4?Delta(center,points[4]):-corners[1];
  normal=Vector3.Normalize(Vector3.Cross(corners[0]-corners[2],corners[1]-corners[3]));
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
 // inset targets to reach the outermost pixels, then clip to this monitor.
 public Point Map(Quaternion pose){
  var d=Delta(center,pose);
  for(int i=0;i<4;i++){
   int j=(i+1)%4;
   float a=Area(d,corners[j]),b=Area(corners[i],d);
   if(a<-.0000001f||b<-.0000001f)continue;
   var v=(a*signs[i]+b*signs[j])/Area(corners[i],corners[j]);
   return Pixel(Screen,v.X,v.Y);
  }
  return Target(Screen,0);
 }
 public Point Map(double yaw,double pitch,double roll){return Map(Pose(yaw,pitch,roll));}
 public static Point Pixel(Rectangle screen,double x,double y){
  var c=Target(screen,0);
  var edge=Target(screen,1);
  int px=c.X+(int)Math.Round(x*(x<0?c.X-edge.X:screen.Right-1-Margin(screen)-c.X));
  int py=c.Y+(int)Math.Round(y*(y<0?c.Y-edge.Y:screen.Bottom-1-Margin(screen)-c.Y));
  return new Point(Math.Max(screen.Left,Math.Min(screen.Right-1,px)),Math.Max(screen.Top,Math.Min(screen.Bottom-1,py)));
 }
 public static string Serialize(IList<Quaternion> points){
  return string.Join(",",points.SelectMany(q=>new[]{q.X,q.Y,q.Z,q.W}).Select(v=>v.ToString("R",CultureInfo.InvariantCulture)));
 }
 public static AirMouseMap Load(Rectangle screen,string data){
  var parts=data.Split(',');
  if(parts.Length!=20)return null;
  var points=new List<Quaternion>();
  for(int i=0;i<20;i+=4){
   var v=new float[4];
   for(int j=0;j<4;j++)
    if(!float.TryParse(parts[i+j],NumberStyles.Float,CultureInfo.InvariantCulture,out v[j]))return null;
   var q=new Quaternion(v[0],v[1],v[2],v[3]);
   if(!(Math.Abs(q.LengthSquared()-1)<.001f))return null;
   points.Add(Quaternion.Normalize(q));
  }
  return Fit(screen,points);
 }
}

// Only moves the pointer. Click detection and normal steering never receive
// calibration packets. Keep collecting while the user tests the completed fit.
sealed class AirMouseCalibration {
 readonly ICursorSink sink;
 readonly Rectangle screen;
 readonly Queue<Tuple<long,Quaternion>> recent=new Queue<Tuple<long,Quaternion>>();
 readonly List<Quaternion> points=new List<Quaternion>();
 Quaternion? initial;
 AirMouseMap map;
 long last=-1000;
 public Point CursorPoint {get;private set;}
 public int Step {get{return points.Count;}}
 public string Data {get{return AirMouseMap.Serialize(points);}}
 public AirMouseCalibration(Rectangle bounds,ICursorSink cursor){
  screen=bounds;sink=cursor;Restart();
 }
 public void Restart(){
  points.Clear();recent.Clear();initial=null;map=null;last=-1000;
  CursorPoint=AirMouseMap.Target(screen,0);
 }
 public bool Fresh(long now){return now>=last&&now-last<=180;}
 public void Sample(long now,double yaw,double pitch,double roll){
  if(!(Math.Abs(yaw)<=360&&Math.Abs(pitch)<=360&&Math.Abs(roll)<=360))return;
  var q=AirMouseMap.Pose(yaw,pitch,roll);
  if(!Fresh(now))recent.Clear();
  if(!initial.HasValue)initial=q;
  while(recent.Count>0&&now-recent.Peek().Item1>220)recent.Dequeue();
  recent.Enqueue(Tuple.Create(now,q));
  Point aim;
  if(map!=null)aim=map.Map(q);
  else{
   // Until both top corners are known, estimate with the usual WPods axes.
   var d=AirMouseMap.Delta(Step==0?initial.Value:points[0],q);
   aim=AirMouseMap.Pixel(screen,(d.X+d.Y)*5,d.Z*9);
  }
  double alpha=Fresh(now)?1-Math.Exp(-(now-last)/32.0):1;
  last=now;
  CursorPoint=new Point((int)Math.Round(CursorPoint.X+(aim.X-CursorPoint.X)*alpha),
                        (int)Math.Round(CursorPoint.Y+(aim.Y-CursorPoint.Y)*alpha));
  sink.MoveTo(CursorPoint.X,CursorPoint.Y);
 }
 public string Capture(long now){
  if(!Fresh(now))return "Waiting for AirPods motion";
  if(Step==5)return null;
  if(recent.Count<4||now-recent.Peek().Item1<120)return "Hold steady for a moment and try again";
  var first=recent.Peek().Item2;
  Quaternion sum=new Quaternion();
  foreach(var sample in recent){
   var q=sample.Item2;
   if(AirMouseMap.Delta(first,q).Length()>.025f)return "Hold the AirPod still and try again";
   sum+=Quaternion.Dot(first,q)<0?-q:q;
  }
  var next=Quaternion.Normalize(sum);
  if(points.Any(p=>AirMouseMap.Delta(p,next).Length()<=.025f))return "Aim farther from the previous points";
  points.Add(next);
  if(Step>=3){
   var fit=AirMouseMap.Fit(screen,points);
   if(fit==null){points.RemoveAt(Step-1);return "Aim at the highlighted corner again or press R to restart";}
   map=fit;
  }
  recent.Clear();
  return null;
 }
}
