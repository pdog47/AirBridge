// SPDX-License-Identifier: GPL-3.0-only
namespace AapHeadtracker;

// One writer, independent of motion packets so a stalled stream cannot delay stop.
internal sealed class EarSession {
    public volatile bool Reporting;
    volatile int setting;
    bool restore;
    string marker="";
    public static byte[] Detection(bool enabled) => [4,0,4,0,9,0,10,(byte)(enabled?1:2),0,0,0];
    public void Observe(byte[] packet){
        if(packet is [4,0,4,0,9,0,10,1 or 2,..]){
            setting=packet[7];
            Console.Error.WriteLine(setting==1?"stem:ear:device-on":"stem:ear:device-off");
        }
    }
    async Task Restore(WPodsTransport link){
        if(!restore)return;
        try{
            setting=0;
            await link.WritePacketAsync(Detection(true),CancellationToken.None);
            Console.Error.WriteLine("stem:ear:on-requested");
            File.Delete(marker);
            restore=false;
        }catch(Exception){Console.Error.WriteLine("stem:ear:restore-pending");}
    }
    public async Task Run(WPodsTransport link,CancellationToken stop,string? testDir=null){
        var dir=testDir??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AirBridge","EarRestore");
        marker=Path.Combine(dir,link.DeviceId.ToString("X12")+".pending");
        restore=File.Exists(marker);
        try{
            await Restore(link);
            while(!stop.IsCancellationRequested){
                int mode=StemReports.Mode;
                if(Reporting!=(mode!=0)){
                    if(mode==2&&!restore&&setting!=2){
                        try{
                            Directory.CreateDirectory(dir);
                            File.WriteAllText(marker,"restore");
                            restore=true;
                            await link.WritePacketAsync(Detection(false),CancellationToken.None);
                            Console.Error.WriteLine("stem:ear:off-requested");
                        }catch(Exception){Console.Error.WriteLine("stem:ear:off-failed");}
                    }else if(mode==2&&setting==2)Console.Error.WriteLine("stem:ear:already-off");
                    await link.WritePacketAsync(StemReports.Subscribe(mode!=0),CancellationToken.None);
                    Reporting=mode!=0;
                    Console.Error.WriteLine(Reporting?"stem:on":"stem:off");
                    if(!Reporting)await Restore(link);
                }
                await Task.Delay(50,stop);
            }
        }catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        catch(IOException){Console.Error.WriteLine("stem:ear:pipe-failed");}
        finally{
            await Restore(link);
            if(Reporting)try{await link.WritePacketAsync(StemReports.Subscribe(false),CancellationToken.None);}catch(Exception){}
            Reporting=false;
        }
    }
}
