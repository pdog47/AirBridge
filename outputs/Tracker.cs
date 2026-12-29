using System;
using System.Windows.Forms;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
partial class Macros {
 Process bridge;
 Button start,check,demo;
 Label info;
 bool testing,detected; CheckBox wpods,camera;
 public bool AirPodsConnected;
 int loadedGaze=100; NumericUpDown gazeScale;
 string TrackerPath {get{return Path.Combine(Application.StartupPath,"Tracker","aap-headtracker.exe");}}
 // Camera tracker mode: an external OpenTrack sender (for example the OpenTrack
 // webcam/neuralnet tracker) uses yaw for left/right and keeps roll near zero.
 // Head Mouse then steers from yaw instead of the bundled tracker's roll. Only
 // Head Mouse is affected; gestures and Head Dial keep the raw stream.
 bool CameraMode {get{return camera!=null&&camera.Checked;}}
 bool HeadMouseWpods {get{return bridge!=null&&wpods.Checked&&!CameraMode;}}
 public string MouseProfile {get{return HeadMouseWpods?"airpods-turn":CameraMode?"camera":"roll";}}
 Button AddBtn(string text,int x,int width,Action click){
 var button=new Button{Text=text,Bounds=new Rectangle(x,653,width,35),BackColor=Color.White,FlatStyle=FlatStyle.Flat};
 button.Click+=(s,e)=>click();Controls.Add(button);return button;}
 void SetupTracker(){
 wpods=Toggle("Use WPods service",24,694,185);wpods.Checked=true;
 camera=Toggle("Camera tracker (yaw)",24,730,185);camera.Checked=false;
 camera.CheckedChanged+=(s,e)=>{
  DisableHeadMouse("Head Mouse stopped because the tracker changed.",true);
  ResetHeadMouse();
 };
 Caption("Gaze range",216,730,110,30,10);
 gazeScale=new NumericUpDown{Minimum=10,Maximum=100,Value=loadedGaze,Bounds=new Rectangle(322,730,64,28)};Controls.Add(gazeScale);
 Caption("percent of your calibrated sweep; lower = less neck to cross the screen",396,730,262,32,9);
 check=AddBtn("Check AAP",24,148,()=>Launch(false,false));
 start=AddBtn("Start tracker",185,180,()=>{if(bridge!=null)StopTracker();else Launch(true,false);});
 demo=AddBtn("Test simulated nod",382,268,()=>Launch(false,true));
 info=Caption("Check AAP tests the selected service. Uncheck for MagicAAP. Camera tracker steers from yaw for webcam senders.",216,690,436,40,9);
 gazeScale.ValueChanged+=(s,e)=>{ApplyHeadMouseScale();Save();};
 Disposed+=(s,e)=>StopTracker();
 }
 Process OpenTracker(string args){
 var p=new ProcessStartInfo(TrackerPath,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(TrackerPath)};
 p.EnvironmentVariables["AIRBRIDGE_WPODS"]=wpods.Checked?"1":"0";p.EnvironmentVariables["AIRBRIDGE_PARENT"]="1";return Process.Start(p);
 }
 void StopTracker(){
 if(bridge==null)return;
 try{bridge.StandardInput.Close();}catch{}
 if(!IsDisposed)info.Text="Stopping tracking…";
 }
 async void Launch(bool run,bool simulation){
 if(bridge!=null||!check.Enabled)return;
 bool wasListening=listen.Checked;
 wpods.Enabled=check.Enabled=start.Enabled=demo.Enabled=false;
 try{
 if(!File.Exists(TrackerPath)){info.Text="Tracker executable missing.";return;}
 if(!simulation){
 info.Text="Checking Bluetooth service…";
 using(var p=OpenTracker(wpods.Checked?"wpods-check":"list")){
 var error=p.StandardError.ReadToEndAsync();var output=await p.StandardOutput.ReadToEndAsync();await error;
 if(IsDisposed)return;
 if(wpods.Checked){
 if(!output.Contains("WPods ready")){info.Text="WPods service unavailable. No Bluetooth changes made.";return;}
 info.Text="WPods available. Start tracker to calibrate AirPods Pro 3.";
 }else if(!output.Contains("status: openable")){
 info.Text=output.Contains("not openable: 50")?"AirPods detected. Windows error 50 — MagicAAP driver unavailable. Audio unchanged.":output.Contains("not openable")?"AAP interface unavailable or busy. Close any other tracker and retry.":"No AAP interface available. Check the AirPods connection and driver.";
 return;}
 if(!wpods.Checked)info.Text="AAP interface accessible. Face forward when starting tracking.";
 }
 if(!run)return;
 if(!AirPodsConnected){info.Text="Connect AirPods first. Speakers can stay selected.";return;}
 }
 testing=simulation;detected=false;ResetMotion();arm.Checked=false;arm.Enabled=!simulation;
 listen.Checked=true;if(socket==null){info.Text="UDP 4242 is unavailable.";return;}
 listen.Enabled=false;
 camera.Checked=false;camera.Enabled=false;
 bridge=OpenTracker(simulation?"airbridge-test":"bridge --host 127.0.0.1 --port 4242"+(wpods.Checked?" --start-format devmotion6":""));
 bridge.BeginOutputReadLine();bridge.BeginErrorReadLine();
 start.Text="Stop tracker";start.Enabled=!simulation;
 info.Text=simulation?"Simulated motion only. Macros disabled.":"Waiting for motion. Face forward for calibration. Enable macros after checking readings.";
 var active=bridge;
 await Task.Run(()=>active.WaitForExit());
 await Task.Delay(200);
 if(!IsDisposed)info.Text=simulation?(detected?"Passed — simulated double nod received from AAP Head Tracker. No hardware used.":"No simulated nod detected."):active.ExitCode!=0?"Tracker failed or channel busy. Live macros off.":"Tracker stopped. Live macros disarmed.";
 }catch(Exception ex){if(!IsDisposed)info.Text="Tracker error: "+ex.Message;}
 finally{
 if(bridge!=null){bridge.Dispose();bridge=null;if(!IsDisposed){arm.Checked=false;listen.Checked=wasListening;ResetMotion();}}
 testing=false;
 if(!IsDisposed){camera.Enabled=wpods.Enabled=arm.Enabled=listen.Enabled=check.Enabled=start.Enabled=demo.Enabled=true;start.Text="Start tracker";}
 }
 }
}
