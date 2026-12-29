using System;
using System.Drawing;
using System.Drawing.Drawing2D;

using System.Windows.Forms;

static class Brand {
 internal static readonly Color Ink=Color.FromArgb(3,28,23), Accent=Color.FromArgb(4,61,46), Mist=Color.FromArgb(167,209,193);
 static readonly Bitmap Art=new Bitmap(typeof(Brand).Assembly.GetManifestResourceStream("AirBridge.png"));
 internal static void Round(Control c,int radius){
  Action update=()=>{
   int d=Math.Min(radius*2,Math.Min(c.Width,c.Height));
   if(d<2)return;
   using(var path=new GraphicsPath()){
    path.AddArc(0,0,d,d,180,90);path.AddArc(c.Width-d,0,d,d,270,90);
    path.AddArc(c.Width-d,c.Height-d,d,d,0,90);path.AddArc(0,c.Height-d,d,d,90,90);
    path.CloseFigure();c.Region=new Region(path);
   }
  };
  update();c.SizeChanged+=(s,e)=>update();
 }
 internal static void Title(Control parent,int x,int y,int w){
  var logo=new PictureBox{Bounds=new Rectangle(x,y,w,w/3),AccessibleName="AirBridge",AccessibleRole=AccessibleRole.Graphic};
  logo.Paint+=(s,e)=>{
   e.Graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
   e.Graphics.DrawImage(Art,logo.ClientRectangle);
  };
  Round(logo,13);parent.Controls.Add(logo);
 }
}

sealed class SlideSwitch:CheckBox {
 public SlideSwitch(){
  SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
  Cursor=Cursors.Hand;ForeColor=Brand.Ink;
 }
 protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
  int h=Math.Min(Height-6,(int)(22*g.DpiX/96f)),x=Width-2*h-4,y=(Height-h)/2;
  if(h<4)return;
  using(var b=new SolidBrush(!Enabled?Color.LightGray:Checked?Brand.Accent:Color.FromArgb(161,180,173))){
   g.FillEllipse(b,x,y,h,h);g.FillRectangle(b,x+h/2,y,h,h);g.FillEllipse(b,x+h,y,h,h);
  }
  g.FillEllipse(Brushes.White,x+(Checked?h:0)+3,y+3,h-6,h-6);
  TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,x-3,Height),Enabled?ForeColor:SystemColors.GrayText,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
  if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
 }
}

sealed class BudArt:Control {
 public BudArt(){AccessibleName="AirPods";AccessibleRole=AccessibleRole.Graphic;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(Width/80f,Height/80f);
  using(var edge=new Pen(Color.FromArgb(153,182,171),1.3f))
  using(var ink=new SolidBrush(Brand.Ink)){
   foreach(int side in new[]{1,-1}){
    var save=g.Save();g.TranslateTransform(side==1?25:55,34);g.ScaleTransform(side,1);g.RotateTransform(15);

    using(var stem=new Pen(Color.White,12){StartCap=LineCap.Round,EndCap=LineCap.Round})
    using(var rim=new Pen(edge.Color,14){StartCap=LineCap.Round,EndCap=LineCap.Round}){
     g.DrawLine(rim,0,0,0,31);g.DrawLine(stem,0,0,0,31);
    }
    g.FillEllipse(Brushes.White,-17,-19,31,29);g.DrawArc(edge,-17,-19,31,29,115,315);
    g.FillEllipse(ink,3,-13,8,14);g.FillEllipse(ink,-11,-12,8,4);g.FillEllipse(ink,-3,31,6,3);
    g.Restore(save);
   }
  }
 }
}

// Composite the actual window directly against the desktop.
static class WindowTint {
 public const int DefaultPercent=97;
 static double opacity=DefaultPercent/100.0;
 static Form tray,home;
 public static void Attach(Form f,bool primary){
  if(primary)home=f;else tray=f;
  Apply(f);
 }
 static void Apply(Form f){
  if(f!=null&&!f.IsDisposed)f.Opacity=SystemInformation.HighContrast?1:opacity;
 }
 public static void Set(int percent){
  opacity=Math.Max(.55,Math.Min(1,percent/100.0));
  Apply(home);Apply(tray);
 }
}
