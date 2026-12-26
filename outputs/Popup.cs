using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
class Popup:Form{
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
 Timer anim=new Timer{Interval=16};
 DateTime started;
 int bottom;float scale;
 string detail;
 bool dark;
 public Popup(Action open){
 FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
 dark=(int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;
 BackColor=dark?Color.FromArgb(37,38,42):Color.FromArgb(249,250,252);
 ForeColor=dark?Color.White:Color.FromArgb(28,30,33);
 using(var g=CreateGraphics())scale=g.DpiX/96f;
 Size=new Size((int)(356*scale),(int)(116*scale));
 int v=2;DwmSetWindowAttribute(Handle,33,ref v,4);
 Cursor=Cursors.Hand;Click+=(s,e)=>{Hide();anim.Stop();open();};
 anim.Tick+=(s,e)=>{double t=(DateTime.UtcNow-started).TotalMilliseconds;
 if(t>5200){Hide();anim.Stop();return;}
 double a=Math.Min(1,Math.Min(t/210,(5200-t)/230));Opacity=Math.Max(0,a);Top=bottom+(int)(18*(1-a)*(1-a));};}
 public void UpdateText(string text){detail=text;Invalidate();} public void ShowStatus(string text){
 detail=text;var area=Screen.PrimaryScreen.WorkingArea;bottom=area.Bottom-Height-16;
 Location=new Point(area.Right-Width-16,bottom);started=DateTime.UtcNow;Opacity=0;Invalidate();Show();anim.Start();}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 using(var disc=new SolidBrush(dark?Color.FromArgb(46,68,85):Color.FromArgb(217,236,251)))
 g.FillEllipse(disc,17,22,72,72);
 foreach(int d in new[]{-1,1}){
 var save=g.Save();g.TranslateTransform(53+d*13,55);g.RotateTransform(-d*14);
 using(var edge=new Pen(Color.FromArgb(164,178,192),10))
 using(var stem=new Pen(Color.White,8)){
 edge.StartCap=edge.EndCap=stem.StartCap=stem.EndCap=System.Drawing.Drawing2D.LineCap.Round;
 g.DrawLine(edge,0,0,0,20);g.DrawLine(stem,0,0,0,20);}
 g.FillEllipse(Brushes.White,-10,-13,21,21);g.DrawEllipse(Pens.LightSlateGray,-10,-13,21,21);
 g.FillEllipse(Brushes.WhiteSmoke,-6-d*8,-9,11,13);g.FillEllipse(Brushes.DarkSlateGray,d*4-2,-8,4,8);g.Restore(save);}
 using(var fg=new SolidBrush(ForeColor))
 using(var small=new Font("Segoe UI",12,GraphicsUnit.Pixel))
 using(var bold=new Font("Segoe UI Semibold",19,GraphicsUnit.Pixel)){
 g.FillEllipse(Brushes.MediumSeaGreen,105,24,8,8);
 g.DrawString("Connected",small,fg,118,19);g.DrawString("AirPods Pro",bold,fg,102,40);
 g.DrawString(detail,small,fg,103,75);}
 }
}

