// Adapted from MousePods calibration.py, Copyright 2026 Matteo Gaudioso.
// Apache-2.0. See MousePods/LICENSE and MousePods/NOTICE.
// Changes: C# port for multi-monitor targets, quaternion angular diameter instead
// of per-axis ranges, bounded sampling, packet gap reset and explicit review.
using System;
using System.Collections.Generic;
using System.Numerics;

sealed class MousePodsHold {
 const int HoldMs=2000;
 static readonly double MinDot=Math.Cos(1.5*Math.PI/360);
 readonly Queue<Tuple<long,Quaternion>> window=new Queue<Tuple<long,Quaternion>>();
 long last;
 public int Percent {get;private set;}
 public void Reset(){window.Clear();Percent=0;}
 public bool Feed(long now,Quaternion pose){
  if(window.Count>0&&(now<last||now-last>180))Reset();
  // Drop through the last incompatible sample. Absolute dot handles q and -q.
  long discard=-1;
  foreach(var item in window)
   if(Math.Abs(Quaternion.Dot(item.Item2,pose))<=MinDot)discard=item.Item1;
  while(window.Count>0&&window.Peek().Item1<=discard)window.Dequeue();
  if(window.Count==0||now-last>=10){
   window.Enqueue(Tuple.Create(now,pose));
   last=now;
  }
  Percent=(int)Math.Min(100,(now-window.Peek().Item1)*100/HoldMs);
  if(Percent<100)return false;
  Reset();
  return true;
 }
}
