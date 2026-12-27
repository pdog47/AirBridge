// Windows .NET Framework console check. Pass the built AirBridge.exe path.
// Uses generated speech only, never the microphone or the Windows pointer.
using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;

class VoiceBench {
 static int Main(string[] args) {
  var factory=Assembly.LoadFrom(args[0]).GetType("PointerVoice").GetMethod("CreateEngine");
  using(var engine=(SpeechRecognitionEngine)factory.Invoke(null,null))
  using(var audio=new MemoryStream())
  using(var voice=new SpeechSynthesizer())
  using(var done=new ManualResetEvent(false)) {
   voice.SetOutputToWaveStream(audio);
   for(int i=0;i<40;i++)voice.Speak("Mouse click.");
   voice.SetOutputToNull();
   audio.Position=0;
   var header=audio.ToArray();
   double seconds=(audio.Length-44)/(double)BitConverter.ToInt32(header,28);
   int accepted=0;
   Exception error=null;
   engine.SpeechRecognized+=(s,e)=>{
    if(e.Result.Text=="mouse click"&&e.Result.Confidence>=.90f)Interlocked.Increment(ref accepted);
   };
   engine.RecognizeCompleted+=(s,e)=>{error=e.Error;done.Set();};
   engine.SetInputToWaveStream(audio);
   var process=Process.GetCurrentProcess();
   var start=process.TotalProcessorTime;
   engine.RecognizeAsync(RecognizeMode.Multiple);
   if(!done.WaitOne(30000))return 2;
   if(error!=null)throw error;
   double cpu=(process.TotalProcessorTime-start).TotalSeconds;
   Console.WriteLine("Recognized {0}/40, audio {1:F2}s, CPU {2:F3}s ({3:F2}% of one core)",accepted,seconds,cpu,100*cpu/seconds);
   return accepted>0?0:1;
  }
 }
}
