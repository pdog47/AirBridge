using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Floating head dial. Wedges run clockwise from the top, 60 degrees each,
// centered on 0, 60, 120, 180, 240 and 300: volume up, next track, play/pause,
// volume down, previous track, mute. The clockwise edge belongs to the next wedge,
// so straight right is play/pause and straight left is mute. Same map as HeadDialMotion.
// SetSelection only draws. Chosen fires for a click, Enter, or Space in live mode.
// Demo never fires it, shows the result, and stays open. Esc or a lost focus hides.
public class HeadDialForm:Form {
 public const int VolumeUp=0, NextTrack=1, PlayPause=2, VolumeDown=3, PreviousTrack=4, Mute=5;
 const int Count=6;
 const float LW=560f, LH=600f, LCX=280f, LCY=292f, LRO=214f, LRI=74f, LIcon=104f, LLabel=172f;
 const float LabelW=112f, LabelH=22f;
 static readonly string[] Names=new string[]{"Volume up","Next track","Play/pause","Volume down","Previous track","Mute"};

 readonly bool demo;
 float scale=1f, cx, cy, ro, ri, rIcon, rLabel, lw, lh;
 int aimed=-1, hover=-1, feedback=-1, simFrom, simTarget, simStage=1, lastDpi, lastAimed=-2, lastFeedback=-2;
 double progress, simT;
 float aimDeg=-90f;
 bool pointerInside, contrast, canceling, dead, sizing;
 DateTime keysUntil, confirmUntil, feedbackUntil, simResumeAt, ignoreDeactivateUntil, lastTick;
 Timer pulse;
 Font badgeFont, labelFont, titleFont, subFont, hintFont;
 StringFormat centerFormat, labelFormat;
 Color bg, hub, wedge, wedgeAlt, wedgeOn, ink, muted, accent, okColor, amber, edge, line, slash, track;

 public event Action<int> Chosen;

 public HeadDialForm(bool demo) {
  this.demo=demo;
  simResumeAt=DateTime.MaxValue;
  SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw, true);
  AutoScaleMode=AutoScaleMode.None;
  FormBorderStyle=FormBorderStyle.None;
  StartPosition=FormStartPosition.Manual;
  ShowInTaskbar=false;
  ShowIcon=false;
  ControlBox=false;
  MaximizeBox=false;
  MinimizeBox=false;
  TopMost=true;
  KeyPreview=true;
  Name="HeadDial";
  Text="Head Dial";
  AccessibleRole=AccessibleRole.Dialog;
  centerFormat=new StringFormat();
  centerFormat.Alignment=StringAlignment.Center;
  centerFormat.LineAlignment=StringAlignment.Center;
  labelFormat=new StringFormat();
  labelFormat.Alignment=StringAlignment.Center;
  labelFormat.LineAlignment=StringAlignment.Center;
  labelFormat.FormatFlags=StringFormatFlags.NoWrap;
  labelFormat.Trimming=StringTrimming.EllipsisCharacter;
  pulse=new Timer();
  pulse.Interval=16;
  pulse.Tick+=OnPulse;
  Palette();
  float dpi=96f;
  LayoutAt(dpi);
  try { using (Graphics g=CreateGraphics()) dpi=g.DpiX; } catch (Exception) { dpi=96f; }
  LayoutAt(dpi);
  Announce();
 }

 public void SetSelection(int index, double progress) {
  if (dead||IsDisposed) return;
  if (IsHandleCreated&&InvokeRequired) {
   try { BeginInvoke(new Action<int, double>(SetSelection), new object[]{ index, progress }); }
   catch (InvalidOperationException) {}
   return;
  }
  int slot=index<0||index>=Count?-1:index;
  double amount=Clamp01(progress);
  if (DateTime.UtcNow<keysUntil) return;
  if (pointerInside&&hover>=0) {
   if (slot==hover) {
    this.progress=amount;
    aimDeg=CenterDeg(hover);
    Invalidate();
   }
   return;
  }
  if (demo) PauseSim();
  if (slot!=aimed) feedback=-1;
  aimed=slot;
  this.progress=slot<0?0:amount;
  if (slot>=0) aimDeg=CenterDeg(slot);
  Announce();
  Invalidate();
 }

 protected override CreateParams CreateParams {
  get {
   CreateParams p=base.CreateParams;
   p.ExStyle|=0x00000080;
   p.ClassStyle|=0x00020000;
   return p;
  }
 }

 protected override void OnDpiChanged(DpiChangedEventArgs e) {
  base.OnDpiChanged(e);
  LayoutAt(e.DeviceDpiNew);
  if (Visible) Place();
 }

 protected override void OnVisibleChanged(EventArgs e) {
  base.OnVisibleChanged(e);
  if (dead||pulse==null) return;
  if (Visible) {
   Place();
   ignoreDeactivateUntil=DateTime.UtcNow.AddMilliseconds(300);
   lastTick=DateTime.UtcNow;
   if (demo) {
    RestartDemo();
    pulse.Start();
   }
  } else pulse.Stop();
 }

 protected override void OnDeactivate(EventArgs e) {
  base.OnDeactivate(e);
  if (dead||!Visible||canceling) return;
  if (DateTime.UtcNow<ignoreDeactivateUntil) return;
  Cancel();
 }

 protected override bool ProcessCmdKey(ref Message msg, Keys key) {
  Keys code=key&Keys.KeyCode;
  if (code==Keys.Escape) { Cancel(); return true; }
  if (code==Keys.Right) { Step(1); return true; }
  if (code==Keys.Left) { Step(-1); return true; }
  if (code==Keys.Up) { ArmManual(VolumeUp); return true; }
  if (code==Keys.Down) { ArmManual(VolumeDown); return true; }
  if (code==Keys.Enter||code==Keys.Space) {
   if (aimed>=0) Confirm(aimed);
   return true;
  }
  return base.ProcessCmdKey(ref msg, key);
 }

 protected override void OnMouseMove(MouseEventArgs e) {
  base.OnMouseMove(e);
  int slot=Hit(e.X, e.Y);
  Cursor=slot>=0?Cursors.Hand:Cursors.Default;
  if (slot<0) {
   if (pointerInside||hover>=0) {
    pointerInside=false;
    hover=-1;
    Invalidate();
   }
   return;
  }
  if (pointerInside&&hover==slot) return;
  if (slot!=aimed) feedback=-1;
  aimed=slot;
  hover=slot;
  pointerInside=true;
  progress=0;
  aimDeg=CenterDeg(slot);
  keysUntil=DateTime.MinValue;
  PauseSim();
  Announce();
  Invalidate();
 }

 protected override void OnMouseLeave(EventArgs e) {
  base.OnMouseLeave(e);
  Cursor=Cursors.Default;
  if (!pointerInside&&hover<0) return;
  pointerInside=false;
  hover=-1;
  Invalidate();
 }

 protected override void OnMouseClick(MouseEventArgs e) {
  base.OnMouseClick(e);
  if (e.Button!=MouseButtons.Left) return;
  int slot=Hit(e.X, e.Y);
  if (slot<0) return;
  Confirm(slot);
 }

 protected override void OnPaint(PaintEventArgs e) {
  if (titleFont==null||scale<=0f||dead) return;
  Graphics g=e.Graphics;
  g.SmoothingMode=SmoothingMode.AntiAlias;
  g.PixelOffsetMode=PixelOffsetMode.HighQuality;
  g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
  g.Clear(bg);
  DrawCard(g);
  DrawDial(g);
  DrawHub(g);
  DrawHint(g);
 }

 void DrawCard(Graphics g) {
  RectangleF card=new RectangleF(1f, 1f, Math.Max(1f, ClientSize.Width-2f), Math.Max(1f, ClientSize.Height-2f));
  using (GraphicsPath path=RoundRect(card, 28f*scale))
  using (SolidBrush fill=new SolidBrush(bg))
  using (Pen border=new Pen(edge, Math.Max(1f, scale))) {
   g.FillPath(fill, path);
   g.DrawPath(border, path);
  }
  if (!demo) {
   using (SolidBrush brush=new SolidBrush(muted))
    g.DrawString("Head Dial", badgeFont, brush, new RectangleF(0f, 16f*scale, lw, 22f*scale), centerFormat);
   return;
  }
  bool sent=feedback>=0&&feedback==aimed;
  Pill(g, sent?"NOT SENT":"DEMO", 16f*scale, sent?okColor:amber, sent?Color.FromArgb(18, 58, 42):Color.FromArgb(62, 44, 16));
 }

 void DrawDial(Graphics g) {
  using (SolidBrush baseFill=new SolidBrush(contrast?bg:wedge))
   g.FillEllipse(baseFill, cx-ro, cy-ro, ro*2f, ro*2f);
  for (int i=0; i<Count; i++) {
   if (i==aimed) continue;
   using (GraphicsPath path=Wedge(i))
   using (SolidBrush fill=new SolidBrush(contrast?bg:(i%2==0?wedge:wedgeAlt)))
    g.FillPath(fill, path);
  }
  using (Pen sep=new Pen(line, Math.Max(1.2f, 1.5f*scale))) {
   sep.StartCap=LineCap.Round;
   sep.EndCap=LineCap.Round;
   for (int i=0; i<Count; i++) {
    float x1, y1, x2, y2;
    Polar(ri+3f*scale, StartDeg(i), out x1, out y1);
    Polar(ro-2f*scale, StartDeg(i), out x2, out y2);
    g.DrawLine(sep, x1, y1, x2, y2);
   }
  }
  if (aimed>=0) {
   using (GraphicsPath path=Wedge(aimed))
   using (SolidBrush fill=new SolidBrush(contrast?Color.FromArgb(36, 36, 36):wedgeOn)) {
    g.FillPath(fill, path);
    if (contrast) {
     using (Pen hot=new Pen(accent, Math.Max(2f, 2.4f*scale)))
      g.DrawPath(hot, path);
    }
   }
   DrawDwell(g);
  }
  using (Pen rim=new Pen(edge, Math.Max(1.2f, 1.4f*scale)))
   g.DrawEllipse(rim, cx-ro, cy-ro, ro*2f, ro*2f);
  float nx1, ny1, nx2, ny2;
  Polar(ro+3f*scale, -90f, out nx1, out ny1);
  Polar(ro+15f*scale, -90f, out nx2, out ny2);
  using (Pen notch=new Pen(accent, Math.Max(2f, 2.6f*scale))) {
   notch.StartCap=LineCap.Round;
   notch.EndCap=LineCap.Round;
   g.DrawLine(notch, nx1, ny1, nx2, ny2);
  }
  for (int i=0; i<Count; i++) {
   DrawIcon(g, i);
   DrawLabel(g, i);
  }
  if (aimed<0) return;
  float ax, ay;
  Polar(ro-8f*scale, aimDeg, out ax, out ay);
  float pr=Math.Max(3.2f, 4.4f*scale);
  using (SolidBrush core=new SolidBrush(ink))
   g.FillEllipse(core, ax-pr, ay-pr, pr*2f, pr*2f);
  using (Pen ring=new Pen(bg, Math.Max(1.2f, 1.5f*scale)))
   g.DrawEllipse(ring, ax-pr, ay-pr, pr*2f, pr*2f);
 }

 void DrawDwell(Graphics g) {
  float arcR=ro-8f*scale;
  RectangleF box=new RectangleF(cx-arcR, cy-arcR, arcR*2f, arcR*2f);
  float start=StartDeg(aimed)+4f;
  bool marked=feedback==aimed;
  Color hot=marked?okColor:accent;
  using (Pen dim=new Pen(contrast?edge:track, Math.Max(3f, 5.2f*scale))) {
   dim.StartCap=LineCap.Round;
   dim.EndCap=LineCap.Round;
   g.DrawArc(dim, box, start, 52f);
  }
  if (progress<=0.008) return;
  float sweep=(float)(Clamp01(progress)*52.0);
  if (!contrast) {
   using (Pen glow=new Pen(Color.FromArgb(64, hot), Math.Max(5f, 7f*scale))) {
    glow.StartCap=LineCap.Round;
    glow.EndCap=LineCap.Round;
    g.DrawArc(glow, box, start, sweep);
   }
  }
  using (Pen core=new Pen(hot, Math.Max(2.2f, 3.3f*scale))) {
   core.StartCap=LineCap.Round;
   core.EndCap=LineCap.Round;
   g.DrawArc(core, box, start, sweep);
  }
 }

 void DrawHub(Graphics g) {
  float cr=ri-8f*scale;
  using (SolidBrush fill=new SolidBrush(contrast?bg:hub))
   g.FillEllipse(fill, cx-cr, cy-cr, cr*2f, cr*2f);
  using (Pen border=new Pen(edge, Math.Max(1f, scale)))
   g.DrawEllipse(border, cx-cr, cy-cr, cr*2f, cr*2f);
  bool marked=aimed>=0&&feedback==aimed;
  if (marked) {
   using (Pen ring=new Pen(okColor, Math.Max(2f, 2.5f*scale)))
    g.DrawEllipse(ring, cx-cr+4f*scale, cy-cr+4f*scale, (cr-4f*scale)*2f, (cr-4f*scale)*2f);
  }
  string title=aimed>=0?Names[aimed]:"Head Dial";
  string sub=Subtitle();
  float check=marked?14f*scale:0f;
  float block=check+titleFont.Height+3f*scale+subFont.Height;
  float top=cy-block/2f;
  if (marked) {
   using (Pen pen=new Pen(okColor, Math.Max(1.7f, 2.1f*scale))) {
    pen.StartCap=LineCap.Round;
    pen.EndCap=LineCap.Round;
    pen.LineJoin=LineJoin.Round;
    float y=top+6f*scale;
    g.DrawLines(pen, new PointF[]{
     new PointF(cx-7f*scale, y),
     new PointF(cx-2.2f*scale, y+5f*scale),
     new PointF(cx+8f*scale, y-6f*scale)});
   }
  }
  float width=(ri-14f*scale)*2f;
  using (SolidBrush titleBrush=new SolidBrush(marked?okColor:ink))
  using (SolidBrush subBrush=new SolidBrush(marked?okColor:muted)) {
   g.DrawString(title, titleFont, titleBrush, new RectangleF(cx-width/2f, top+check, width, titleFont.Height+2f), centerFormat);
   g.DrawString(sub, subFont, subBrush, new RectangleF(cx-width/2f, top+check+titleFont.Height+3f*scale, width, subFont.Height+2f), centerFormat);
  }
 }

 void DrawHint(Graphics g) {
  string a, b;
  if (demo) {
   a="Simulated aim. It keeps turning on its own.";
   b="A choice stays here and is not sent.";
  } else {
   a="Left and right move around the dial. Enter or click chooses.";
   b="Esc, or a click away, cancels.";
  }
  float y=cy+ro+16f*scale;
  using (SolidBrush brush=new SolidBrush(muted)) {
   g.DrawString(a, hintFont, brush, new RectangleF(18f*scale, y, lw-36f*scale, hintFont.Height+4f), centerFormat);
   g.DrawString(b, hintFont, brush, new RectangleF(18f*scale, y+hintFont.Height+2f*scale, lw-36f*scale, hintFont.Height+4f), centerFormat);
  }
 }

 void DrawLabel(Graphics g, int slot) {
  RectangleF box=LabelBox(slot);
  using (SolidBrush brush=new SolidBrush(slot==aimed?accent:muted))
   g.DrawString(Names[slot], labelFont, brush, box, labelFormat);
 }

 void DrawIcon(Graphics g, int slot) {
  float x, y;
  Polar(rIcon, CenterDeg(slot), out x, out y);
  bool on=slot==aimed;
  Color color=on?accent:ink;
  GraphicsState state=g.Save();
  try {
   g.TranslateTransform((float)Math.Round(x), (float)Math.Round(y));
   g.ScaleTransform(scale, scale);
   if (contrast) {
    using (Pen ring=new Pen(on?accent:ink, 1.5f))
     g.DrawEllipse(ring, -16f, -16f, 32f, 32f);
   } else {
    using (SolidBrush chip=new SolidBrush(on?Color.FromArgb(58, accent):Color.FromArgb(26, 255, 255, 255)))
     g.FillEllipse(chip, -16f, -16f, 32f, 32f);
   }
   using (SolidBrush brush=new SolidBrush(color))
   using (Pen pen=new Pen(color, 2.25f)) {
    pen.StartCap=LineCap.Round;
    pen.EndCap=LineCap.Round;
    pen.LineJoin=LineJoin.Round;
    if (slot==VolumeUp||slot==VolumeDown||slot==Mute) Speaker(g, brush);
    if (slot==VolumeUp) {
     g.DrawLine(pen, 4.5f, 0f, 13f, 0f);
     g.DrawLine(pen, 8.75f, -4.4f, 8.75f, 4.4f);
    } else if (slot==VolumeDown) g.DrawLine(pen, 4.5f, 0f, 13f, 0f);
    else if (slot==Mute) Slash(g);
    else if (slot==NextTrack) Skip(g, brush, 1f);
    else if (slot==PreviousTrack) Skip(g, brush, -1f);
    else DrawPlayPause(g, brush);
   }
  } finally { g.Restore(state); }
 }

 static void Speaker(Graphics g, Brush brush) {
  g.FillRectangle(brush, -13f, -4.5f, 5.5f, 9f);
  g.FillPolygon(brush, new PointF[]{
   new PointF(-8f, -4.5f), new PointF(1f, -11f), new PointF(1f, 11f), new PointF(-8f, 4.5f)});
 }

 void Slash(Graphics g) {
  using (Pen cut=new Pen(Color.FromArgb(230, bg), 5f))
  using (Pen mark=new Pen(slash, 2.3f)) {
   cut.StartCap=cut.EndCap=mark.StartCap=mark.EndCap=LineCap.Round;
   g.DrawLine(cut, -2f, -12f, 12f, 12f);
   g.DrawLine(mark, -2f, -12f, 12f, 12f);
  }
 }

 static void Skip(Graphics g, Brush brush, float dir) {
  if (dir>0f) {
   g.FillPolygon(brush, new PointF[]{ new PointF(-10f, -8f), new PointF(-10f, 8f), new PointF(2f, 0f) });
   g.FillRectangle(brush, 5f, -8f, 3.3f, 16f);
  } else {
   g.FillRectangle(brush, -8.3f, -8f, 3.3f, 16f);
   g.FillPolygon(brush, new PointF[]{ new PointF(8f, -8f), new PointF(8f, 8f), new PointF(-4f, 0f) });
  }
 }

 static void DrawPlayPause(Graphics g, Brush brush) {
  g.FillPolygon(brush, new PointF[]{ new PointF(-13f, -7.5f), new PointF(-13f, 7.5f), new PointF(-3f, 0f) });
  g.FillRectangle(brush, 0.4f, -7.5f, 3.1f, 15f);
  g.FillRectangle(brush, 5.4f, -7.5f, 3.1f, 15f);
 }

 void Pill(Graphics g, string text, float y, Color fg, Color back) {
  SizeF size=g.MeasureString(text, badgeFont);
  float w=size.Width+18f*scale, h=Math.Max(20f*scale, size.Height);
  float x=cx-w/2f;
  using (GraphicsPath path=RoundRect(new RectangleF(x, y, w, h), h/2f))
  using (SolidBrush b=new SolidBrush(back))
  using (SolidBrush f=new SolidBrush(fg)) {
   g.FillPath(b, path);
   g.DrawString(text, badgeFont, f, new RectangleF(x, y, w, h), centerFormat);
  }
 }

 string Subtitle() {
  if (aimed>=0&&feedback==aimed) return demo?"Not sent":"Chosen";
  if (aimed<0) return demo?"Simulated":"Aim to begin";
  if (SimPlaying()&&simStage==0) return "Turning";
  if (progress>=0.995) return demo?"Held":"Ready";
  if (progress>0.02) return "Holding";
  return "Aimed";
 }

 bool SimPlaying() {
  return demo&&Visible&&DateTime.UtcNow>=simResumeAt&&!UserOwns();
 }

 bool UserOwns() {
  if (DateTime.UtcNow<keysUntil) return true;
  return pointerInside&&hover>=0;
 }

 void OnPulse(object sender, EventArgs e) {
  if (dead||pulse==null) return;
  DateTime now=DateTime.UtcNow;
  double dt=(now-lastTick).TotalSeconds;
  lastTick=now;
  if (dt<0||dt>0.05) dt=0.016;
  bool dirty=false;
  if (feedback>=0&&now>=feedbackUntil) { feedback=-1; dirty=true; Announce(); }
  if (!Visible) {
   if (!demo&&feedback<0) pulse.Stop();
   if (dirty) Invalidate();
   return;
  }
  if (demo&&now>=simResumeAt&&!UserOwns()) { Advance(dt); dirty=true; }
  if (dirty) Invalidate();
  if (!demo&&feedback<0) pulse.Stop();
 }

 void RestartDemo() {
  simFrom=0;
  simTarget=VolumeUp;
  simStage=1;
  simT=0;
  simResumeAt=DateTime.UtcNow;
  keysUntil=DateTime.MinValue;
  confirmUntil=DateTime.MinValue;
  pointerInside=false;
  hover=-1;
  feedback=-1;
  aimed=VolumeUp;
  progress=0;
  aimDeg=CenterDeg(VolumeUp);
  Announce();
 }

 void Advance(double dt) {
  if (dt<0) return;
  if (simStage==0) {
   simT+=dt;
   double u=simT/0.32;
   if (u>1) u=1;
   double eased=u*u*(3.0-2.0*u);
   aimDeg=CenterDeg(simFrom)+(float)(60.0*eased);
   int slot=SectorFromGdi(aimDeg);
   progress=0;
   if (slot!=aimed) { aimed=slot; Announce(); }
   if (u>=1) {
    simStage=1;
    simT=0;
    aimed=simTarget;
    aimDeg=CenterDeg(simTarget);
    Announce();
   }
   return;
  }
  if (simStage==1) {
   simT+=dt;
   aimed=simTarget;
   aimDeg=CenterDeg(simTarget);
   progress=simT/0.80;
   if (progress>1) progress=1;
   if (progress>=1) {
    feedback=simTarget;
    feedbackUntil=DateTime.UtcNow.AddMilliseconds(860);
    simStage=2;
    simT=0;
    Announce();
   }
   return;
  }
  simT+=dt;
  aimed=simTarget;
  progress=1;
  aimDeg=CenterDeg(simTarget);
  if (simT<0.86) return;
  feedback=-1;
  simFrom=simTarget;
  simTarget=(simTarget+1)%Count;
  simStage=0;
  simT=0;
  Announce();
 }

 void Step(int step) {
  int next;
  if (aimed<0) next=step>0?NextTrack:Mute;
  else {
   next=aimed+step;
   if (next<0) next+=Count;
   else if (next>=Count) next-=Count;
  }
  ArmManual(next);
 }

 void ArmManual(int slot) {
  if (slot<0||slot>=Count||dead) return;
  if (slot!=aimed) feedback=-1;
  aimed=slot;
  progress=0;
  aimDeg=CenterDeg(slot);
  keysUntil=DateTime.UtcNow.AddSeconds(5);
  pointerInside=false;
  hover=-1;
  PauseSim();
  Announce();
  Invalidate();
 }

 void Confirm(int slot) {
  if (slot<0||slot>=Count||dead||IsDisposed) return;
  DateTime now=DateTime.UtcNow;
  if (feedback==slot&&now<confirmUntil) return;
  confirmUntil=now.AddMilliseconds(420);
  if (slot!=aimed) feedback=-1;
  aimed=slot;
  progress=1;
  aimDeg=CenterDeg(slot);
  feedback=slot;
  feedbackUntil=now.AddMilliseconds(demo?1500:900);
  pointerInside=false;
  hover=-1;
  keysUntil=DateTime.UtcNow.AddSeconds(5);
  PauseSim();
  Announce();
  Invalidate();
  if (!demo) {
   Action<int> handler=Chosen;
   if (handler!=null) handler(slot);
  }
  if (dead||IsDisposed||pulse==null) return;
  if (!pulse.Enabled) pulse.Start();
 }

 void Cancel() {
  if (canceling||dead||!Visible) return;
  canceling=true;
  Hide();
  canceling=false;
 }

 void PauseSim() {
  if (!demo) return;
  simResumeAt=DateTime.UtcNow.AddSeconds(5);
 }

 void Announce() {
  string token=aimed.ToString()+"|"+feedback.ToString();
  string name=aimed>=0?Names[aimed]:"no command";
  AccessibleName=aimed>=0?"Head Dial, "+Names[aimed]:"Head Dial";
  AccessibleDescription=(demo?"Demo. Nothing is sent. ":"")
   +"Clockwise from the top: Volume up, Next track, Play/pause, Volume down, Previous track, Mute. Now "+name+".";
  if (token==lastAimed.ToString()+"|"+lastFeedback.ToString()&&IsHandleCreated) return;
  lastAimed=aimed;
  lastFeedback=feedback;
  if (!IsHandleCreated) return;
  try {
   AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
   AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
  } catch (InvalidOperationException) {}
 }

 void Palette() {
  try { contrast=SystemInformation.HighContrast; } catch (Exception) { contrast=false; }
  if (contrast) {
   bg=Color.Black; hub=Color.Black; wedge=Color.Black; wedgeAlt=Color.Black; wedgeOn=Color.FromArgb(24, 24, 24);
   ink=Color.White; muted=Color.White; accent=Color.Yellow; okColor=Color.Lime; amber=Color.Yellow;
   edge=Color.White; line=Color.White; slash=Color.Yellow; track=Color.White;
   return;
  }
  bg=Color.FromArgb(14, 16, 22);
  hub=Color.FromArgb(18, 21, 30);
  wedge=Color.FromArgb(28, 32, 42);
  wedgeAlt=Color.FromArgb(34, 39, 52);
  wedgeOn=Color.FromArgb(32, 64, 88);
  ink=Color.FromArgb(244, 246, 250);
  muted=Color.FromArgb(168, 176, 190);
  accent=Color.FromArgb(126, 206, 255);
  okColor=Color.FromArgb(128, 220, 176);
  amber=Color.FromArgb(255, 196, 112);
  edge=Color.FromArgb(62, 70, 86);
  line=Color.FromArgb(12, 14, 20);
  slash=Color.FromArgb(255, 138, 124);
  track=Color.FromArgb(58, 76, 96);
 }

 void LayoutAt(float dpi) {
  if (sizing) return;
  if (float.IsNaN(dpi)||float.IsInfinity(dpi)||dpi<72f) dpi=96f;
  int rounded=(int)Math.Round(dpi);
  if (rounded==lastDpi&&titleFont!=null) return;
  sizing=true;
  try {
   lastDpi=rounded;
   scale=dpi/96f;
   lw=LW*scale; lh=LH*scale;
   cx=LCX*scale; cy=LCY*scale;
   ro=LRO*scale; ri=LRI*scale;
   rIcon=LIcon*scale; rLabel=LLabel*scale;
   MakeFonts();
   BackColor=bg;
   MinimumSize=Size.Empty;
   MaximumSize=Size.Empty;
   ClientSize=new Size((int)Math.Ceiling(lw), (int)Math.Ceiling(lh));
   Size lockSize=Size;
   MinimumSize=lockSize;
   MaximumSize=lockSize;
   ApplyRegion();
   Invalidate();
  } finally { sizing=false; }
 }

 void MakeFonts() {
  Font badges=MakeFont(11f, true), labels=MakeFont(13f, false), titles=MakeFont(16f, true);
  Font subs=MakeFont(12.5f, false), hints=MakeFont(12.5f, false);
  Swap(ref badgeFont, badges);
  Swap(ref labelFont, labels);
  Swap(ref titleFont, titles);
  Swap(ref subFont, subs);
  Swap(ref hintFont, hints);
 }

 Font MakeFont(float pixels, bool semibold) {
  float size=Math.Max(8f, pixels*scale);
  if (semibold) {
   try { return new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel); }
   catch (ArgumentException) {}
   return new Font(FontFamily.GenericSansSerif, size, FontStyle.Bold, GraphicsUnit.Pixel);
  }
  try { return new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Pixel); }
  catch (ArgumentException) {}
  return new Font(FontFamily.GenericSansSerif, size, FontStyle.Regular, GraphicsUnit.Pixel);
 }

 static void Swap(ref Font slot, Font next) {
  Font prior=slot;
  slot=next;
  if (prior!=null) prior.Dispose();
 }

 void ApplyRegion() {
  if (ClientSize.Width<8||ClientSize.Height<8) return;
  using (GraphicsPath path=RoundRect(new RectangleF(0f, 0f, ClientSize.Width, ClientSize.Height), 28f*scale)) {
   Region next=new Region(path);
   Region prior=Region;
   Region=next;
   if (prior!=null) prior.Dispose();
  }
 }

 void Place() {
  Screen screen=Screen.FromPoint(Cursor.Position);
  if (screen==null) screen=Screen.PrimaryScreen;
  Rectangle area=screen.WorkingArea;
  Location=new Point(area.Left+(area.Width-Width)/2, area.Top+(area.Height-Height)/2);
 }

 int Hit(float x, float y) {
  for (int i=0; i<Count; i++) if (LabelBox(i).Contains(x, y)) return i;
  float dx=x-cx, dy=y-cy;
  float r=(float)Math.Sqrt(dx*dx+dy*dy);
  if (r<ri-6f*scale||r>ro+8f*scale) return -1;
  return Slot(Math.Atan2(dx, -dy)*180.0/Math.PI);
 }

 RectangleF LabelBox(int slot) {
  float x, y;
  Polar(rLabel, CenterDeg(slot), out x, out y);
  float w=LabelW*scale, h=LabelH*scale;
  return new RectangleF(x-w/2f, y-h/2f, w, h);
 }

 GraphicsPath Wedge(int slot) {
  GraphicsPath path=new GraphicsPath();
  float start=StartDeg(slot);
  path.AddArc(cx-ro, cy-ro, ro*2f, ro*2f, start, 60f);
  path.AddArc(cx-ri, cy-ri, ri*2f, ri*2f, start+60f, -60f);
  path.CloseFigure();
  path.FillMode=FillMode.Winding;
  return path;
 }

 void Polar(float radius, float gdiDeg, out float x, out float y) {
  double rad=gdiDeg*Math.PI/180.0;
  x=cx+(float)(Math.Cos(rad)*radius);
  y=cy+(float)(Math.Sin(rad)*radius);
 }

 static float CenterDeg(int slot) { return -90f+slot*60f; }
 static float StartDeg(int slot) { return -120f+slot*60f; }

 static int SectorFromGdi(float gdi) { return Slot(gdi+90.0); }

 // Clockwise degrees from straight up. The clockwise edge belongs to the next wedge.
 static int Slot(double clockwiseFromTop) {
  double ang=clockwiseFromTop%360.0;
  if (ang<0) ang+=360.0;
  int slot=(int)((ang+30.0)/60.0);
  if (slot<0||slot>5) return 0;
  return slot;
 }

 static double Clamp01(double value) {
  if (double.IsNaN(value)||double.IsInfinity(value)||value<0) return 0;
  if (value>1) return 1;
  return value;
 }

 static GraphicsPath RoundRect(RectangleF r, float radius) {
  GraphicsPath path=new GraphicsPath();
  float d=radius*2f;
  if (d<1f||d>r.Width||d>r.Height) { path.AddRectangle(r); return path; }
  path.AddArc(r.X, r.Y, d, d, 180f, 90f);
  path.AddArc(r.Right-d, r.Y, d, d, 270f, 90f);
  path.AddArc(r.Right-d, r.Bottom-d, d, d, 0f, 90f);
  path.AddArc(r.X, r.Bottom-d, d, d, 90f, 90f);
  path.CloseFigure();
  return path;
 }

 protected override void Dispose(bool disposing) {
  if (disposing&&!dead) {
   dead=true;
   if (pulse!=null) {
    pulse.Stop();
    pulse.Tick-=OnPulse;
    pulse.Dispose();
    pulse=null;
   }
   DropFont(ref badgeFont);
   DropFont(ref labelFont);
   DropFont(ref titleFont);
   DropFont(ref subFont);
   DropFont(ref hintFont);
   if (centerFormat!=null) { centerFormat.Dispose(); centerFormat=null; }
   if (labelFormat!=null) { labelFormat.Dispose(); labelFormat=null; }
  }
  base.Dispose(disposing);
 }

 static void DropFont(ref Font font) {
  if (font==null) return;
  font.Dispose();
  font=null;
 }
}
