using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

// Form and controller checks. Media keys are recorded, never sent.
// Compile with HeadDialMotion.cs, HeadDialController.cs, HeadDialForm.cs,
// Macros.cs, HoldGate.cs, Tracker.cs and DirectionalNods.cs. Run the exe
// from an empty folder so it cannot read or write the app's preferences.
class HeadDialLive {
 static int bad, checks;
 static List<int> taps;
 public static int Checks { get { return checks; } }

 public static int Run(List<int> recorded) {
  taps=recorded;
  Section("directions", Directions);
  Section("dwell", Dwell);
  Section("signal", Signal);
  Section("demo", Demo);
  Section("dismiss", Dismiss);
  Section("suppress", Suppress);
  return bad;
 }

#if AIRBRIDGE_TEST
 public static int CheckHotkey(Bridge bridge) {
  int local=bad;
  Environment.SetEnvironmentVariable("AIRBRIDGE_HEADDIAL_TEST", "1");
  var mine=new List<int>();
  Action<int> prior=HeadDialController.MediaTapForTest;
  HeadDialController.MediaTapForTest=mine.Add;
  try {
   uint mods=(uint)typeof(Bridge).GetField("dialHotMods", BindingFlags.NonPublic|BindingFlags.Static).GetRawConstantValue();
   int id=(int)typeof(Bridge).GetField("dialHotId", BindingFlags.NonPublic|BindingFlags.Static).GetRawConstantValue();
   Eq((int)mods, 0x0001|0x0002|0x4000, "hotkey is ctrl alt once");
   Eq(id, 782, "hotkey id");
   var dial=Field<HeadDialController>(bridge, "headDial");
   var macros=Field<Macros>(bridge, "macros");
   Eq(dial.IsOpen, false, "hotkey starts closed");
   PostHotkey(bridge, id);
   Eq(dial.IsOpen, false, "unarmed hotkey does nothing");
   Eq(SocketQuiet(macros), true, "unarmed hotkey stays off the network");
   Eq(bridge.ToggleHeadDialCore(), true, "open without the tracker socket");
   Eq(dial.Capture, true, "open captures");
   Eq(Field<bool>(bridge, "headDialLive"), true, "live flag on");
   Park(VisibleDial());
   Set(bridge, "dialHotkeyOn", false);
   PostHotkey(bridge, id);
   Eq(dial.IsOpen, true, "disabled hotkey leaves it open");
   Set(bridge, "dialHotkeyOn", true);
   PostHotkey(bridge, id);
   Eq(dial.IsOpen, false, "hotkey closes");
   Eq(dial.Capture, false, "hotkey releases capture");
   Eq(Field<bool>(bridge, "headDialLive"), false, "live flag off");
   Eq(SocketQuiet(macros), true, "close does not open udp");
   Eq(bridge.ToggleHeadDialCore(), true, "core reopens");
   Park(VisibleDial());
   Esc(VisibleDial());
   Eq(dial.Capture, false, "esc during hotkey test releases");
   Eq(dial.IsOpen, false, "esc hides");
   Eq(bridge.ToggleHeadDialCore(), true, "one toggle reopens after esc");
   Eq(dial.Capture&&dial.IsOpen, true, "reopened from the hotkey core");
   Park(VisibleDial());
   VisibleDial().Hide();
   Eq(dial.Capture, false, "hide releases before the next hotkey");
   Eq(bridge.ToggleHeadDialCore(), true, "one toggle reopens after hide");
   Park(VisibleDial());
   Eq(bridge.ToggleHeadDialCore(), false, "second toggle closes");
   Eq(dial.IsOpen, false, "closed again");
   Eq(mine.Count, 0, "hotkey path sent nothing");
   Eq(SocketQuiet(macros), true, "hotkey test left udp closed");
  } catch (Exception ex) {
   Fail("hotkey", ex);
  } finally {
   HeadDialController.MediaTapForTest=prior;
   try {
    var dial=Field<HeadDialController>(bridge, "headDial");
    if (dial!=null&&(dial.IsOpen||dial.Capture)) dial.Close();
   } catch (Exception) {}
  }
  return bad-local;
 }

 static void PostHotkey(Bridge bridge, int id) {
  var method=typeof(Bridge).GetMethod("WndProc", Bind(), null, new Type[]{typeof(Message).MakeByRefType()}, null);
  object[] args=new object[]{Message.Create(bridge.Handle, 0x312, new IntPtr(id), IntPtr.Zero)};
  method.Invoke(bridge, args);
 }
#endif

 static void Directions() {
  var c=new HeadDialController();
  try {
   Eq(Look(c, -20, 0, 0, true), HeadDialMotion.PlayPause, "wpods look right is play");
   Eq(Look(c, 20, 0, 0, true), HeadDialMotion.Mute, "wpods look left is mute");
   Eq(Look(c, 0, -20, 0, true), HeadDialMotion.VolumeUp, "chin up is volume up");
   Eq(Look(c, 0, 20, 0, true), HeadDialMotion.VolumeDown, "chin down is volume down");
   Eq(Look(c, 0, 0, -20, true), HeadDialMotion.PlayPause, "wpods negative roll is right");
   Eq(Look(c, 0, 0, 20, true), HeadDialMotion.Mute, "wpods positive roll is left");
   Eq(Look(c, 20, 0, 0, false), -1, "external yaw alone does not aim");
   Eq(Look(c, 0, 0, 20, false), HeadDialMotion.PlayPause, "external positive roll is right");
   Eq(Look(c, 0, 0, -20, false), HeadDialMotion.Mute, "external negative roll is left");
   Eq(Look(c, 0, -20, 0, false), HeadDialMotion.VolumeUp, "external chin up");
   string[] names=new string[]{"up","next","play","down","previous","mute"};
   for (int slot=0; slot<6; slot++) {
    double yaw, pitch;
    Offset(slot*60.0, 20, out yaw, out pitch);
    Eq(Look(c, -yaw, -pitch, 0, true), slot, "center "+names[slot]);
   }
   Eq(Look(c, -20, 0, 0, true), HeadDialMotion.PlayPause, "pure right edge");
   Eq(Look(c, 20, 0, 0, true), HeadDialMotion.Mute, "pure left edge");
   c.OpenLive();
   HeadDialForm form=VisibleDial();
   Park(form);
   Eq(HitAt(form, 0), HeadDialMotion.PlayPause, "drawn right wedge is play");
   Eq(HitAt(form, -90), HeadDialMotion.VolumeUp, "drawn top wedge is volume up");
   Eq(HitAt(form, 90), HeadDialMotion.VolumeDown, "drawn bottom wedge is volume down");
   Eq(HitAt(form, 180), HeadDialMotion.Mute, "drawn left wedge is mute");
   Eq(Slot(90), HeadDialMotion.PlayPause, "90 degrees belongs to play");
   Eq(Slot(30), HeadDialMotion.NextTrack, "clockwise edge belongs to the next wedge");
   Eq(Slot(270), HeadDialMotion.Mute, "270 degrees belongs to mute");
   Eq(Slot(0), HeadDialMotion.VolumeUp, "0 degrees is volume up");
   byte[] zeros=new byte[48];
   byte[] right=new byte[48];
   Buffer.BlockCopy(BitConverter.GetBytes(-20.0), 0, right, 24, 8);
   c.Close();
   c.OpenLive();
   Park(VisibleDial());
   Eq(c.PushPacket(zeros, 0, true), -1, "packet calibrates");
   Eq(c.PushPacket(right, 100, true), -1, "packet arms");
   Eq(Highlight(VisibleDial()), HeadDialMotion.PlayPause, "packet yaw -20 is play");
   Eq(c.Selected, -1, "packet has not selected");
   Eq(c.PushPacket(new byte[4], 200, true), -1, "short packet ignored");
   Eq(taps.Count, 0, "directions send nothing");
  } finally { c.Dispose(); }
 }

 static void Dwell() {
  var c=new HeadDialController();
  try {
   c.OpenLive();
   Park(VisibleDial());
   c.Consume(0, 0, 0, 0, true);
   c.Consume(0, -20, 0, 100, true);
   Eq(Highlight(VisibleDial()), HeadDialMotion.VolumeUp, "dwell highlight is the aim");
   Eq(c.Selected, -1, "dwell has not selected");
   Eq(c.Progress, 0, "arm sample has no progress yet");
   c.Consume(double.NaN, double.NaN, double.NaN, 300, true);
   Eq(c.Selected, -1, "bad sample does not select");
   Eq(Highlight(VisibleDial()), HeadDialMotion.VolumeUp, "bad sample keeps the aim");
   Eq(taps.Count, 0, "bad sample sends nothing");
   c.Consume(0, -20, 0, 500, true);
   Eq(c.Selected, -1, "mid dwell is not selected");
   Eq(c.Progress, 0.5, "progress at 400ms");
   Eq(Shown(VisibleDial()), 0.5, "wheel shows the dwell");
   Eq(Highlight(VisibleDial()), HeadDialMotion.VolumeUp, "mid dwell still aims up");
   int before=taps.Count;
   c.Consume(0, -20, 0, 900, true);
   Eq(c.Selected, HeadDialMotion.VolumeUp, "dwell selects volume up");
   Eq(c.Progress, 1, "dwell completes");
   Eq(taps.Count, before+1, "dwell sends once");
   Eq(taps[taps.Count-1], HeadDialMotion.VolumeUp, "dwell action is volume up");
   c.Consume(0, -20, 0, 1300, true);
   c.Consume(0, 20, 0, 2000, true);
   Eq(taps.Count, before+1, "latch does not send again");
  } finally { c.Dispose(); }
 }

 static void Signal() {
  var c=new HeadDialController();
  try {
   c.OpenLive();
   Park(VisibleDial());
   c.Consume(0, 0, 0, 0, true);
   c.Consume(0, -20, 0, 100, true);
   int before=taps.Count;
   c.Consume(0, -20, 0, 900, true);
   Eq(taps.Count, before, "800ms gap does not select");
   Eq(c.Selected, -1, "gap leaves nothing selected");
   Eq(Highlight(VisibleDial()), -1, "gap clears the wheel");
   c.Consume(0, -20, 0, 1000, true);
   c.Consume(0, -40, 0, 1100, true);
   for (long t=1200; t<=1900; t+=100) c.Consume(0, -40, 0, t, true);
   Eq(taps.Count, before+1, "fresh hold after a gap sends once");
   Eq(taps[taps.Count-1], HeadDialMotion.VolumeUp, "fresh hold is volume up");
   c.Close();
   c.OpenLive();
   Park(VisibleDial());
   before=taps.Count;
   c.Consume(0, 0, 0, 0, true);
   c.Consume(-20, 0, 0, 100, true);
   c.Consume(-20, 0, 0, 50, true);
   Eq(taps.Count, before, "clock rewind sends nothing");
   Eq(c.Selected, -1, "clock rewind does not select");
   Eq(Highlight(VisibleDial()), -1, "clock rewind clears the wheel");
   c.Close();
   c.OpenLive();
   Park(VisibleDial());
   before=taps.Count;
   c.Consume(0, 0, 0, 0, true);
   c.Consume(0, -20, 0, 100, true);
   bool cleared=Until(1000, delegate { return Highlight(VisibleDial())<0&&c.Selected<0; });
   Eq(cleared, true, "silence clears the aim");
   Eq(taps.Count, before, "silence sends nothing");
   Eq(c.Capture, true, "silence keeps the window");
  } finally { c.Dispose(); }
 }

 static void Demo() {
  var c=new HeadDialController();
  try {
   c.OpenDemo();
   HeadDialForm form=VisibleDial();
   Park(form);
   int before=taps.Count;
   c.Consume(0, 0, 0, 0, true);
   for (long t=100; t<=2000; t+=100) c.Consume(0, -20, 0, t, true);
   Eq(c.Selected, -1, "demo head motion does not select");
   Eq(taps.Count, before, "demo head motion sends nothing");
   Pump(400);
   Eq(taps.Count, before, "demo animation sends nothing");
   int play=HitAt(form, 0);
   Eq(play, HeadDialMotion.PlayPause, "demo click target is play");
   Click(form, PointOn(form, 0));
   Key(form, Keys.Enter);
   Eq(taps.Count, before, "demo click and enter send nothing");
   Eq(c.Selected, -1, "demo confirm does not select");
   Esc(form);
   Eq(c.Capture, false, "demo esc releases capture");
   Eq(c.IsOpen, false, "demo esc hides");
   c.OpenDemo();
   Eq(c.IsOpen&&c.Capture, true, "demo can reopen");
   Eq(taps.Count, before, "reopened demo sends nothing");
  } finally { c.Dispose(); }
 }

 static void Dismiss() {
  var c=new HeadDialController();
  try {
   c.OpenLive();
   HeadDialForm form=VisibleDial();
   Park(form);
   Set(form, "ignoreDeactivateUntil", DateTime.UtcNow.AddMinutes(1));
   Deactivate(form);
   Eq(c.IsOpen, true, "focus loss during open is ignored");
   Eq(c.Capture, true, "capture stays during the grace");
   Set(form, "ignoreDeactivateUntil", DateTime.UtcNow.AddMinutes(-1));
   Deactivate(form);
   Eq(c.IsOpen, false, "later focus loss hides");
   Eq(c.Capture, false, "later focus loss releases capture");
   c.ToggleLive();
   Eq(c.IsOpen&&c.Capture, true, "toggle reopens after focus loss");
   form=VisibleDial();
   Park(form);
   int before=taps.Count;
   Key(form, Keys.Right);
   Eq(Highlight(form), HeadDialMotion.NextTrack, "right arrow moves to next");
   Eq(taps.Count, before, "arrow sends nothing");
   Key(form, Keys.Enter);
   Key(form, Keys.Enter);
   Eq(taps.Count, before+1, "enter sends once");
   Eq(taps[taps.Count-1], HeadDialMotion.NextTrack, "enter chooses next");
   Click(form, PointOn(form, -90));
   Eq(taps[taps.Count-1], HeadDialMotion.VolumeUp, "click chooses the wedge");
   Esc(form);
   Eq(c.Capture, false, "esc releases capture");
   Eq(c.IsOpen, false, "esc hides");
   c.ToggleLive();
   Eq(c.IsOpen&&c.Capture, true, "toggle reopens after esc");
   form=VisibleDial();
   Park(form);
   form.Hide();
   Eq(c.Capture, false, "hide releases capture");
   Eq(c.IsOpen, false, "hide drops the window");
   c.OpenLive();
   Eq(c.IsOpen&&c.Capture, true, "live can open after hide");
   int n=0;
   foreach (Form open in Application.OpenForms) if (open is HeadDialForm&&open.Visible) n++;
   Eq(n, 1, "reopen leaves one dial");
  } finally { c.Dispose(); }
 }

 static void Suppress() {
  var macros=new Macros((System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone(), delegate {});
  var c=new HeadDialController();
  try {
   macros.CountGesturesOnly();
   macros.BindDial(c);
   c.OpenLive();
   Park(VisibleDial());
   int before=taps.Count;
   Eq(macros.OfferMotion(0, 0, 0, 0), true, "dial takes the neutral sample");
   Eq(macros.OfferMotion(0, 0, 20, 100), true, "dial takes the look");
   Eq(Highlight(VisibleDial()), HeadDialMotion.PlayPause, "external roll aims play while macros wait");
   Eq(macros.OfferMotion(0, 0, 0, 300), true, "return stays with the dial");
   Eq(macros.GesturesSeen(0), 0, "open dial suppresses the tilt");
   Eq(macros.GesturesSeen(6), 0, "open dial suppresses nod down");
   Eq(macros.GesturesSeen(7), 0, "open dial suppresses nod up");
   Eq(taps.Count, before, "suppressed look sends nothing");
   c.OpenDemo();
   Park(VisibleDial());
   Eq(macros.OfferMotion(0, 0, 20, 1000), true, "demo still owns the sample");
   Eq(macros.OfferMotion(0, 0, 0, 1200), true, "demo owns the return");
   Eq(macros.GesturesSeen(0), 0, "demo suppresses the tilt");
   Eq(taps.Count, before, "demo suppression sends nothing");
   c.Close();
   Eq(c.Capture, false, "close releases suppression");
   Eq(macros.OfferMotion(0, 0, 0, 2000), false, "gestures resume");
   Eq(macros.OfferMotion(0, 0, 20, 2100), false, "tilt can arm again");
   Eq(macros.GesturesSeen(0), 0, "arm is not a gesture yet");
   Eq(macros.OfferMotion(0, 0, 0, 2300), false, "tilt completes");
   Eq(macros.GesturesSeen(0), 1, "tilt counts once the dial is gone");
   Eq(taps.Count, before, "resumed tilt does not press a media key");
  } finally {
   c.Dispose();
   macros.Dispose();
  }
 }

 static int Look(HeadDialController c, double yaw, double pitch, double roll, bool wpods) {
  c.OpenLive();
  HeadDialForm form=VisibleDial();
  Park(form);
  c.Consume(0, 0, 0, 0, wpods);
  c.Consume(yaw, pitch, roll, 100, wpods);
  int aim=Highlight(form);
  Eq(c.Selected, -1, "look does not select");
  c.Close();
  return aim;
 }

 static void Offset(double clockwiseDeg, double mag, out double yaw, out double pitch) {
  double r=clockwiseDeg*Math.PI/180.0;
  yaw=mag*Math.Sin(r);
  pitch=mag*Math.Cos(r);
 }

 static int HitAt(HeadDialForm form, double gdiDeg) {
  System.Drawing.Point p=PointOn(form, gdiDeg);
  return (int)typeof(HeadDialForm).GetMethod("Hit", Bind(), null, new Type[]{typeof(float), typeof(float)}, null)
   .Invoke(form, new object[]{(float)p.X, (float)p.Y});
 }

 static System.Drawing.Point PointOn(HeadDialForm form, double gdiDeg) {
  float cx=Field<float>(form, "cx"), cy=Field<float>(form, "cy");
  float ro=Field<float>(form, "ro"), ri=Field<float>(form, "ri");
  double rad=gdiDeg*Math.PI/180.0;
  float radius=(ro+ri)/2f;
  return new System.Drawing.Point((int)Math.Round(cx+Math.Cos(rad)*radius), (int)Math.Round(cy+Math.Sin(rad)*radius));
 }

 static int Slot(double clockwise) {
  return (int)typeof(HeadDialForm).GetMethod("Slot", BindingFlags.Static|BindingFlags.NonPublic, null, new Type[]{typeof(double)}, null)
   .Invoke(null, new object[]{clockwise});
 }

 static int Highlight(HeadDialForm form) { return Field<int>(form, "aimed"); }
 static double Shown(HeadDialForm form) { return Field<double>(form, "progress"); }

 static HeadDialForm VisibleDial() {
  foreach (Form form in Application.OpenForms) {
   var dial=form as HeadDialForm;
   if (dial!=null&&!dial.IsDisposed&&dial.Visible) return dial;
  }
  return null;
 }

 static void Park(Form form) {
  if (form==null||form.IsDisposed) return;
  form.TopMost=false;
  form.Opacity=0;
 }

 static void Esc(HeadDialForm form) { Key(form, Keys.Escape); }

 static void Key(HeadDialForm form, Keys key) {
  var method=typeof(HeadDialForm).GetMethod("ProcessCmdKey", Bind(), null, new Type[]{typeof(Message).MakeByRefType(), typeof(Keys)}, null);
  object[] args=new object[]{Message.Create(form.Handle, 0x100, (IntPtr)key, IntPtr.Zero), key};
  method.Invoke(form, args);
 }

 static void Click(HeadDialForm form, System.Drawing.Point p) {
  var method=typeof(HeadDialForm).GetMethod("OnMouseClick", Bind(), null, new Type[]{typeof(MouseEventArgs)}, null);
  method.Invoke(form, new object[]{new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0)});
 }

 static void Deactivate(HeadDialForm form) {
  var method=typeof(HeadDialForm).GetMethod("OnDeactivate", Bind(), null, new Type[]{typeof(EventArgs)}, null);
  method.Invoke(form, new object[]{EventArgs.Empty});
 }

 static bool SocketQuiet(Macros macros) {
  var listen=Field<CheckBox>(macros, "listen");
  object socket=typeof(Macros).GetField("socket", Bind()).GetValue(macros);
  return listen!=null&&!listen.Checked&&socket==null;
 }

 static BindingFlags Bind() { return BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public; }

 static T Field<T>(object obj, string name) {
  return (T)obj.GetType().GetField(name, Bind()|BindingFlags.Static).GetValue(obj);
 }

 static void Set(object obj, string name, object value) {
  obj.GetType().GetField(name, Bind()|BindingFlags.Static).SetValue(obj, value);
 }

 static void Pump(int ms) { Until(ms, delegate { return false; }); }

 static bool Until(int ms, Func<bool> done) {
  int start=Environment.TickCount;
  while (unchecked(Environment.TickCount-start)<ms) {
   Application.DoEvents();
   if (done()) return true;
   Thread.Sleep(20);
  }
  Application.DoEvents();
  return done();
 }

 static void Section(string name, Action body) {
  try { body(); }
  catch (Exception ex) { Fail(name, ex); }
 }

 static void Fail(string name, Exception ex) {
  bad++;
  checks++;
  var inner=ex as TargetInvocationException;
  if (inner!=null&&inner.InnerException!=null) ex=inner.InnerException;
  Console.WriteLine("FAIL "+name+" "+ex.GetType().Name+": "+ex.Message);
 }

 static void Eq(bool got, bool want, string name) { Eq(got?1:0, want?1:0, name); }

 static void Eq(double got, double want, string name) {
  checks++;
  if (Math.Abs(got-want)<=1e-9) return;
  bad++;
  Console.WriteLine("FAIL "+name+" got "+got.ToString("R")+" want "+want.ToString("R"));
 }

 static void Eq(int got, int want, string name) {
  checks++;
  if (got==want) return;
  bad++;
  Console.WriteLine("FAIL "+name+" got "+got+" want "+want);
 }
}

#if HEADDAL_STANDALONE
class HeadDialLiveMain {
 [STAThread]
 static int Main() {
  Environment.SetEnvironmentVariable("AIRBRIDGE_HEADDIAL_TEST", "1");
  var taps=new List<int>();
  HeadDialController.MediaTapForTest=taps.Add;
  int bad=HeadDialLive.Run(taps);
  if (bad==0) Console.WriteLine("PASS "+HeadDialLive.Checks);
  else Console.WriteLine("bad="+bad+" checks="+HeadDialLive.Checks);
  return bad;
 }
}
#endif
