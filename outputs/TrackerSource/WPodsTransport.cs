using System.IO.Pipes;
using System.Security.Principal;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Buffers.Binary;

namespace AapHeadtracker;
internal interface IAapTransport : IDisposable {
    DeviceInterfaceCandidate Candidate { get; }
    string IoMode { get; }
    Task<int> ReadAsync(byte[] buffer, CancellationToken token);
    Task WritePacketAsync(byte[] packet, CancellationToken token);
}

// Local transport only. No adapter control, microphone creation or call audio commands.
internal sealed class WPodsTransport : IAapTransport {
    const string Name = "WPods.Aap";
    readonly NamedPipeClientStream pipe;
    public ulong DeviceId {get;private set;}
    readonly byte[] message = new byte[1707];
    public DeviceInterfaceCandidate Candidate => new("WPods", Guid.Empty, Name);
    public string IoMode => "message";
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern bool WaitNamedPipe(string name, uint timeout);
    public static bool Available => WaitNamedPipe(@"\\.\pipe\WPods.Aap", 10);
    static ulong Address() {
        using var devices = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\BTHPORT\Parameters\Devices");
        if (devices == null) throw new IOException("No Bluetooth pairings.");
        var matches = new List<ulong>();
        foreach (string id in devices.GetSubKeyNames()) {
            using var key = devices.OpenSubKey(id);
            if (key?.GetValue("Name") is byte[] value &&
                System.Text.Encoding.UTF8.GetString(value).Contains("AirPods", StringComparison.OrdinalIgnoreCase)
                && id.Length == 12 && ulong.TryParse(id, System.Globalization.NumberStyles.HexNumber,null,out ulong mac))
                matches.Add(mac);
        }
        return matches.Count == 1 ? matches[0] : throw new IOException("Expected exactly one paired AirPods device.");
    }
    WPodsTransport(string name) {
        pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
    }
    public static Task<WPodsTransport> Open(CancellationToken ct) => Connect(Name,Address(),ct);
    static async Task<WPodsTransport> Connect(string name,ulong address,CancellationToken ct) {
        var link = new WPodsTransport(name){DeviceId=address};
        try {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(9000);
            var token=timeout.Token;
            await link.pipe.ConnectAsync(1500,token);
            link.pipe.ReadMode=PipeTransmissionMode.Message;
            byte[] hello=new byte[10];
            hello[0]=65; hello[1]=80;
            BinaryPrimitives.WriteUInt64LittleEndian(hello.AsSpan(2),address);
            await link.pipe.WriteAsync(hello,token);
            int n=await link.Receive(token);
            if(n!=5||link.message[0]!=2)throw new IOException("Unexpected WPods response.");
            int error=BitConverter.ToInt32(link.message,1);
            if(error!=0)throw new IOException("WPods open error "+error);
            return link;
        } catch {link.Dispose();throw;}
    }
    async Task<int> Receive(CancellationToken ct) {
        int n=await pipe.ReadAsync(message.AsMemory(),ct);
        if(n==0||!pipe.IsMessageComplete)throw new IOException("WPods stream closed or invalid.");
        return n;
    }
    public async Task<int> ReadAsync(byte[] buffer,CancellationToken ct) {
        while(true) {
            int n=await Receive(ct);
            switch(message[0]){
                case 0 when n>1 && n<=1692:
                    Array.Copy(message,1,buffer,0,n-1);return n-1;
                case 1: return 0;
                case 3 when n==2 && message[1]==0: continue;
                case 3: throw new IOException("Call audio active. Tracking stopped.");
                default: throw new IOException("Unexpected service message.");
            }
        }
    }
    public async Task WritePacketAsync(byte[] packet,CancellationToken ct) {
        if(packet.Length is <1 or >1691 || packet[0]>=0xF0)throw new IOException("Rejected non-AAP command.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(1500);
        await pipe.WriteAsync(packet,deadline.Token);
    }
    public void Dispose()=>pipe.Dispose();
    public static async Task<int> Test(){
        using var timeout=new CancellationTokenSource(14000);
        var ct=timeout.Token;
        string name="AirBridge.Test."+Guid.NewGuid();
        using var server=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Message,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,8192,8192);
        var open=Connect(name,0x112233445566,ct);
        await server.WaitForConnectionAsync(ct);
        byte[] b=new byte[64];
        if(await server.ReadAsync(b,ct)!=10||Convert.ToHexString(b,0,10)!="41506655443322110000")throw new Exception("Hello");
        await server.WriteAsync(new byte[]{2,0,0,0,0},ct);
        using var client=await open;
        var startup=MousePodsStartup.Start(client,ct);
        foreach(string hex in new[]{
            "00000400010002000000000000000000","040004004D00D700000000000000",
            "040004000F00FFFFFFFF","0400040017000008000008000001000000020000",
            "040004000900390F000000","040004001700000010000F000801420B080E10021A0501409C0000",
            Convert.ToHexString(AapPackets.DevMotion6StartHeadTracking),
            "040004001700000010000F000803420B080E10021A050100000000",
            "0400040017000008000008000002000000020000"}){
            int count=await server.ReadAsync(b,ct);
            if(Convert.ToHexString(b,0,count)!=hex)throw new Exception("Startup sequence: "+hex);
        }
        await startup;
        byte[] motion=new byte[77];
        new byte[]{0,4,0,4,0,23,0,0,0,16,0,64,0,58,62,8,16,26,58,1}.CopyTo(motion,0);
        motion[28]=3;
        await server.WriteAsync(motion,ct);
        if(!await MousePodsStartup.CheckMotion(client,new EarSession(),ct))throw new Exception("Motion not recognized");
        if(await MousePodsStartup.CheckMotion(client,new EarSession(),ct))throw new Exception("No-motion fallback");
        Console.WriteLine("PASS MousePods startup, motion check and timeout");
        string testDir=Path.Combine(Path.GetTempPath(),name);
        async Task Expect(byte id,byte value){
            if(await server.ReadAsync(b,ct)!=11||b[6]!=id||b[7]!=value)throw new Exception("Unexpected control");
        }
        using(var end=new CancellationTokenSource()){
            var ear=new EarSession();
            StemReports.Mode=2;
            var loop=ear.Run(client,end.Token,testDir);
            await Expect(10,2);await Expect(57,15);
            ear.Observe([4,0,4,0,8,0,1]);
            await Expect(57,15);
            ear.Observe([4,0,4,0,8,0,1]);
            ear.Observe([4,0,4,0,8,0,2]);
            await Expect(57,15);
            await Task.Delay(100,ct);
            StemReports.Mode=0;
            await Expect(57,0);await Expect(10,1);
            ear.Observe(EarSession.Detection(false));
            StemReports.Mode=2;
            await Expect(57,15);
            StemReports.Mode=0;await Expect(57,0);
            ear.Observe(EarSession.Detection(true));
            StemReports.Mode=2;
            await Expect(10,2);await Expect(57,15);
            end.Cancel();await loop;
            await Expect(10,1);await Expect(57,0);
            StemReports.Mode=0;
        }
        // Simulate an earlier connection breaking after the off request.
        File.WriteAllText(Path.Combine(testDir,client.DeviceId.ToString("X12")+".pending"),"restore");
        using(var end=new CancellationTokenSource()){
            var loop=new EarSession().Run(client,end.Token,testDir);
            await Expect(10,1);end.Cancel();await loop;
        }
        Directory.Delete(testDir);
        Console.WriteLine("PASS ear setting, normal stop, prior off, shutdown and pending restoration");
        foreach(bool on in new[]{true,false}){
            await client.WritePacketAsync(StemReports.Subscribe(on),ct);
            if(await server.ReadAsync(b,ct)!=11||b[6]!=0x39||b[7]!=(on?15:0))throw new Exception("Stem control");
        }
        if(StemReports.Status([4,0,4,0,6,0,1,2])!="stem:wear:1,2"||
           StemReports.Status(StemReports.Subscribe(true))!="stem:control:0F"||
           StemReports.Status([4,0,4,0,25,0,8])!="stem:report:00,08"||
           StemReports.Status([4,0,4,0,9,0,5,2])!=null)throw new Exception("Stem diagnostics");
        for(byte i=5;i<=8;i++){
            await server.WriteAsync(new byte[]{0,4,0,4,0,25,0,i,0,4,0,4,0},ct);
            int length=await client.ReadAsync(b,ct);
            var packet=new AapStreamFramer().Push(b[..length]).Single();
            if(StemReports.Decode(packet)!=i-4)throw new Exception("Stem report");
        }
        await client.WritePacketAsync(new byte[]{4,0,4,0},ct);
        if(await server.ReadAsync(b,ct)!=4||b[0]!=4)throw new Exception("Send");
        await server.WriteAsync(new byte[]{3,0},ct);
        await server.WriteAsync(new byte[]{0,4,0,7},ct);
        if(await client.ReadAsync(b,ct)!=3||b[2]!=7)throw new Exception("Receive");
        await server.WriteAsync(new byte[]{3,1},ct);
        try{await client.ReadAsync(b,ct);throw new Exception("Call guard");}catch(IOException e)when(e.Message.Contains("Call audio")){}
        try{await client.WritePacketAsync(new byte[]{0xf1,1},ct);throw new Exception("Voice command");}catch(IOException e)when(e.Message.Contains("Rejected")){}
        Console.WriteLine("PASS: simulated WPods handshake, packet I/O, call stop and microphone command rejection.");
        return 0;
    }
}


