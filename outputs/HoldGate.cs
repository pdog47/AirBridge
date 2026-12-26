using System;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;

class HoldGate {
 long pressed;
 public bool Active {get;private set;}
 public bool Used {get;private set;}
 public void Press(long t){if(Active)return;Active=true;Used=false;pressed=t;}
 public void Release(){Active=Used=false;}
 public bool Ready(long t){return Active&&!Used&&t-pressed>=160&&t-pressed<3500;}
 public bool Take(long t){if(!Ready(t))return false;Used=true;return true;}
}
partial class Macros {
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint flags,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
 const int keyId=781;
 ComboBox hold;
 HoldGate gate=new HoldGate();
 bool registered;
 Button baseline;
 Label lockState;
 long until;
 int[] seen=new int[8];
 int frames;
 int KeyCode {get{return (int)Keys.F1+hold.SelectedIndex;}}
 bool Held(){return registered&&(GetAsyncKeyState(KeyCode)&0x8000)!=0;}
 void SetupGuard(){
 hold=new ComboBox{Bounds=new Rectangle(340,20,72,30),DropDownStyle=ComboBoxStyle.DropDownList};
 for(int i=1;i<=11;i++)hold.Items.Add("F"+i);
 hold.SelectedIndex=7;Controls.Add(hold);
 hold.SelectedIndexChanged+=(s,e)=>{arm.Checked=false;Save();};
 lockState=Caption("Motion locked",24,599,405,40,10);
 baseline=new Button{Text="Desk test (60s)",Bounds=new Rectangle(447,602,203,34),BackColor=Color.White,FlatStyle=FlatStyle.Flat};
 baseline.Click+=(s,e)=>{
 if(until!=0){EndTest();return;}
 if(time.ElapsedMilliseconds-received>500){last.Text="Start the tracker before testing.";return;}
 arm.Checked=false;arm.Enabled=false;ResetMotion();seen=new int[8];frames=0;
 until=time.ElapsedMilliseconds+60000;baseline.Text="Finish desk test";last.Text="Look around normally. No live actions will be sent.";};
 Controls.Add(baseline);
 }
 void EndTest(){
 until=0;arm.Enabled=!testing;baseline.Text="Desk test (60s)";
 last.Text=frames==0?"No motion samples.":string.Format("Preview only: left {0}   right {1}   nod {2}   shake {3}   down {4}   up {5}   ({6} samples)",seen[0],seen[1],seen[2],seen[3],seen[6],seen[7],frames);
 }
 void RegisterGate(){
 gate.Release();ResetMotion();prev=-1;
 if(registered)UnregisterHotKey(Handle,keyId);
 registered=false;
 if(arm.Checked){
 if(until!=0||!RegisterHotKey(Handle,keyId,0x4000,(uint)KeyCode)){
 arm.Checked=false;last.Text="Cannot arm. Finish desk test or choose another key.";return;}
 registered=true;
 }
 last.Text=registered?"Hold "+hold.Text+" and gesture once. Release to lock.":"Live macros off";
 }
 protected override void WndProc(ref Message m){
 if(m.Msg==0x312&&m.WParam.ToInt32()==keyId){
 if(registered&&routed&&!gate.Active&&Held()&&time.ElapsedMilliseconds-received<350){
 gate.Press(time.ElapsedMilliseconds);ResetMotion();}
 return;}
 base.WndProc(ref m);
 }
 protected override void OnHandleDestroyed(EventArgs e){
 if(registered){UnregisterHotKey(Handle,keyId);registered=false;}
 base.OnHandleDestroyed(e);
 }
 void GateTick(){
 long t=time.ElapsedMilliseconds;
 if(until!=0&&t>=until)EndTest();
 if(gate.Active&&(!Held()||!routed||t-received>450)){gate.Release();ResetMotion();}
 lockState.Text=until!=0?"Preview only  •  "+((until-t+999)/1000)+"s left":!registered?"Motion locked  •  Select key and enable above":!gate.Active?"Locked  •  Hold "+hold.Text+" before moving":gate.Ready(t)?"Ready  •  One gesture":"Hold still briefly or release to reset";
 lockState.ForeColor=gate.Ready(t)?Color.SeaGreen:ForeColor;
 }
}
