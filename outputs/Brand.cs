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

// Keep the compositor surface separate from WinForms' GDI child windows.
// This window never activates, takes input or appears in the task switcher.
sealed class Frost:Form {
 readonly Form front;
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);
 [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
 static extern int DwmExtendFrameIntoClientArea(IntPtr h,ref Insets margins);
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
 struct Insets {public int left,right,top,bottom;}
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
  base.WndProc(ref m);
 }
 Frost(Form f){
  front=f;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  StartPosition=FormStartPosition.Manual;BackColor=Color.Black;
  TopMost=f.TopMost;Bounds=f.Bounds;
 }
 bool syncing;
 void Align(object sender,EventArgs e){
  if(syncing||IsDisposed)return;
  syncing=true;
  try{
   if(front.IsDisposed||!front.IsHandleCreated||!front.Visible||front.WindowState==FormWindowState.Minimized){Hide();return;}
   var b=front.Bounds;
   if(!Visible){Bounds=b;Show();}
   SetWindowPos(Handle,front.Handle,b.X,b.Y,b.Width,b.Height,0x10|0x200);
  }finally{syncing=false;}
 }
 public static void Attach(Form f){
  if(SystemInformation.HighContrast)return;
  Frost layer=null;
  try{
   const string key=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
   if(object.Equals(Microsoft.Win32.Registry.GetValue(key,"EnableTransparency",1),0))return;
   layer=new Frost(f);
   int acrylic=3;var inset=new Insets{left=-1};
   if(DwmSetWindowAttribute(layer.Handle,38,ref acrylic,4)!=0 ||
      DwmExtendFrameIntoClientArea(layer.Handle,ref inset)!=0){
    layer.Dispose();f.Opacity=.91;return;
   }
   Brand.Round(layer,24);
   f.Opacity=.78;
   f.VisibleChanged+=layer.Align;f.Activated+=layer.Align;
   f.LocationChanged+=layer.Align;f.SizeChanged+=layer.Align;
   f.HandleDestroyed+=(s,e)=>{if(!layer.IsDisposed)layer.Hide();};
   f.Disposed+=(s,e)=>layer.Dispose();
   layer.Align(null,EventArgs.Empty);
  }catch(Exception){if(layer!=null)layer.Dispose();f.Opacity=1;}
 }
}
