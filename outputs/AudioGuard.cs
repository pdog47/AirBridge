using System;
using System.Collections.Generic;
using System.Windows.Forms;

// Air Mouse must not steal audio. While Air Mouse mode is selected,
// calibrating, or steering, snapshot the default render endpoint for every
// role before the AirPods connection can claim it. If the default later
// switches to an AirPods endpoint, put the snapshot back. A deliberate
// change to any other device is adopted as the new snapshot, never fought.
// If the snapshot already is AirPods, leave it alone. Per-app routing
// (Stremio pinned to speakers) is untouched; this only guards the system
// default render endpoint.
static class AudioGuardDecider {
 // Returns the endpoint id to restore, or null to leave the default alone.
 public static string Restore(string snapshot,bool snapshotAirPods,string current,bool currentAirPods){
  if(string.IsNullOrEmpty(snapshot)||snapshotAirPods)return null;
  if(string.IsNullOrEmpty(current)||current==snapshot)return null;
  return currentAirPods?snapshot:null;
 }
 // A non-AirPods default the user picked on purpose becomes the snapshot,
 // so a later AirPods steal restores to the user's newest choice.
 public static bool Adopt(string snapshot,string current,bool currentAirPods){
  return !string.IsNullOrEmpty(current)&&current!=snapshot&&!currentAirPods;
 }
 public static bool IsAirPods(string id,Dictionary<string,string> names){
  string name;
  return id!=null&&names!=null&&names.TryGetValue(id,out name)&&name!=null&&
   name.IndexOf("airpods",StringComparison.OrdinalIgnoreCase)>=0;
 }
}

static class AudioGuard {
 static readonly Timer timer=new Timer{Interval=250};
 static readonly string[] snapshot=new string[3];
 static readonly bool[] snapshotAirPods=new bool[3];
 static int refs;
 static AudioGuard(){timer.Tick+=(s,e)=>Poll();}
 // Refcounted: mode selection, calibration and steering can nest. The
 // snapshot is taken on the first Start, before connection can switch it.
 public static void Start(){
#if AIRBRIDGE_TEST
  refs++;
#else
  if(refs++>0)return;
  try{
   var names=Audio.List(0);
   for(int r=0;r<3;r++){
    snapshot[r]=Audio.Current(0,r);
    snapshotAirPods[r]=AudioGuardDecider.IsAirPods(snapshot[r],names);
   }
  }catch(Exception){}
  timer.Start();
#endif
 }
 public static void Stop(){
  if(refs>0)refs--;
#if !AIRBRIDGE_TEST
  if(refs==0)timer.Stop();
#endif
 }
 static void Poll(){
  try{
   var names=Audio.List(0);
   for(int r=0;r<3;r++){
    string current=Audio.Current(0,r);
    bool currentAirPods=AudioGuardDecider.IsAirPods(current,names);
    string restore=AudioGuardDecider.Restore(snapshot[r],snapshotAirPods[r],current,currentAirPods);
    if(restore!=null){try{Audio.Set(restore,r);}catch(Exception){}}
    else if(AudioGuardDecider.Adopt(snapshot[r],current,currentAirPods)){
     snapshot[r]=current;snapshotAirPods[r]=false;
    }
   }
  }catch(Exception){}
 }
}
