// SPDX-License-Identifier: GPL-3.0-only
// Protocol and timing adapted from Matteo Gaudioso's MousePods controller
// (Apache-2.0, see MousePods/NOTICE). WPods transport, AirBridge motion rate.
namespace AapHeadtracker;

internal static class MousePodsStartup {
    static byte[] Host(byte generation) =>
        [4,0,4,0,0x17,0,0,8,0,0,8,0,0,generation,0,0,0,2,0,0];
    static byte[] Activity(byte seq,byte intervalLow,byte intervalHigh) =>
        [4,0,4,0,0x17,0,0,0,0x10,0,15,0,8,seq,0x42,11,8,14,16,2,26,5,1,intervalLow,intervalHigh,0,0];

    public static async Task Start(IAapTransport link,CancellationToken ct){
        await link.WritePacketAsync([0,0,4,0,1,0,2,0,0,0,0,0,0,0,0,0],ct);
        await Task.Delay(300,ct);
        await link.WritePacketAsync([4,0,4,0,0x4d,0,0xd7,0,0,0,0,0,0,0],ct);
        await Task.Delay(150,ct);
        await link.WritePacketAsync([4,0,4,0,15,0,255,255,255,255],ct);
        await Task.Delay(150,ct);
        await link.WritePacketAsync(Host(1),ct);
        await link.WritePacketAsync(StemReports.Subscribe(true),ct);
        try{
            await link.WritePacketAsync(Activity(1,0x40,0x9c),ct);
            try{
                await Task.Delay(250,ct);
                await link.WritePacketAsync(AapPackets.DevMotion6StartHeadTracking,ct);
            }finally{
                await link.WritePacketAsync(Activity(3,0,0),CancellationToken.None);
            }
            await link.WritePacketAsync(Host(2),ct);
        }catch{
            await link.WritePacketAsync(StemReports.Subscribe(false),CancellationToken.None);
            throw;
        }
    }

    // WPods supplies one AAP packet per message. Do not wait for the next
    // motion packet before processing wear or button notifications.
    public static async Task<bool> CheckMotion(IAapTransport link,EarSession ear,CancellationToken ct){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(2200);
        var buffer=new byte[4096];
        try{
            while(!deadline.IsCancellationRequested){
                int n=await link.ReadAsync(buffer,deadline.Token);
                if(n<=0)throw new IOException("AirPods channel closed during startup.");
                var packet=buffer[..n];
                ear.Observe(packet);
                if(HeadTrackingDecoder.IsHeadTrackingPacket(packet))return true;
            }
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){}
        ct.ThrowIfCancellationRequested();
        return false;
    }
}
