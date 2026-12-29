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
 public bool Learned {get{return Map!=null||partialMap!=null;}}
 public bool HasPreview {get{return Learned||previous.HasValue;}}
 public double Yaw,Pitch,Roll;
 public bool FlipEarlyY=true,FlipEarlyX=true;
 public void FlipHorizontal(){
  ResetHold();
  if(Map==null){if(!Learned){FlipEarlyX=!FlipEarlyX;RecenterPreview();}return;}
  // Swap left and right corner assignments within each panel, including saved data.
  var swapped=poses.ToArray();
  for(int i=0;i<Count;i+=5){
   swapped[i+1]=poses[i+2];swapped[i+2]=poses[i+1];
   swapped[i+3]=poses[i+4];swapped[i+4]=poses[i+3];
  }
  var fit=AirMouseMap.Panels(desktop,Screens,swapped,Bud);
  if(fit==null)return;
  poses.Clear();poses.AddRange(swapped);Map=fit;
  Preview=Map.Map(Yaw,Pitch,Roll);
 }
 public bool AutoHold {get;private set;}
 public int HoldPercent {get;private set;}
 long stillSince=-1;
 Quaternion anchor;
 readonly MousePodsHold precise=new MousePodsHold();
 public bool Precision {get;private set;}
 public void ToggleHold(bool precision=false){
  AutoHold=!AutoHold||Precision!=precision;
  Precision=AutoHold&&precision;
  ResetHold();
 }
 public void ResetHold(){precise.Reset();stillSince=-1;HoldPercent=0;}
 void TrackHold(long now,Quaternion q){
  if(!AutoHold||Map!=null)return;
  // Stay disarmed near the last pose. Each new target needs separate movement.
  if(Count>0&&AirMouseMap.Delta(poses.Last(),q).Length()<.025f){ResetHold();return;}
  if(Precision){HoldPercent=precise.Feed(now,q)?100:precise.Percent;return;}
  if(stillSince<0||AirMouseMap.Delta(anchor,q).Length()>.018f){
   anchor=q;stillSince=now;
  }
  HoldPercent=(int)Math.Min(100,(now-stillSince)/14);
 }

 // Until we know the center and two independent corner directions, show
 // relative motion only. This state must never participate in the fit.
 Quaternion? previous;
 double previewX,previewY;
 readonly AirMouseFilter previewFilter=new AirMouseFilter();
 public void RecenterPreview(){
  if(Learned)return;
  previous=null;previewX=previewY=0;previewFilter.Reset();
  Preview=AirMouseMap.Target(Screens[Count/5],0);
 }
 void RelativePreview(long now,Quaternion q){
  var bounds=Screens[Count/5];
  if(previous.HasValue){
   // Signed quaternion increments stay continuous at the Euler wrap.
   // Include roll so a tilted grip gets feedback even on a single-axis turn.
   // Limit the accumulated position, so reversing from an edge responds immediately.
   var d=AirMouseMap.Delta(previous.Value,q);
   previewX=Math.Max(-1,Math.Min(1,previewX+(FlipEarlyX?-6:6)*(d.Y+.5*d.X)));
   previewY=Math.Max(-1,Math.Min(1,previewY+(FlipEarlyY?-8:8)*(d.Z-.5*d.X)));
  }
  previous=q;
  var p=AirMouseMap.Pixel(bounds,previewX,previewY);
  double x,y;
  previewFilter.Filter(now,p.X,p.Y,out x,out y);
  Preview=new Point((int)Math.Round(x),(int)Math.Round(y));
 }
 void RefreshPreview(){
  partialMap=null;
  int step=Count%5;
  if(step>=3)partialMap=AirMouseMap.Fit(Screens[Count/5],poses.Skip(Count-step).ToArray());
  if(Learned){
   Preview=(Map??partialMap).Map(poses.Last());
   previous=null;
  }else if(step==0||step==1||!previous.HasValue){
   RecenterPreview();
   if(step==1)previous=poses.Last();
  }
 }
 public TargetGuide(Rectangle bounds,Rectangle[] screens){desktop=bounds;Screens=screens;}
 public bool Fresh(long now){return now>=last&&now-last<=200;}
 public void Sample(long now,double y,double p,double r){
  if(!(Math.Abs(y)<=360&&Math.Abs(p)<=360&&Math.Abs(r)<=360)){ResetHold();return;}
  if(!Fresh(now)){samples.Clear();RecenterPreview();ResetHold();}
  last=now;Yaw=y;Pitch=p;Roll=r;
  var q=AirMouseMap.Pose(y,p,r);
  while(samples.Count>0&&now-samples.Peek().Item1>330)samples.Dequeue();
  samples.Enqueue(Tuple.Create(now,q));
  TrackHold(now,q);
  if(Learned)Preview=(Map??partialMap).Map(q);
  else RelativePreview(now,q);
 }
 public void Undo(){
  ResetHold();
  if(Count>0)poses.RemoveAt(Count-1);else Bud=(char)0;
  Map=null;samples.Clear();RefreshPreview();
 }
 public string Capture(long now){
  ResetHold();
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
