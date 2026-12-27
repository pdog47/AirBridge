using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Harmless stand-in for AirBridge.exe. No-args exit leaves a restored copy idle.
// Parent and helper modes talk to UpdateInstaller only inside a temp folder.
static class UpdateInstallerFixture {
 [STAThread]
 static int Main(string[] args) {
  Environment.SetEnvironmentVariable("AIRBRIDGE_UPDATE_HOST", "1");
  string[] cmd = Environment.GetCommandLineArgs();
  if (UpdateInstaller.IsHelperRequest(cmd)) {
   UpdateInstaller.HandleHelper(cmd);
   return Environment.ExitCode;
  }
  if (args != null && args.Length == 1 && args[0] == "--airbridge-parent") return Parent();
  if (args != null && args.Length == 1 && args[0] == "--self-check") return UpdateInstaller.SelfCheck();
  return 0;
 }
 static int Parent() {
  string root = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_ROOT");
  string source = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_SOURCE_EXE");
  string hash = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_HASH");
  string version = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_VERSION");
  if (!UnderTemp(root) || !UnderTemp(source) || !UnderTemp(Application.ExecutablePath)) return 2;
  int code = 1;
  var form = new Form();
  form.ShowInTaskbar = false;
  form.FormBorderStyle = FormBorderStyle.FixedToolWindow;
  form.Opacity = 0;
  form.StartPosition = FormStartPosition.Manual;
  form.Location = new Point(-32000, -32000);
  form.ClientSize = new Size(1, 1);
  bool started = false;
  Action go = delegate {
   if (started) return;
   started = true;
   try {
    UpdateInstaller.Start(source, hash, version);
    code = 0;
   } catch (Exception ex) {
    code = 1;
    try { File.WriteAllText(Path.Combine(root, "parent.error"), ex.GetType().Name + ": " + ex.Message); }
    catch (Exception) {}
   }
   form.Close();
  };
  form.Shown += delegate { go(); };
  var timer = new Timer();
  timer.Interval = 200;
  timer.Tick += delegate { timer.Stop(); go(); };
  form.Load += delegate { timer.Start(); };
  Application.Run(form);
  timer.Dispose();
  return code;
 }
 static bool UnderTemp(string path) {
  if (string.IsNullOrWhiteSpace(path)) return false;
  try {
   string full = Path.GetFullPath(path);
   string temp = Path.GetFullPath(Path.GetTempPath());
   if (!temp.EndsWith("\\")) temp += "\\";
   return full.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
  } catch (Exception) { return false; }
 }
}
