using System;

// Listen-mode policy only. No COM, registry, or endpoint changes.
// Battery.Ears, SensorTick's 1200 ms settle, and the 90 s stale mark stay where they are.
enum BudListen { Both, SoloLeft, SoloRight }
enum BudMic { KeepDefault, AirPods }
enum BudRender { Leave, Hold, UseStereo }
enum BudCapture { Leave, UseAirPods }

class BudDevice {
 public string Id, Name;
 public bool Playback, Active, AirPods, HandsFree;
}

class BudInput {
 public bool SetMode, SetMic, SetAuto, SetMono, SessionActive, UnsolicitedSpill;
 public bool WearKnown, WearStable, Auto, Mono;
 public BudListen Mode;
 public BudMic Mic;
 public int Wear;
 public string RenderNow, CaptureNow;
 public BudDevice[] Devices;
}

class BudState {
 public BudListen Mode, ChosenSolo;
 public BudMic Mic;
 public bool Ready, HasSolo, Auto, WantMono, Latch;
 public int LatchWear;
}

struct EarBits {
 public int Count;
 public bool First, Second, SideKnown;
}

class BudPlan {
 public BudListen Mode;
 public bool ModeChanged, HandsFreeMic, MonoApplied;
 public BudRender Render;
 public BudCapture Capture;
 public string RenderId, CaptureId, Why, MonoNote, Note;
}

static class BudModes {
 public const int DebounceMs=1200;
 public const int StaleSeconds=90;

 public static bool Settled(DateTime changedUtc,DateTime nowUtc){
  return (nowUtc-changedUtc).TotalMilliseconds>=DebounceMs;
 }
 public static bool Fresh(DateTime seenUtc,DateTime nowUtc,bool haveCount){
  if(!haveCount)return false;
  return (nowUtc-seenUtc).TotalSeconds<=StaleSeconds;
 }
 // Same sum as Battery.Ears. Which bit is left is not verified, so SideKnown stays false.
 public static EarBits Bits(int status){
  var b=new EarBits();
  b.First=((status>>1)&1)==1;
  b.Second=((status>>3)&1)==1;
  b.Count=(b.First?1:0)+(b.Second?1:0);
  b.SideKnown=false;
  return b;
 }
 public static string Label(BudListen mode){
  if(mode==BudListen.SoloLeft)return "Left only";
  if(mode==BudListen.SoloRight)return "Right only";
  return "Both";
 }

 public static BudPlan Decide(BudState state,BudInput input){
  if(state==null)throw new ArgumentNullException("state");
  if(input==null)input=new BudInput();
  if(!state.Ready){
   state.Mode=BudListen.Both;
   state.Mic=BudMic.KeepDefault;
   state.LatchWear=-2;
   state.Ready=true;
  }
  BudListen before=state.Mode;
  if(input.SetAuto)state.Auto=input.Auto;
  if(input.SetMic)state.Mic=input.Mic;
  if(input.SetMono)state.WantMono=input.Mono;
  string why="explicit";
  if(input.SetMode){
   state.Mode=input.Mode;
   state.Latch=true;
   state.LatchWear=KnownCount(input)?input.Wear:-2;
   if(input.Mode==BudListen.SoloLeft||input.Mode==BudListen.SoloRight){
    state.ChosenSolo=input.Mode;
    state.HasSolo=true;
   }
   why="explicit "+Label(state.Mode);
  }else if(state.Auto&&input.WearKnown&&input.WearStable&&input.Wear>=0&&input.Wear<=2){
   if(state.Latch&&state.LatchWear==-2){
    state.LatchWear=input.Wear;
    why="wear settled; holding the explicit mode";
   }else if(!state.Latch||input.Wear!=state.LatchWear){
    if(input.Wear==2){state.Mode=BudListen.Both;state.Latch=false;why="auto both in";}
    else if(input.Wear==1&&state.HasSolo){state.Mode=state.ChosenSolo;state.Latch=false;why="auto one in, using the ear you picked";}
    else if(input.Wear==1)why="one bud in and the side is unknown; holding";
    else why="both out; holding listen mode";
   }else why="explicit mode held for this wear count";
  }else if(state.Auto&&(!input.WearKnown||!input.WearStable||input.Wear<0))why="wear unknown or still settling; holding";
  else why="explicit held";

  var plan=new BudPlan();
  plan.Mode=state.Mode;
  plan.ModeChanged=state.Mode!=before;
  plan.Why=why;
  plan.MonoApplied=false;
  plan.MonoNote=state.WantMono?"Not applied. Solo downmix is not a device change. Windows mono audio is system-wide and would also change the soundbar. The hands-free endpoint is call quality, not a music downmix.":"";
  if(!input.SessionActive){
   plan.Render=BudRender.Leave;
   plan.Capture=BudCapture.Leave;
   plan.Note=NoteFor(plan);
   return plan;
  }
  FillRender(plan,input);
  FillCapture(plan,input,state.Mic);
  plan.Note=NoteFor(plan);
  return plan;
 }

 static bool KnownCount(BudInput input){return input.WearKnown&&input.Wear>=0&&input.Wear<=2;}

 static void FillRender(BudPlan plan,BudInput input){
  BudDevice[] devices=input.Devices??new BudDevice[0];
  BudDevice stereo=BestStereo(devices);
  BudDevice now=Find(devices,input.RenderNow);
  bool nudge=(plan.ModeChanged||input.UnsolicitedSpill);
  if(!nudge){plan.Render=BudRender.Leave;return;}
  if(stereo==null){
   plan.Render=BudRender.Hold;
   plan.Why=Join(plan.Why,"Stereo endpoint missing. Not selecting speakers or hands-free, and not restoring the previous output.");
   return;
  }
  if(input.RenderNow==stereo.Id){plan.Render=BudRender.Leave;return;}
  if(now!=null&&Spill(now)){plan.Render=BudRender.UseStereo;plan.RenderId=stereo.Id;return;}
  if(now==null&&(input.RenderNow==null||input.RenderNow.Length==0)){plan.Render=BudRender.UseStereo;plan.RenderId=stereo.Id;return;}
  plan.Render=BudRender.Hold;
  plan.Why=Join(plan.Why,"Output is not AirPods stereo and is not a speaker fallback. Left it alone.");
 }

 static void FillCapture(BudPlan plan,BudInput input,BudMic mic){
  if(mic!=BudMic.AirPods){plan.Capture=BudCapture.Leave;return;}
  BudDevice chosen=BestMic(input.Devices??new BudDevice[0]);
  if(chosen==null){
   plan.Capture=BudCapture.Leave;
   plan.Why=Join(plan.Why,"AirPods mic is not listed. Keeping the current mic.");
   return;
  }
  plan.HandsFreeMic=chosen.HandsFree;
  if(input.CaptureNow==chosen.Id){plan.Capture=BudCapture.Leave;return;}
  plan.Capture=BudCapture.UseAirPods;
  plan.CaptureId=chosen.Id;
 }

 static string NoteFor(BudPlan plan){
  string text=Label(plan.Mode)+". Playback stays on AirPods stereo when that endpoint is up.";
  if(plan.Render==BudRender.Hold)text+=" Output held so it would not move to the speakers.";
  if(plan.HandsFreeMic)text+=" AirPods mic uses hands-free. A recording app can drop music to call quality. That is not solo mono.";
  if(plan.MonoNote.Length>0)text+=" "+plan.MonoNote;
  return text;
 }

 static BudDevice BestStereo(BudDevice[] list){
  BudDevice best=null;
  for(int i=0;i<list.Length;i++){
   BudDevice d=list[i];
   if(d==null||!d.Active||!d.Playback||!d.AirPods||d.HandsFree)continue;
   if(best==null||Safer(d.Name).Length<Safer(best.Name).Length)best=d;
  }
  return best;
 }
 static BudDevice BestMic(BudDevice[] list){
  BudDevice plain=null,hands=null;
  for(int i=0;i<list.Length;i++){
   BudDevice d=list[i];
   if(d==null||!d.Active||d.Playback||!d.AirPods)continue;
   if(d.HandsFree){if(hands==null||Safer(d.Name).Length<Safer(hands.Name).Length)hands=d;}
   else if(plain==null||Safer(d.Name).Length<Safer(plain.Name).Length)plain=d;
  }
  return plain??hands;
 }
 static BudDevice Find(BudDevice[] list,string id){
  if(id==null)return null;
  for(int i=0;i<list.Length;i++)if(list[i]!=null&&list[i].Id==id)return list[i];
  return null;
 }
 static bool Spill(BudDevice d){
  if(d.HandsFree)return true;
  string n=Safer(d.Name).ToLowerInvariant();
  return n.IndexOf("speaker",StringComparison.Ordinal)>=0
   ||n.IndexOf("realtek",StringComparison.Ordinal)>=0
   ||n.IndexOf("soundbar",StringComparison.Ordinal)>=0
   ||n.IndexOf("sound bar",StringComparison.Ordinal)>=0;
 }
 static string Safer(string s){return s??"";}
 static string Join(string a,string b){
  if(a==null||a.Length==0)return b??"";
  if(b==null||b.Length==0)return a;
  return a+" "+b;
 }

 public static string Feasibility(){
  return "Feasible as policy, not as a firmware switch. Solo Left, Solo Right, and Both are stored here. Windows cannot mute one bud, and this PC cannot send Apple's standalone command: MagicAAP is absent, and the WPods transport refuses microphone and call commands. Tracker pose is not wear.\r\n"
   +"Automatic wear stays off until the user opts in. Battery.Ears adds bit 1 and bit 3 and throws away which bit fired, and those bits are not verified as left and right on these AirPods. Ads weaker than -76 dBm are ignored, but a nearby pair can still pass. Auto may move only between Both and the solo ear the user already chose, only after 1200 ms unchanged, and only while the sample is inside Battery's 90 s window. Count -1, a flap, both buds out, or one bud with no chosen ear holds the mode and changes no device. Both-out stays a pause concern in Wear, not an output change.\r\n"
   +"The AirPods mic is allowed in Both and in either solo ear. KeepDefault does not set a capture role, so the existing Yeti-on-connect default remains. If the only active AirPods capture endpoint is hands-free, the mic choice uses it and raises HandsFreeMic. Render is never pointed at that hands-free device.\r\n"
   +"Solo mono is not applied. Nothing writes AccessibilityMonoMix and nothing opens ease-of-access. System mono would hit the soundbar. Hands-free mono is telephone quality, not a downmix of the stereo stream.\r\n"
   +"On a mode change, or when the caller reports an unsolicited output flip during an active session, the plan never names Realtek, the soundbar, or hands-free playback. UseStereo only when the non-hands-free AirPods render endpoint is active and the current default is empty or is one of those spill targets. Hold means skip Audio.Set for output, including Route with a null id, which is the call that puts the previous speakers back. An explicit Disconnect may still restore. A quiet poll does not steal a soundbar the user selected on purpose.\r\n"
   +"Wiring: keep the Home and tray checkbox labeled Automatic ear detection on Wear pause and resume only. Add separate Both, Left only, and Right only actions, plus an unchecked Follow wear box. The ear card and the tray panel are already full, so this needs its own layout pass. Keep the Yeti Orb and AirPods mic buttons, and do not reset that choice when listen mode changes. Map KeepDefault to the existing external mic path and UseAirPods to the capture id in the plan, for all three capture roles, and only while not staying off. While Render is Hold or Leave, do not call the output Route from the mode path. AirBridge.Find picks the shortest name containing airpods and can land on hands-free; call Decide for a mode change, because Decide will not return that hands-free render id. Pass SessionActive only when stay-off is clear and this PC is using AirPods. Pass WearKnown from battery.Count>=0 after Fresh, and WearStable from Settled. Do not infer a side from the two battery percents. Show MonoNote as text. A Mono settings button may launch ms-settings:easeofaccess-audio only after a click. Add this file to the csc list in outputs\\Build.ps1. It has no extra references and no Main unless BUDMODES_TEST is defined. Do not add it to the shared build from the mode task itself.";
 }

 public static int SelfCheck(){
  int bad=0;
  var now=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);
  Need(ref bad,Settled(now.AddMilliseconds(-1199),now)==false,"1199 ms is not settled");
  Need(ref bad,Settled(now.AddMilliseconds(-1200),now),"1200 ms is settled");
  Need(ref bad,Fresh(now.AddSeconds(-90),now,true),"90 s is fresh");
  Need(ref bad,Fresh(now.AddSeconds(-91),now,true)==false,"91 s is stale");
  Need(ref bad,Fresh(now,now,false)==false,"missing count is not fresh");
  int[] samples=new[]{0,2,8,10,255};
  for(int i=0;i<samples.Length;i++){
   int s=samples[i];
   EarBits b=Bits(s);
   int ears=((s>>1)&1)+((s>>3)&1);
   Need(ref bad,b.Count==ears&&b.SideKnown==false,"bits "+s);
  }
  Need(ref bad,Bits(2).First&&!Bits(2).Second&&Bits(8).Second&&!Bits(8).First,"bit split");
  string notes=Feasibility();
  Need(ref bad,notes.IndexOf("System mono",StringComparison.Ordinal)>=0&&notes.IndexOf("hands-free",StringComparison.Ordinal)>=0&&notes.IndexOf("Automatic ear detection",StringComparison.Ordinal)>=0,"notes");

  BudDevice[] room=Room(true);
  var state=new BudState();
  BudPlan plan=Decide(state,Tick(room,"a2dp","yeti",2,true,true));
  Need(ref bad,plan.Mode==BudListen.Both&&plan.Render==BudRender.Leave&&plan.Capture==BudCapture.Leave&&!plan.ModeChanged,"default both leaves devices");

  plan=Decide(state,Cmd(room,"a2dp","yeti",BudListen.SoloLeft,false));
  Need(ref bad,plan.Mode==BudListen.SoloLeft&&plan.ModeChanged&&plan.Render==BudRender.Leave&&plan.Capture==BudCapture.Leave&&!plan.MonoApplied,"solo left keeps stereo and the current mic");
  plan=Decide(state,Tick(room,"a2dp","yeti",2,true,true));
  Need(ref bad,plan.Mode==BudListen.SoloLeft&&!plan.ModeChanged,"auto off does not undo solo while both are in");

  state=new BudState();
  plan=Decide(state,Cmd(room,"a2dp","yeti",BudListen.SoloRight,true));
  Need(ref bad,plan.Mode==BudListen.SoloRight&&plan.Capture==BudCapture.UseAirPods&&plan.CaptureId=="hfp-c"&&plan.HandsFreeMic&&plan.RenderId==null&&plan.Render==BudRender.Leave,"solo right can select the AirPods mic without moving playback");
  Need(ref bad,plan.MonoApplied==false&&plan.MonoNote.IndexOf("system-wide",StringComparison.Ordinal)>=0,"mono wish is not applied");

  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,true));
  plan=Decide(state,Tick(room,"a2dp","hfp-c",2,true,true));
  Need(ref bad,state.Mic==BudMic.AirPods&&plan.Capture==BudCapture.Leave&&plan.CaptureId==null,"both keeps an already selected AirPods mic without setting it again");

  BudDevice[] withPlain=WithPlainMic(room);
  state=new BudState();
  plan=Decide(state,Cmd(withPlain,"a2dp","yeti",BudListen.SoloLeft,true));
  Need(ref bad,plan.CaptureId=="pod-mic"&&!plan.HandsFreeMic,"a non-hands-free AirPods mic wins");

  state=new BudState();
  BudInput follow=Tick(room,"a2dp","yeti",1,true,true);
  follow.SetAuto=true;follow.Auto=true;
  plan=Decide(state,follow);
  Need(ref bad,plan.Mode==BudListen.Both&&plan.Why.IndexOf("unknown",StringComparison.Ordinal)>=0,"one bud does not guess an ear");
  plan=Decide(state,Cmd(room,"a2dp","yeti",BudListen.SoloRight,false));
  plan=Decide(state,Tick(room,"a2dp","yeti",2,true,true));
  Need(ref bad,plan.Mode==BudListen.SoloRight,"explicit solo stays while that wear count continues");
  plan=Decide(state,Tick(room,"a2dp","yeti",1,true,true));
  Need(ref bad,plan.Mode==BudListen.SoloRight&&plan.Render==BudRender.Leave,"stable one-in uses the ear already picked");
  plan=Decide(state,Tick(room,"a2dp","yeti",2,true,true));
  Need(ref bad,plan.Mode==BudListen.Both,"stable both-in returns to both");
  plan=Decide(state,Tick(room,"a2dp","yeti",0,true,true));
  Need(ref bad,plan.Mode==BudListen.Both&&plan.Render==BudRender.Leave,"both out holds and does not route");
  plan=Decide(state,Tick(room,"a2dp","yeti",-1,false,false));
  Need(ref bad,plan.Mode==BudListen.Both&&plan.RenderId==null,"unknown wear changes nothing");
  plan=Decide(state,Tick(room,"a2dp","yeti",1,true,false));
  Need(ref bad,plan.Mode==BudListen.Both,"unsettled wear does not switch");

  state=new BudState();
  BudInput blind=Cmd(room,"a2dp","yeti",BudListen.SoloLeft,false);
  blind.WearKnown=false;blind.Wear=-1;
  Decide(state,blind);
  BudInput armed=Tick(room,"a2dp","yeti",2,true,true);
  armed.Auto=false;
  state.Auto=true;
  plan=Decide(state,armed);
  Need(ref bad,plan.Mode==BudListen.SoloLeft,"first settled sample after an unknown explicit choice does not overwrite it");

  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,false));
  BudDevice[] speakers=new[]{room[3]};
  BudInput dropped=Cmd(speakers,"bar","yeti",BudListen.SoloLeft,false);
  plan=Decide(state,dropped);
  Need(ref bad,plan.Mode==BudListen.SoloLeft&&plan.Render==BudRender.Hold&&plan.RenderId==null,"missing stereo holds instead of selecting the speakers");

  BudDevice[] headset=new[]{room[1],room[2],room[3]};
  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,false));
  plan=Decide(state,Cmd(headset,"hfp-r","yeti",BudListen.SoloRight,false));
  Need(ref bad,plan.Render==BudRender.Hold&&plan.RenderId==null,"hands-free playback is not a solo target");

  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,false));
  BudInput spilled=Cmd(room,"bar","yeti",BudListen.SoloLeft,false);
  plan=Decide(state,spilled);
  Need(ref bad,plan.Render==BudRender.UseStereo&&plan.RenderId=="a2dp","a speaker spill during the mode change returns to stereo");

  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,false));
  BudInput flap=Tick(room,"bar","yeti",2,true,true);
  flap.UnsolicitedSpill=true;
  plan=Decide(state,flap);
  Need(ref bad,plan.Render==BudRender.UseStereo&&plan.RenderId=="a2dp"&&plan.Mode==BudListen.Both,"an unsolicited speaker flip can return to stereo without changing mode");
  flap=Tick(speakers,"bar","yeti",2,true,true);
  flap.UnsolicitedSpill=true;
  plan=Decide(state,flap);
  Need(ref bad,plan.Render==BudRender.Hold&&plan.RenderId==null,"a flap with no stereo endpoint does not name the speakers");

  state=new BudState();
  BudInput away=Cmd(room,"bar","yeti",BudListen.SoloLeft,false);
  away.SessionActive=false;
  plan=Decide(state,away);
  Need(ref bad,plan.Mode==BudListen.SoloLeft&&plan.Render==BudRender.Leave&&plan.Capture==BudCapture.Leave,"stay-off records the mode and touches no endpoint");
  BudInput back=Tick(room,"yeti-was-not","yeti",2,true,true);
  plan=Decide(state,back);
  Need(ref bad,plan.Capture==BudCapture.Leave&&state.Mic==BudMic.KeepDefault,"coming back still preserves the default mic");

  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,false));
  var dac=new BudDevice{Id="dac",Name="Other DAC",Playback=true,Active=true};
  plan=Decide(state,Cmd(new[]{room[0],dac,room[3]},"dac","yeti",BudListen.SoloLeft,false));
  Need(ref bad,plan.Render==BudRender.Hold&&plan.RenderId==null,"a mode change does not steal a non-speaker device");
  plan=Decide(state,Tick(new[]{room[0],dac},"dac","yeti",2,true,true));
  Need(ref bad,plan.Render==BudRender.Leave,"a later poll does not steal a non-speaker device");

  state=new BudState();
  Decide(state,Cmd(room,"a2dp","yeti",BudListen.Both,false));
  plan=Decide(state,Cmd(room,"hfp-r","yeti",BudListen.SoloLeft,false));
  Need(ref bad,plan.Render==BudRender.UseStereo&&plan.RenderId=="a2dp","hands-free playback during a mode change returns to stereo");

  state=new BudState();
  BudInput noMic=Cmd(new[]{room[0],room[3]},"a2dp","yeti",BudListen.SoloRight,true);
  plan=Decide(state,noMic);
  Need(ref bad,plan.Capture==BudCapture.Leave&&plan.Mode==BudListen.SoloRight,"a missing AirPods mic leaves the current mic");

  Need(ref bad,plan.RenderId==null,"a missing mic does not invent a playback device");
  if(bad==0)Console.WriteLine("PASS");
  else Console.WriteLine("FAIL "+bad);
  return bad;
 }

 static BudDevice[] Room(bool stereoUp){
  return new[]{
   new BudDevice{Id="a2dp",Name="Headphones (AirPods)",Playback=true,Active=stereoUp,AirPods=true},
   new BudDevice{Id="hfp-r",Name="Headset (AirPods Hands-Free)",Playback=true,Active=true,AirPods=true,HandsFree=true},
   new BudDevice{Id="hfp-c",Name="Headset (AirPods Hands-Free)",Playback=false,Active=true,AirPods=true,HandsFree=true},
   new BudDevice{Id="bar",Name="Realtek(R) Speaker",Playback=true,Active=true},
   new BudDevice{Id="yeti",Name="Yeti Orb",Playback=false,Active=true}
  };
 }
 static BudDevice[] WithPlainMic(BudDevice[] room){
  var list=new BudDevice[room.Length+1];
  Array.Copy(room,list,room.Length);
  list[room.Length]=new BudDevice{Id="pod-mic",Name="AirPods",Playback=false,Active=true,AirPods=true};
  return list;
 }
 static BudInput Tick(BudDevice[] devices,string render,string capture,int wear,bool known,bool stable){
  return new BudInput{Devices=devices,RenderNow=render,CaptureNow=capture,Wear=wear,WearKnown=known,WearStable=stable,SessionActive=true};
 }
 static BudInput Cmd(BudDevice[] devices,string render,string capture,BudListen mode,bool mic){
  var input=Tick(devices,render,capture,2,true,true);
  input.SetMode=true;input.Mode=mode;
  if(mic){input.SetMic=true;input.Mic=BudMic.AirPods;input.SetMono=true;input.Mono=true;}
  return input;
 }
 static void Need(ref int bad,bool ok,string why){if(!ok){bad++;Console.WriteLine(why);}}
}

#if BUDMODES_TEST
class BudModesTest{static int Main(){return BudModes.SelfCheck();}}
#endif
