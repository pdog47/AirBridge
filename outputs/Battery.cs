using System;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;
using Windows.Media.Control;
using Play=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

class Battery {
 BluetoothLEAdvertisementWatcher watcher;
 DateTime seen;
 string reading;
 public int Count=-1;
 public string Read(){return reading??"Waiting for a battery update";}
 public Action<int,string> Update;
 public void Start(){
 try{
 watcher=new BluetoothLEAdvertisementWatcher();
 watcher.Received+=(s,e)=>{
 if(e.RawSignalStrengthInDBm < -76)return;
 foreach(var m in e.Advertisement.ManufacturerData){
 if(m.CompanyId!=76 || m.Data.Length<8)continue;
 using(var reader=DataReader.FromBuffer(m.Data)){
 byte[] b=new byte[8];reader.ReadBytes(b);
 if(b[0]!=7||b[1]!=25||b[3]!=39||b[4]!=32)continue;
 Update(Ears(b[5]),"Buds  "+Percent(b[6]>>4)+"  /  "+Percent(b[6]&15)+"     Case  "+Percent(b[7]&15));
 }}};
 watcher.Start();
 }catch(Exception){}
 }
 public static int Ears(int state){return ((state>>1)&1)+((state>>3)&1);}
 public void Accept(int n,string s){Count=n;reading=s;seen=DateTime.UtcNow;}
 public void Check(){
 if(Count>=0&&(DateTime.UtcNow-seen).TotalSeconds>90){Count=-1;reading=null;}
 try{if(watcher!=null&&watcher.Status==BluetoothLEAdvertisementWatcherStatus.Aborted)watcher.Start();}catch(Exception){}
 }
 static string Percent(int n){return n>10?"–":(n*10)+"%";}
 public void Stop(){try{if(watcher!=null)watcher.Stop();}catch(Exception){}}
}

class Wear {
 GlobalSystemMediaTransportControlsSessionManager manager;
 GlobalSystemMediaTransportControlsSession paused;
 DateTime until;
 public string Note="";
 public int stable=-1;
 bool busy;
 int generation;
 public void Reset(){generation++;stable=-1;paused=null;Note="";}
 static async System.Threading.Tasks.Task<T> Wait<T>(Windows.Foundation.IAsyncOperation<T> op){while(op.Status==Windows.Foundation.AsyncStatus.Started)await System.Threading.Tasks.Task.Delay(30);return op.GetResults();}
 public async void Change(int n){
 if(busy)return;
 int old=stable;
 if(n==old)return;
 stable=n;
 if(old<0)return;
 bool remove=old==2&&n<2;
 if(!remove&&(n!=2||paused==null))return;
 busy=true;int token=generation;
 try{
 if(manager==null)manager=await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
 if(token!=generation)return;
 var session=manager.GetCurrentSession();
 if(session==null){paused=null;Note="No Windows media session";return;}
 var info=session.GetPlaybackInfo();
 if(remove){
 paused=null;Note="";
 if(info.PlaybackStatus!=Play.Playing)return;
 if(info.Controls.IsPauseEnabled&&await Wait(session.TryPauseAsync())){
 if(token!=generation)return;
 paused=session;until=DateTime.UtcNow.AddSeconds(45);Note="Paused by AirBridge";
 }else Note="Player declined pause";
 }else{
 var saved=paused;paused=null;Note="";
 if(session==saved&&DateTime.UtcNow<until&&info.PlaybackStatus==Play.Paused&&info.Controls.IsPlayEnabled)
 Note=await Wait(session.TryPlayAsync())?"Resumed":"Player declined resume";
 }
 }catch(Exception){Note="Media controls unavailable";paused=null;}
 finally{busy=false;}
 }
}

