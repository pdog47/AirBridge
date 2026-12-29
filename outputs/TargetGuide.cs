using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;

sealed class TargetGuide {
 readonly Rectangle desktop;
 public readonly Rectangle[] Screens;
 readonly List<Quaternion> poses=new List<Quaternion>();
 readonly Queue<Tuple<long,Quaternion>> samples=new Queue<Tuple<long,Quaternion>>();
 long last=-1000;
 public char Bud;
 public int Count {get{return poses.Count;}}
 public AirMouseMap Map {get;private set;}
 public Point Preview;
 AirMouseMap partialMap;
 public bool HasPreview {get{return Map!=null||partialMap!=null;}}
 public double MotionDegrees,Yaw,Pitch,Roll;
 Quaternion? reference;
 void RefreshPreview(){
  partialMap=null;reference=null;
  int step=Count%5;
  if(step>=3)partialMap=AirMouseMap.Fit(Screens[Count/5],poses.Skip(Count-step).ToArray());
  if(partialMap!=null)Preview=partialMap.Map(poses.Last());
 }
 public TargetGuide(Rectangle bounds,Rectangle[] screens){desktop=bounds;Screens=screens;}
 public bool Fresh(long now){return now>=last&&now-last<=200;}
 public void Sample(long now,double y,double p,double r){
  if(!(Math.Abs(y)<=360&&Math.Abs(p)<=360&&Math.Abs(r)<=360))return;
  if(!Fresh(now))samples.Clear();
  last=now;Yaw=y;Pitch=p;Roll=r;
  var q=AirMouseMap.Pose(y,p,r);
  while(samples.Count>0&&now-samples.Peek().Item1>330)samples.Dequeue();
  samples.Enqueue(Tuple.Create(now,q));
  if(!reference.HasValue)reference=q;
  MotionDegrees=360/Math.PI*Math.Asin(Math.Min(1,AirMouseMap.Delta(reference.Value,q).Length()));
  if(HasPreview)Preview=(Map??partialMap).Map(q);
 }
 public void Undo(){
  if(Count>0)poses.RemoveAt(Count-1);else Bud=(char)0;
  Map=null;samples.Clear();RefreshPreview();
 }
 public string Capture(long now){
  if(Map!=null||Count>=Screens.Length*5)return "Review your aim.";
  if(!Fresh(now))return "Waiting for motion. Check the tracker.";
  // Average the stable lead-in, excluding the last instant of pinch motion.
  var window=samples.Where(t=>now-t.Item1>=45&&now-t.Item1<=300).ToArray();
  if(window.Length<4||window.Last().Item1-window[0].Item1<100)return "Hold aim briefly, then squeeze again.";
  Quaternion sum=new Quaternion(),first=window[0].Item2;
  foreach(var t in window){
   if(AirMouseMap.Delta(first,t.Item2).Length()>.035f)return "Hold still for a moment and squeeze again.";
   sum+=Quaternion.Dot(first,t.Item2)<0?-t.Item2:t.Item2;
  }
  var q=Quaternion.Normalize(sum);
  if(poses.Any(v=>AirMouseMap.Delta(v,q).Length()<.006f))return "Same aim detected. Point at the new gold target.";
  poses.Add(q);
  if(Count%5==0&&AirMouseMap.Fit(Screens[Count/5-1],poses.Skip(Count-5).ToArray())==null){
   poses.RemoveRange(Count-5,5);samples.Clear();RefreshPreview();
   return "Corners did not line up. Repeat this screen from center.";
  }
  if(Count==Screens.Length*5){
   Map=AirMouseMap.Panels(desktop,Screens,poses,Bud);
   Preview=Map.Map(q);
  }
  RefreshPreview();samples.Clear();return null;
 }
 public string Data {get{
  return "targets1|"+Bud+"|"+string.Join(";",Screens.Select(s=>string.Join(",",s.X,s.Y,s.Width,s.Height)))+"|"+AirMouseMap.Serialize(poses);
 }}
 public static AirMouseMap Load(Rectangle bounds,string data){
  var f=data.Split('|');
  if(f.Length!=4||f[1].Length!=1)return null;
  var poses=new List<Quaternion>();var screens=new List<Rectangle>();
  var values=f[3].Split(',');
  foreach(var box in f[2].Split(';')){
   var parts=box.Split(',');int[] v=new int[4];
   if(parts.Length!=4)return null;
   for(int j=0;j<4;j++)if(!int.TryParse(parts[j],out v[j]))return null;
   screens.Add(new Rectangle(v[0],v[1],v[2],v[3]));
  }
  if(values.Length!=screens.Count*20)return null;
  for(int i=0;i<values.Length;i+=4){
   float[] v=new float[4];
   for(int j=0;j<4;j++)if(!float.TryParse(values[i+j],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v[j]))return null;
   var q=new Quaternion(v[0],v[1],v[2],v[3]);
   if(!(Math.Abs(q.LengthSquared()-1)<.001))return null;
   poses.Add(Quaternion.Normalize(q));
  }
  return AirMouseMap.Panels(bounds,screens.ToArray(),poses,f[1][0]);
 }
}
