using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Replaces this install's AirBridge.exe after that process exits.
// The command line never names a target. An inherited pipe binds the target to the running image before exit.
static class UpdateInstaller {
 public const string HelperSwitch = "--airbridge-apply";
 public const string ErrorName = "AirBridge.update.error";
 public static Action Quiesce;
 const string InstallName = "AirBridge.exe";
 const string StagedName = "AirBridge.exe.staged";
 const string BackupName = "AirBridge.exe.bak";
 static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
 static FileStream PendingHold;

 sealed class Job {
  public int Pid, Stay;
  public long Started;
  public string Version, Hash, Source, Target, Nonce;
  public bool AllowIdle;
 }

 public static bool IsHelperRequest(string[] args) {
  if (args == null || args.Length != 4) return false;
  if (!string.Equals(args[1], HelperSwitch, StringComparison.Ordinal)) return false;
  return PipeHandle(args[2]) && PipeHandle(args[3]);
 }
 public static bool HandleHelper(string[] args) {
  if (!IsHelperRequest(args)) return false;
  try { Environment.ExitCode = HelperSession(args[2], args[3]); }
  catch (Exception) { Environment.ExitCode = 1; }
  return true;
 }
 public static string ReadError() {
  try {
   string path = Path.Combine(Path.GetDirectoryName(CurrentExePath()), ErrorName);
   if (!File.Exists(path)) {
    string alt = Path.Combine(RealRoot(), "update.error");
    if (!File.Exists(alt)) return null;
    path = alt;
   }
   string text = File.ReadAllText(path).Trim();
   if (text.Length == 0) return null;
   return text.Length > 500 ? text.Substring(0, 500) : text;
  } catch (Exception) { return null; }
 }
 // Shows and clears any error a past update left behind. Called once on
 // startup so a failed install explains itself instead of silently keeping
 // the old copy. The helper writes beside the exe first and falls back to
 // LocalAppData when the install folder refuses writes.
 public static void ShowPendingError() {
  string message = ReadError();
  if (string.IsNullOrEmpty(message)) return;
  try { MessageBox.Show(message, "AirBridge update", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
  catch (Exception) {}
  try { ClearError(Path.GetDirectoryName(CurrentExePath())); } catch (Exception) {}
  try { ClearOwned(RealRoot()); } catch (Exception) {}
 }
 public static void StopBundledTracker() {
  try { StopTrackerUnder(Path.GetDirectoryName(CurrentExePath())); }
  catch (Exception) {}
 }
 public static void Start(string verifiedExePath, string sha256Hex, string version) {
  if (!Application.MessageLoop) throw new InvalidOperationException("Install and restart must run on the application thread.");
  RefuseRealHelper();
  string current = CurrentExePath();
  Job job = Validate(verifiedExePath, sha256Hex, version, current);
  string root = FixedRoot();
  string pending = null;
  try {
   pending = PrepareFiles(root, job, current);
   try { if (Quiesce != null) Quiesce(); }
   catch (Exception) { throw new InvalidOperationException("AirBridge could not close its tracker safely. Nothing was replaced."); }
   job.Target = Full(CurrentExePath());
   job.Pid = Process.GetCurrentProcess().Id;
   job.Started = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks;
   job.Stay = 1;
   job.Nonce = NewNonce();
   WriteExclusive(pending, Pack(job));
   // shortcut: helper image stays in LocalAppData\AirBridge\update\helper until the next copy, a running exe cannot delete itself.
   Handshake(Path.Combine(root, "helper", InstallName), job);
  } catch (InvalidOperationException) {
   ReleasePending();
   TryDelete(pending);
   throw;
  } catch (Exception) {
   ReleasePending();
   TryDelete(pending);
   throw new InvalidOperationException("The update helper could not be started. Nothing was replaced.");
  }
 }

 static string RealRoot() {
  string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  return Path.Combine(local, "AirBridge", "update");
 }
 static string FixedRoot() {
#if AIRBRIDGE_TEST
  string over = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_ROOT");
  if (!string.IsNullOrEmpty(over)) {
   try {
    string full = Path.GetFullPath(over);
    if (UnderTemp(full) && !SamePath(full, RealRoot())) return full;
   } catch (Exception) {}
  }
#endif
  return RealRoot();
 }
 static void RefuseRealHelper() {
#if AIRBRIDGE_TEST
  if (Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_HOST") == "1" && !UnderTemp(FixedRoot()))
   throw new InvalidOperationException("Test helper refused the real update folder.");
#endif
 }
 static string CurrentExePath() {
  try {
   string path = Application.ExecutablePath;
   if (string.IsNullOrEmpty(path)) path = Process.GetCurrentProcess().MainModule.FileName;
   return Path.GetFullPath(path);
  } catch (Exception) {
   return Process.GetCurrentProcess().MainModule.FileName;
  }
 }
 static string PendingPath(string root) { return Path.Combine(root, "pending.txt"); }
 static string GateName(string root) { return "Local\\AirBridgeUpdate-" + HashText(root).Substring(0, 16); }

 static Job Validate(string verifiedExePath, string sha256Hex, string version, string currentExe) {
  string current, source;
  try {
   current = Full(currentExe);
   source = Full(verifiedExePath);
  } catch (InvalidOperationException) { throw; }
  catch (Exception) { throw new InvalidOperationException("The download path is not a file AirBridge can install."); }
  if (!File.Exists(current) || !string.Equals(Path.GetFileName(current), InstallName, StringComparison.OrdinalIgnoreCase))
   throw new InvalidOperationException("AirBridge can only replace its own AirBridge.exe.");
  if (Under(current, FixedRoot())) throw new InvalidOperationException("AirBridge can only replace its own AirBridge.exe.");
  if (!File.Exists(source)) throw new InvalidOperationException("The download path is not a file AirBridge can install.");
  if (ProtectedName(source)) throw new InvalidOperationException("Preferences and settings cannot be replaced.");
  if (SamePath(source, current)) throw new InvalidOperationException("The download is the running program. Nothing was replaced.");
  if (!GoodVersion(version)) throw new InvalidOperationException("The version text is not usable.");
  string hash = NormalizeHash(sha256Hex);
  if (hash == null) throw new InvalidOperationException("The digest is not a SHA-256 hash.");
  string got;
  try { got = HashFile(source); }
  catch (Exception) { throw new InvalidOperationException("The downloaded file does not match the official digest."); }
  if (!HashEquals(got, hash)) throw new InvalidOperationException("The downloaded file does not match the official digest.");
  if (!LooksLikeExe(source)) throw new InvalidOperationException("The download is not AirBridge. Nothing was replaced.");
  var job = new Job();
  job.Version = version;
  job.Hash = hash;
  job.Source = source;
  job.Target = current;
  job.Stay = 1;
  return job;
 }
 static string PrepareFiles(string root, Job job, string current) {
  Directory.CreateDirectory(root);
  string pending = PendingPath(root);
  if (Busy(pending)) throw new InvalidOperationException("An update is already in progress.");
  string helperDir = Path.Combine(root, "helper");
  Directory.CreateDirectory(helperDir);
  string helper = Path.Combine(helperDir, InstallName);
  try { File.Copy(current, helper, true); }
  catch (Exception) {
   TryDelete(pending);
   throw new InvalidOperationException("The update helper could not be started. Nothing was replaced.");
  }
  job.Target = Full(current);
  return pending;
 }
 static bool Busy(string pending) {
  if (!File.Exists(pending)) return false;
  try {
   string text;
   using (var fs = new FileStream(pending, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
   using (var sr = new StreamReader(fs, Utf8)) text = sr.ReadToEnd();
   Job job = Parse(text);
   if (job == null) return false;
   return ProcessAlive(job.Pid, job.Started);
  } catch (IOException) { return true; }
  catch (UnauthorizedAccessException) { return true; }
  catch (Exception) { return false; }
 }
 static bool ProcessAlive(int pid, long started) {
  if (pid <= 0) return false;
  try {
   using (Process p = Process.GetProcessById(pid)) {
    if (p.HasExited) return false;
    long seen;
    try { seen = p.StartTime.ToUniversalTime().Ticks; }
    catch (Exception) { return false; }
    return seen == started;
   }
  } catch (ArgumentException) { return false; }
  catch (Exception) { return false; }
 }
 static bool PipeHandle(string text) {
  if (string.IsNullOrEmpty(text) || text.Length > 16) return false;
  for (int i = 0; i < text.Length; i++) if (text[i] < '0' || text[i] > '9') return false;
  long value;
  if (!long.TryParse(text, out value) || value <= 0) return false;
  return true;
 }
 static void WriteExclusive(string pending, string text) {
  ReleasePending();
  byte[] bytes = Utf8.GetBytes(text);
  var fs = new FileStream(pending, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
  try {
   fs.Write(bytes, 0, bytes.Length);
   fs.Flush();
   PendingHold = fs;
  } catch (Exception) {
   try { fs.Dispose(); } catch (Exception) {}
   throw;
  }
 }
 static void ReleasePending() {
  if (PendingHold == null) return;
  try { PendingHold.Dispose(); } catch (Exception) {}
  PendingHold = null;
 }
 static void Handshake(string helper, Job job) {
  var toChild = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
  var fromChild = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
  Process child = null;
  try {
   string readHandle = toChild.GetClientHandleAsString();
   string writeHandle = fromChild.GetClientHandleAsString();
   var psi = new ProcessStartInfo();
   psi.FileName = helper;
   psi.Arguments = HelperSwitch + " " + readHandle + " " + writeHandle;
   psi.UseShellExecute = false;
   psi.CreateNoWindow = true;
   psi.WorkingDirectory = Path.GetDirectoryName(helper);
   child = Process.Start(psi);
   if (child == null) throw new InvalidOperationException("The update helper could not be started. Nothing was replaced.");
   toChild.DisposeLocalCopyOfClientHandle();
   fromChild.DisposeLocalCopyOfClientHandle();
   using (var writer = new StreamWriter(toChild, Utf8, 1024)) {
    writer.Write(Pack(job));
    writer.Flush();
   }
   toChild = null;
   string ack = ReadPipe(fromChild, 8000);
   if (!string.Equals(ack.Trim(), "ok", StringComparison.Ordinal))
    throw new InvalidOperationException("The update helper could not be started. Nothing was replaced.");
  } catch (Exception) {
   try { if (child != null && !child.HasExited) child.Kill(); } catch (Exception) {}
   throw;
  } finally {
   if (child != null) child.Dispose();
   if (toChild != null) toChild.Dispose();
   fromChild.Dispose();
  }
 }
 static int HelperSession(string readHandle, string writeHandle) {
  string root;
  try { RefuseRealHelper(); root = FixedRoot(); }
  catch (Exception) { return 1; }
  string text;
  try {
   using (var pipe = new AnonymousPipeClientStream(PipeDirection.In, readHandle))
    text = ReadPipe(pipe, 8000);
  } catch (Exception) {
   WriteOwned(root, "The update request could not be read. Nothing was replaced.");
   return 1;
  }
  Job job = Parse(text);
  if (job == null || !BindRunning(job, root)) {
   TryAck(writeHandle, "no");
   WriteOwned(root, "Refused an update that did not target this AirBridge.exe. Nothing was replaced.");
   return 1;
  }
  if (!TryAck(writeHandle, "ok")) {
   WriteOwned(root, "The update helper could not be started. Nothing was replaced.");
   return 1;
  }
  return ApplyBound(root, job, 45000, 5000);
 }
 static bool TryAck(string handle, string word) {
  try {
   using (var pipe = new AnonymousPipeClientStream(PipeDirection.Out, handle))
   using (var writer = new StreamWriter(pipe, Utf8, 128)) {
    writer.Write(word);
    writer.Flush();
   }
   return true;
  } catch (Exception) { return false; }
 }
 static string ReadPipe(Stream stream, int timeoutMs) {
  var buf = new MemoryStream();
  Exception err = null;
  using (var done = new ManualResetEvent(false)) {
   var th = new Thread(delegate() {
    try {
     var b = new byte[256];
     int n;
     while ((n = stream.Read(b, 0, b.Length)) > 0) buf.Write(b, 0, n);
    } catch (Exception ex) { err = ex; }
    finally { done.Set(); }
   });
   th.IsBackground = true;
   th.Start();
   if (!done.WaitOne(timeoutMs)) {
    try { stream.Dispose(); } catch (Exception) {}
    throw new InvalidOperationException("The update helper could not be started. Nothing was replaced.");
   }
  }
  if (err != null) throw err;
  return Utf8.GetString(buf.ToArray());
 }
 static bool BindRunning(Job job, string root) {
  if (job == null || !GoodNonce(job.Nonce) || !SafeTarget(job.Target, root)) return false;
  if (!SeparateDownload(job)) return false;
  if (job.Pid <= 0 || job.Pid == Process.GetCurrentProcess().Id) return false;
  try {
   using (Process p = Process.GetProcessById(job.Pid)) {
    if (p.HasExited) return false;
    long seen;
    try { seen = p.StartTime.ToUniversalTime().Ticks; }
    catch (Exception) { return false; }
    if (seen != job.Started) return false;
    string image;
    try { image = Path.GetFullPath(p.MainModule.FileName); }
    catch (Exception) { return false; }
    if (!SamePath(image, job.Target)) return false;
   }
  } catch (Exception) { return false; }
  string got;
  try { got = HashFile(job.Source); }
  catch (Exception) { return false; }
  return HashEquals(got, job.Hash) && LooksLikeExe(job.Source);
 }
 static int ApplyBound(string root, Job job, int waitMs, int launchMs) {
  using (var gate = new Mutex(false, GateName(root))) {
   bool own = false;
   try { own = gate.WaitOne(0); }
   catch (AbandonedMutexException) { own = true; }
   if (!own) {
    WriteOwned(root, "An update is already running.");
    return 1;
   }
   try { return ApplyBoundOwned(root, job, waitMs, launchMs); }
   finally { try { gate.ReleaseMutex(); } catch (Exception) {} }
  }
 }
 static int ApplyBoundOwned(string root, Job job, int waitMs, int launchMs) {
  if (job == null || !GoodNonce(job.Nonce) || !SafeTarget(job.Target, root)) {
   WriteOwned(root, "Refused an update that did not target this AirBridge.exe. Nothing was replaced.");
   return 1;
  }
  if (job.Pid <= 0 && !job.AllowIdle) {
   WriteOwned(root, "Refused an update that did not target this AirBridge.exe. Nothing was replaced.");
   return 1;
  }
  string dir = Path.GetDirectoryName(job.Target);
  if (job.Pid > 0 && !WaitGone(job.Pid, job.Started, waitMs)) {
   WriteError(dir, "AirBridge did not close. The update was not applied.");
   return 1;
  }
#if AIRBRIDGE_TEST
  MaybeTamperPending(root, job);
#endif
  if (!ConsumePending(root, job)) {
   WriteError(dir, "Refused an update that did not target this AirBridge.exe. Nothing was replaced.");
   TryRelaunch(job);
   return 1;
  }
  StopTrackerUnder(dir);
  if (!WaitUnlocked(job.Target, waitMs < 10000 ? waitMs : 10000)) {
   WriteError(dir, "AirBridge.exe was still in use. The update was not applied.");
   TryRelaunch(job);
   return 1;
  }
  if (!SeparateDownload(job)) {
   WriteError(dir, "The download is not a separate AirBridge.exe. Nothing was replaced.");
   TryRelaunch(job);
   return 1;
  }
  string got;
  try { got = HashFile(job.Source); }
  catch (Exception) {
   WriteError(dir, "The download could not be checked. Nothing was replaced.");
   TryRelaunch(job);
   return 1;
  }
  if (!HashEquals(got, job.Hash) || !LooksLikeExe(job.Source)) {
   WriteError(dir, "The download no longer matches the official digest. Nothing was replaced.");
   TryRelaunch(job);
   return 1;
  }
  Dictionary<string, string> before;
  try { before = Snap(dir); }
  catch (Exception) {
   WriteError(dir, "Settings could not be checked. Nothing was replaced.");
   TryRelaunch(job);
   return 1;
  }
  string staged = Path.Combine(dir, StagedName);
  string backup = Path.Combine(dir, BackupName);
  bool replaced = false;
  try {
   TryDelete(staged);
   File.Copy(job.Source, staged, true);
   if (!HashEquals(HashFile(staged), job.Hash)) throw new InvalidOperationException("The staged copy does not match the official digest.");
#if AIRBRIDGE_TEST
   MaybeTamperStaged(staged);
#endif
   if (!HashEquals(HashFile(job.Source), job.Hash)) throw new InvalidOperationException("The download no longer matches the official digest. Nothing was replaced.");
   if (!HashEquals(HashFile(staged), job.Hash)) throw new InvalidOperationException("The staged copy does not match the official digest.");
   if (File.Exists(backup)) File.Delete(backup);
   ClearReadOnly(job.Target);
   File.Replace(staged, job.Target, backup, true);
   replaced = true;
   if (!HashEquals(HashFile(job.Target), job.Hash)) throw new InvalidOperationException("The installed file does not match the official digest.");
   if (!SameSnap(before, dir)) throw new InvalidOperationException("A settings file changed. The previous AirBridge was kept.");
   if (!LaunchOk(job.Target, dir, job.Stay == 1, launchMs)) throw new InvalidOperationException("The new version did not start. The previous AirBridge was restored.");
   ClearError(dir);
   ClearOwned(root);
   TryDelete(backup);
   CleanupSource(job.Source, dir);
   return 0;
  } catch (Exception ex) {
   TryDelete(staged);
   if (replaced) {
    bool back = false;
    try { back = Restore(backup, job.Target); }
    catch (Exception) { back = false; }
    if (back) TryRelaunch(job);
    WriteError(dir, back ? Clean(ex.Message) : "Update failed and the previous copy could not be restored.");
   } else {
    WriteError(dir, Clean(ex.Message));
    TryRelaunch(job);
   }
   return 1;
  }
 }
 static bool ConsumePending(string root, Job job) {
  if (job == null || !GoodNonce(job.Nonce)) return false;
  if (NonceUsed(root, job.Nonce)) return false;
  string pending = PendingPath(root);
  if (!File.Exists(pending)) return false;
  string text;
  try { text = File.ReadAllText(pending); }
  catch (Exception) { return false; }
  Job disk = Parse(text);
  if (disk == null || !string.Equals(disk.Nonce, job.Nonce, StringComparison.Ordinal)) return false;
  MarkNonce(root, job.Nonce);
  TryDelete(pending);
  return SameJob(disk, job);
 }
 static bool SameJob(Job disk, Job job) {
  if (disk == null || job == null) return false;
  if (disk.Pid != job.Pid || disk.Started != job.Started || disk.Stay != job.Stay) return false;
  if (!string.Equals(disk.Version, job.Version, StringComparison.Ordinal)) return false;
  if (!HashEquals(disk.Hash, job.Hash) || !string.Equals(disk.Nonce, job.Nonce, StringComparison.Ordinal)) return false;
  if (!SamePath(disk.Source, job.Source) || !SamePath(disk.Target, job.Target)) return false;
  return true;
 }
 static string UsedPath(string root) { return Path.Combine(root, "used-nonces.txt"); }
 static bool NonceUsed(string root, string nonce) {
  string path = UsedPath(root);
  if (!File.Exists(path)) return false;
  string text;
  try { text = File.ReadAllText(path); }
  catch (Exception) { return true; }
  if (text.Length > 1024 * 1024) return true;
  string[] lines = text.Replace("\r", "").Split('\n');
  for (int i = 0; i < lines.Length; i++) if (lines[i] == nonce) return true;
  return false;
 }
 static void MarkNonce(string root, string nonce) {
  Directory.CreateDirectory(root);
  if (NonceUsed(root, nonce)) return;
  File.AppendAllText(UsedPath(root), nonce + "\n", Utf8);
 }
 static string NewNonce() {
  byte[] buf = new byte[16];
  using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(buf);
  return Hex(buf);
 }
 static bool GoodNonce(string text) {
  if (text == null || text.Length != 32) return false;
  for (int i = 0; i < text.Length; i++) {
   char c = text[i];
   bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
   if (!hex) return false;
  }
  return true;
 }
 static bool UnderTemp(string full) {
  string temp = Path.GetFullPath(Path.GetTempPath());
  if (!temp.EndsWith("\\")) temp += "\\";
  return full.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
 }
 static bool SeparateDownload(Job job) {
  if (ProtectedName(job.Source) || SamePath(job.Source, job.Target)) return false;
  if (!File.Exists(job.Source)) return false;
  return true;
 }
 static bool SafeTarget(string target, string root) {
  string full;
  try { full = Path.GetFullPath(target); }
  catch (Exception) { return false; }
  if (!File.Exists(full)) return false;
  if (!string.Equals(Path.GetFileName(full), InstallName, StringComparison.OrdinalIgnoreCase)) return false;
  if (ProtectedName(full)) return false;
  if (Under(full, root)) return false;
  return true;
 }
 static bool WaitGone(int pid, long started, int waitMs) {
  if (pid <= 0) return true;
  if (pid == Process.GetCurrentProcess().Id) return false;
  try {
   using (Process p = Process.GetProcessById(pid)) {
    long seen;
    try { seen = p.StartTime.ToUniversalTime().Ticks; }
    catch (Exception) { return true; }
    if (seen != started) return true;
    if (p.HasExited) return true;
    return p.WaitForExit(waitMs);
   }
  } catch (ArgumentException) { return true; }
  catch (Exception) { return false; }
 }
 static bool WaitUnlocked(string path, int waitMs) {
  int start = Environment.TickCount;
  while (true) {
   try {
    using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true;
   } catch (IOException) {}
   catch (UnauthorizedAccessException) {}
   if (unchecked(Environment.TickCount - start) >= waitMs) return false;
   Thread.Sleep(50);
  }
 }
 static bool LaunchOk(string target, string dir, bool mustStay, int launchMs) {
  Process child;
  try { child = StartExe(target, dir); }
  catch (Exception) { return false; }
  if (child == null) return false;
  using (child) {
   bool exited = child.WaitForExit(launchMs);
   if (!exited) return true;
   if (mustStay) return false;
   return child.ExitCode == 0;
  }
 }
 static Process StartExe(string target, string dir) {
  var psi = new ProcessStartInfo();
  psi.FileName = target;
  psi.Arguments = "";
  psi.UseShellExecute = false;
  psi.CreateNoWindow = true;
  psi.WorkingDirectory = dir;
  return Process.Start(psi);
 }
 static void TryRelaunch(Job job) {
  if (job == null || job.Pid <= 0) return;
  try { using (StartExe(job.Target, Path.GetDirectoryName(job.Target))) {} }
  catch (Exception) {}
 }
 static bool Restore(string backup, string target) {
  if (!File.Exists(backup)) return false;
  string want = HashFile(backup);
  ClearReadOnly(target);
  File.Copy(backup, target, true);
  if (!HashEquals(HashFile(target), want)) return false;
  TryDelete(backup);
  return true;
 }
 static void CleanupSource(string source, string installDir) {
  if (Under(source, installDir)) return;
  string parent = null;
  try { parent = Path.GetDirectoryName(source); }
  catch (Exception) {}
  TryDelete(source);
  try {
   if (string.IsNullOrEmpty(parent)) return;
   string temp = Path.GetFullPath(Path.GetTempPath());
   if (!temp.EndsWith("\\")) temp += "\\";
   string name = Path.GetFileName(parent);
   if (name == null || !name.StartsWith("AirBridge-", StringComparison.Ordinal)) return;
   string full = Path.GetFullPath(parent);
   if (!full.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) return;
   if (Directory.GetFileSystemEntries(full).Length == 0) Directory.Delete(full, false);
  } catch (Exception) {}
 }
 static Dictionary<string, string> Snap(string dir) {
  var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
  // A portable install may share Downloads with large or locked files.
  // Only read AirBridge's own settings before and after replacement.
  foreach (string name in SettingsFiles) {
   string file = Path.Combine(dir, name);
   if (File.Exists(file)) map[name] = HashFile(file);
  }
  return map;
 }
 static bool SameSnap(Dictionary<string, string> before, string dir) {
  Dictionary<string, string> after = Snap(dir);
  if (after.Count != before.Count) return false;
  foreach (var kv in before) {
   string got;
   if (!after.TryGetValue(kv.Key, out got) || got != kv.Value) return false;
  }
  return true;
 }
 static readonly string[] SettingsFiles = {
  "Preferences.txt", "AirBridge.routing.txt", "AirBridge.buds.txt",
  "AirBridge.pointer.txt", "AirBridge.release.url", "AirBridge.airmouse.txt",
  "AirBridge.headmouse.txt", "AirBridge.headmouse.desktop.txt",
  "AirBridge.headmouse.airpods-turn.txt", "AirBridge.headmouse.roll.txt", "AirBridge.headmouse.camera.txt"
 };
 static bool ProtectedName(string path) {
  string name = Path.GetFileName(path);
  return Array.Exists(SettingsFiles, item => item.Equals(name, StringComparison.OrdinalIgnoreCase));
 }
 static void StopTrackerUnder(string installDir) {
  if (string.IsNullOrEmpty(installDir)) return;
  string tracker;
  try { tracker = Path.GetFullPath(Path.Combine(installDir, "Tracker", "aap-headtracker.exe")); }
  catch (Exception) { return; }
  Process[] found;
  try { found = Process.GetProcessesByName("aap-headtracker"); }
  catch (Exception) { return; }
  foreach (Process p in found) {
   try {
    string path = p.MainModule.FileName;
    if (!SamePath(path, tracker)) continue;
    if (!p.WaitForExit(2000)) {
     try { p.Kill(); }
     catch (Exception) {}
     p.WaitForExit(2000);
    }
   } catch (Exception) {}
   finally { p.Dispose(); }
  }
 }

 static string Pack(Job job) {
  return "2\n" + job.Pid + "\n" + job.Started + "\n" + job.Stay + "\n" + job.Version + "\n" + job.Hash + "\n" + job.Source + "\n" + job.Target + "\n" + job.Nonce;
 }
 static Job Parse(string text) {
  if (string.IsNullOrEmpty(text)) return null;
  if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
  string[] lines = text.Replace("\r", "").Split('\n');
  if (lines.Length > 0 && lines[lines.Length - 1].Length == 0) {
   var trim = new string[lines.Length - 1];
   Array.Copy(lines, trim, trim.Length);
   lines = trim;
  }
  if (lines.Length != 9 || lines[0] != "2") return null;
  for (int i = 0; i < lines.Length; i++) if (lines[i].Length > 32768) return null;
  int pid, stay;
  long started;
  if (!int.TryParse(lines[1], out pid) || pid < 0) return null;
  if (!long.TryParse(lines[2], out started)) return null;
  if (!int.TryParse(lines[3], out stay) || (stay != 0 && stay != 1)) return null;
  if (!GoodVersion(lines[4])) return null;
  string hash = NormalizeHash(lines[5]);
  if (hash == null || !GoodNonce(lines[8])) return null;
  string source, target;
  try { source = Full(lines[6]); target = Full(lines[7]); }
  catch (Exception) { return null; }
  var job = new Job();
  job.Pid = pid;
  job.Started = started;
  job.Stay = stay;
  job.Version = lines[4];
  job.Hash = hash;
  job.Source = source;
  job.Target = target;
  job.Nonce = lines[8];
  job.AllowIdle = false;
  return job;
 }
 static string Full(string path) {
  if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("The download path is not a file AirBridge can install.");
  if (path.IndexOf('"') >= 0 || path.IndexOf('\r') >= 0 || path.IndexOf('\n') >= 0) throw new InvalidOperationException("The download path is not a file AirBridge can install.");
  string full = Path.GetFullPath(path);
  if (!Path.IsPathRooted(full)) throw new InvalidOperationException("The download path is not a file AirBridge can install.");
  return full;
 }
 static bool GoodVersion(string version) {
  if (string.IsNullOrEmpty(version) || version.Length > 32) return false;
  for (int i = 0; i < version.Length; i++) {
   char c = version[i];
   if (c >= '0' && c <= '9') continue;
   if (c == '.' || c == 'v' || c == 'V') continue;
   return false;
  }
  int digit = 0;
  for (int i = 0; i < version.Length; i++) if (version[i] >= '0' && version[i] <= '9') digit++;
  return digit > 0;
 }
 static string NormalizeHash(string hex) {
  if (string.IsNullOrWhiteSpace(hex)) return null;
  string text = hex.Trim();
  if (text.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) text = text.Substring(7).Trim();
  var sb = new StringBuilder(64);
  for (int i = 0; i < text.Length; i++) {
   char c = text[i];
   if (c == ' ' || c == '\t') continue;
   if (c >= 'A' && c <= 'F') c = (char)(c + 32);
   bool hexit = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
   if (!hexit) return null;
   sb.Append(c);
  }
  return sb.Length == 64 ? sb.ToString() : null;
 }
 static bool HashEquals(string a, string b) {
  if (a == null || b == null || a.Length != b.Length) return false;
  int diff = 0;
  for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
  return diff == 0;
 }
 static string HashFile(string path) {
  using (var sha = SHA256.Create())
  using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
   return Hex(sha.ComputeHash(fs));
  }
 }
 static string HashText(string text) {
  using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(Utf8.GetBytes(text ?? "")));
 }
 static string Hex(byte[] hash) {
  var sb = new StringBuilder(hash.Length * 2);
  for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
  return sb.ToString();
 }
 static bool LooksLikeExe(string path) {
  try {
   using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
    if (fs.Length < 64) return false;
    return fs.ReadByte() == 'M' && fs.ReadByte() == 'Z';
   }
  } catch (Exception) { return false; }
 }
 static bool Under(string path, string dir) {
  try {
   string full = Path.GetFullPath(path);
   string root = Path.GetFullPath(dir);
   if (!root.EndsWith("\\")) root += "\\";
   return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
  } catch (Exception) { return false; }
 }
 static bool SamePath(string a, string b) {
  try {
   string x = Path.GetFullPath(a).TrimEnd('\\');
   string y = Path.GetFullPath(b).TrimEnd('\\');
   return string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
  } catch (Exception) { return false; }
 }
 static void ClearReadOnly(string path) {
  FileAttributes attr = File.GetAttributes(path);
  if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
 }
 static void WriteError(string dir, string message) {
  try { File.WriteAllText(Path.Combine(dir, ErrorName), Clean(message), Utf8); return; }
  catch (Exception) {}
  WriteOwned(RealRoot(), message);
 }
 static void WriteOwned(string root, string message) {
  try {
   Directory.CreateDirectory(root);
   File.WriteAllText(Path.Combine(root, "update.error"), Clean(message), Utf8);
  } catch (Exception) {}
 }
 static void ClearError(string dir) { TryDelete(Path.Combine(dir, ErrorName)); }
 static void ClearOwned(string root) { TryDelete(Path.Combine(root, "update.error")); }
 static string Clean(string message) {
  if (string.IsNullOrEmpty(message)) return "The update failed. Nothing was left half-installed.";
  string text = message.Replace("\r", " ").Replace("\n", " ").Trim();
  if (text.Length > 300) text = text.Substring(0, 300);
  return text;
 }
 static void TryDelete(string path) {
  try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
  catch (Exception) {}
 }

#if AIRBRIDGE_TEST
 static int StagedFaults;
 static int Apply(string root, int waitMs, int launchMs) {
  string text = File.ReadAllText(PendingPath(root));
  Job job = Parse(text);
  if (job == null) return 1;
  job.AllowIdle = true;
  return ApplyBound(root, job, waitMs, launchMs);
 }
 static void MaybeTamperPending(string root, Job job) {
  string mode = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_TAMPER");
  if (!string.Equals(mode, "target", StringComparison.Ordinal)) return;
  string other = Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_OTHER");
  if (string.IsNullOrWhiteSpace(other)) return;
  var forged = new Job();
  forged.Pid = job.Pid;
  forged.Started = job.Started;
  forged.Stay = job.Stay;
  forged.Version = job.Version;
  forged.Hash = job.Hash;
  forged.Source = job.Source;
  forged.Nonce = job.Nonce;
  forged.Target = Full(other);
  File.WriteAllText(PendingPath(root), Pack(forged), Utf8);
 }
 static void MaybeTamperStaged(string staged) {
  bool env = string.Equals(Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_TAMPER"), "digest", StringComparison.Ordinal);
  if (!env && StagedFaults <= 0) return;
  if (StagedFaults > 0) StagedFaults--;
  byte[] data = File.ReadAllBytes(staged);
  if (data.Length < 64) return;
  data[data.Length / 2] ^= 0x5A;
  File.WriteAllBytes(staged, data);
 }
 public static int SelfCheck() {
  int bad = 0;
  string work = Path.Combine(Path.GetTempPath(), "airbridge-update-" + Guid.NewGuid().ToString("N"));
  string realBefore = null;
  try {
   Directory.CreateDirectory(work);
   realBefore = TreeStamp(RealRoot());
   if (HelperSwitch.IndexOf('\\') >= 0 || HelperSwitch.IndexOf('/') >= 0 || HelperSwitch.IndexOf(':') >= 0) Miss(ref bad, "switch");
   if (IsHelperRequest(new string[] { "C:\\Temp\\AirBridge.exe", HelperSwitch })) Miss(ref bad, "helper flag bare");
   if (!IsHelperRequest(new string[] { "C:\\Temp\\AirBridge.exe", HelperSwitch, "101", "202" })) Miss(ref bad, "helper handles");
   if (IsHelperRequest(new string[] { "C:\\Temp\\AirBridge.exe", HelperSwitch, "101", "C:\\Temp\\AirBridge.exe" })) Miss(ref bad, "handle path");
   if (IsHelperRequest(new string[] { "C:\\Temp\\AirBridge.exe", HelperSwitch, "0", "202" })) Miss(ref bad, "handle zero");
   if (IsHelperRequest(new string[] { "C:\\Temp\\AirBridge.exe", HelperSwitch, "C:\\Windows\\System32\\notepad.exe" })) Miss(ref bad, "extra target arg");
   if (IsHelperRequest(new string[] { "C:\\Temp\\AirBridge.exe" })) Miss(ref bad, "no flag");
   if (HandleHelper(new string[] { "AirBridge.exe", HelperSwitch, "C:\\Windows\\System32\\notepad.exe" })) Miss(ref bad, "helper ignored a path");
   if (HandleHelper(new string[] { "AirBridge.exe" })) Miss(ref bad, "helper without flag");
   string stubs = Path.Combine(work, "stubs");
   Directory.CreateDirectory(stubs);
   if (!CompileStub(stubs, "exit0", "class P{static int Main(){return 0;}}")) { Miss(ref bad, "stub 0"); return bad; }
   if (!CompileStub(stubs, "exit1", "class P{static int Main(){return 1;}}")) { Miss(ref bad, "stub 1"); return bad; }
   if (!CompileStub(stubs, "stay", "class P{static int Main(){System.Threading.Thread.Sleep(20000);return 0;}}")) { Miss(ref bad, "stub stay"); return bad; }
   string exit0 = Path.Combine(stubs, "exit0.exe");
   string exit1 = Path.Combine(stubs, "exit1.exe");
   string stay = Path.Combine(stubs, "stay.exe");
   string hashed = Path.Combine(work, "hashed");
   Directory.CreateDirectory(hashed);
   File.Copy(exit0, Path.Combine(hashed, InstallName), true);
   string good = Path.Combine(hashed, InstallName);
   string digest = HashFile(good);
   try { Validate(good, "sha256:" + digest.ToUpperInvariant(), "0.17.11", good); Miss(ref bad, "same path"); }
   catch (InvalidOperationException) {}
   try { Validate(good, digest, "0.17.11", Path.Combine(hashed, "other.exe")); Miss(ref bad, "current name"); }
   catch (InvalidOperationException) {}
   File.Copy(exit0, Path.Combine(hashed, "Preferences.txt"), true);
   try { Validate(Path.Combine(hashed, "Preferences.txt"), HashFile(Path.Combine(hashed, "Preferences.txt")), "0.17.11", good); Miss(ref bad, "prefs source"); }
   catch (InvalidOperationException) {}
   try { Validate(good, new string('a', 64), "0.17.11", good); Miss(ref bad, "mismatch"); }
   catch (InvalidOperationException) {}
   try { Validate(good, digest, "0.11.1\\calc", good); Miss(ref bad, "version"); }
   catch (InvalidOperationException) {}
   try { Validate(good, "1234", "0.17.11", good); Miss(ref bad, "short hash"); }
   catch (InvalidOperationException) {}
   if (Parse("1\n0\n0\n0\n0.11.1\n" + digest + "\n" + good + "\n" + good) != null) Miss(ref bad, "v1 pending");
   string other = Path.Combine(work, "other");
   Directory.CreateDirectory(other);
   File.Copy(exit1, Path.Combine(other, InstallName), true);
   try { Validate(good, "sha256: " + digest, "v0.11.1", Path.Combine(other, InstallName)); }
   catch (InvalidOperationException) { Miss(ref bad, "valid plan"); }
   CheckSuccess(ref bad, work, exit0, exit1);
   CheckMismatch(ref bad, work, exit0, exit1);
   CheckRefusedName(ref bad, work, exit0);
   CheckRestore(ref bad, work, exit0, exit1, 0);
   CheckRestore(ref bad, work, exit1, exit0, 1);
   CheckStay(ref bad, work, stay, exit0);
   CheckTracker(ref bad, work, stay);
   CheckBind(ref bad, work, stay, exit0);
   CheckSwappedTarget(ref bad, work, exit0);
   CheckStagedRecheck(ref bad, work, exit0, exit1);
   CheckStaleReplay(ref bad, work, exit0, exit1);
   CheckRealHelper(ref bad, work, exit0, exit1, stay);
  } catch (Exception ex) {
   Miss(ref bad, "threw " + ex.GetType().Name + " " + ex.Message);
  } finally {
   try { KillUnder(work); } catch (Exception) {}
   if (realBefore != null && TreeStamp(RealRoot()) != realBefore) Miss(ref bad, "real helper state changed");
   bool removed = false;
   try { if (bad == 0) { Directory.Delete(work, true); removed = true; } }
   catch (Exception) {}
   if (!removed) Console.WriteLine("WORK " + work);
  }
  if (bad != 0) Console.WriteLine("update-install bad=" + bad);
  else Console.WriteLine("update-install bad=0");
  return bad;
 }
 static void CheckSuccess(ref int bad, string work, string exit0, string exit1) {
  string root = Path.Combine(work, "state-ok");
  string install = Path.Combine(work, "install-ok");
  string download = Path.Combine(work, "download-ok", InstallName);
  Directory.CreateDirectory(install);
  File.Copy(exit1, Path.Combine(install, InstallName), true);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit0, download, true);
  WritePrefs(install);
  File.WriteAllText(Path.Combine(install, ErrorName), "stale", Utf8);
  string want = HashFile(download);
  WriteJob(root, JobOf(0, 0, download, Path.Combine(install, InstallName), want));
  using (File.Open(Path.Combine(install, "Notes.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) {
   if (Apply(root, 1000, 800) != 0) Miss(ref bad, "update with locked unrelated file");
  }
  var snapshot = Snap(install);
  File.WriteAllText(Path.Combine(install, "unrelated.download"), "changed", Utf8);
  if (!SameSnap(snapshot, install)) Miss(ref bad, "unrelated download changed settings snapshot");
  foreach (string name in new[]{"AirBridge.airmouse.txt","AirBridge.headmouse.camera.txt","AirBridge.pointer.txt"}) {
   string path = Path.Combine(install, name);
   File.WriteAllText(path, "calibration", Utf8);
   if (!ProtectedName(path) || SameSnap(snapshot, install)) Miss(ref bad, "unprotected setting " + name);
   snapshot = Snap(install);
  }
  if (!HashEquals(HashFile(Path.Combine(install, InstallName)), want)) Miss(ref bad, "success bytes");
  if (!PrefsSame(install)) Miss(ref bad, "success prefs");
  if (File.Exists(Path.Combine(install, ErrorName))) Miss(ref bad, "success error");
  if (File.Exists(download)) Miss(ref bad, "source cleanup");
  if (File.Exists(Path.Combine(install, BackupName)) || File.Exists(Path.Combine(install, StagedName))) Miss(ref bad, "success leftover");
 }
 static void CheckMismatch(ref int bad, string work, string exit0, string exit1) {
  string root = Path.Combine(work, "state-bad");
  string install = Path.Combine(work, "install-bad");
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, InstallName);
  File.Copy(exit0, target, true);
  string download = Path.Combine(work, "download-bad", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit1, download, true);
  WritePrefs(install);
  string before = HashFile(target);
  WriteJob(root, JobOf(0, 0, download, target, HashFile(exit0)));
  if (Apply(root, 1000, 800) == 0) Miss(ref bad, "mismatch code");
  if (!HashEquals(HashFile(target), before)) Miss(ref bad, "mismatch bytes");
  if (!PrefsSame(install)) Miss(ref bad, "mismatch prefs");
  string err = File.Exists(Path.Combine(install, ErrorName)) ? File.ReadAllText(Path.Combine(install, ErrorName)) : "";
  if (err.IndexOf("digest", StringComparison.OrdinalIgnoreCase) < 0) Miss(ref bad, "mismatch error");
 }
 static void CheckRefusedName(ref int bad, string work, string exit0) {
  string root = Path.Combine(work, "state-name");
  string install = Path.Combine(work, "install-name");
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, "notepad.exe");
  File.Copy(exit0, target, true);
  string before = HashFile(target);
  WriteJob(root, JobOf(0, 0, exit0, target, HashFile(exit0)));
  if (Apply(root, 1000, 400) == 0) Miss(ref bad, "name code");
  if (!HashEquals(HashFile(target), before)) Miss(ref bad, "name bytes");
  if (File.Exists(Path.Combine(install, ErrorName))) Miss(ref bad, "name wrote beside target");
 }
 static void CheckRestore(ref int bad, string work, string oldExe, string newExe, int stay) {
  string tag = stay == 1 ? "stay-exit" : "exit-1";
  string root = Path.Combine(work, "state-" + tag);
  string install = Path.Combine(work, "install-" + tag);
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, InstallName);
  File.Copy(oldExe, target, true);
  string download = Path.Combine(work, "download-" + tag, InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(newExe, download, true);
  WritePrefs(install);
  string before = HashFile(target);
  WriteJob(root, JobOf(stay, 0, download, target, HashFile(download)));
  if (Apply(root, 1000, 800) == 0) Miss(ref bad, tag + " code");
  if (!HashEquals(HashFile(target), before)) Miss(ref bad, tag + " restored");
  if (!PrefsSame(install)) Miss(ref bad, tag + " prefs");
  if (!File.Exists(Path.Combine(install, ErrorName))) Miss(ref bad, tag + " error");
 }
 static void CheckStay(ref int bad, string work, string stay, string oldExe) {
  string root = Path.Combine(work, "state-live");
  string install = Path.Combine(work, "install-live");
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, InstallName);
  File.Copy(oldExe, target, true);
  string download = Path.Combine(work, "download-live", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(stay, download, true);
  WritePrefs(install);
  string want = HashFile(download);
  WriteJob(root, JobOf(1, 0, download, target, want));
  try {
   if (Apply(root, 1000, 1500) != 0) Miss(ref bad, "live code");
   if (!HashEquals(HashFile(target), want)) Miss(ref bad, "live bytes");
   if (!PrefsSame(install)) Miss(ref bad, "live prefs");
   if (File.Exists(Path.Combine(install, ErrorName))) Miss(ref bad, "live error");
  } finally { KillImage(target); }
 }
 static void CheckTracker(ref int bad, string work, string stay) {
  string install = Path.Combine(work, "install-tracker");
  string tracker = Path.Combine(install, "Tracker", "aap-headtracker.exe");
  Directory.CreateDirectory(Path.GetDirectoryName(tracker));
  File.Copy(stay, tracker, true);
  var psi = new ProcessStartInfo(tracker);
  psi.UseShellExecute = false;
  psi.CreateNoWindow = true;
  Process child = Process.Start(psi);
  try {
   if (child.WaitForExit(200)) { Miss(ref bad, "tracker already left"); return; }
   StopTrackerUnder(install);
   if (!child.HasExited) Miss(ref bad, "tracker still running");
  } finally {
   try { if (!child.HasExited) child.Kill(); }
   catch (Exception) {}
   child.Dispose();
  }
 }
 static Job JobOf(int stay, int pid, string source, string target, string hash) {
  var job = new Job();
  job.Pid = pid;
  job.Started = 0;
  job.Stay = stay;
  job.Version = "0.17.11";
  job.Hash = hash;
  job.Source = Path.GetFullPath(source);
  job.Target = Path.GetFullPath(target);
  job.Nonce = NewNonce();
  job.AllowIdle = true;
  return job;
 }
 static void WriteJob(string root, Job job) {
  Directory.CreateDirectory(root);
  File.WriteAllText(PendingPath(root), Pack(job), Utf8);
 }
 static void WritePrefs(string dir) {
  File.WriteAllText(Path.Combine(dir, "Preferences.txt"), "pref-keep", Utf8);
  File.WriteAllText(Path.Combine(dir, "AirBridge.routing.txt"), "route-keep", Utf8);
  File.WriteAllText(Path.Combine(dir, "AirBridge.buds.txt"), "buds-keep", Utf8);
  File.WriteAllText(Path.Combine(dir, "AirBridge.headmouse.txt"), "headmouse-keep", Utf8);
  File.WriteAllText(Path.Combine(dir, "AirBridge.release.url"), "https://example.invalid/rel", Utf8);
  File.WriteAllText(Path.Combine(dir, "Notes.txt"), "note-keep", Utf8);
 }
 static bool PrefsSame(string dir) {
  return File.ReadAllText(Path.Combine(dir, "Preferences.txt")) == "pref-keep"
   && File.ReadAllText(Path.Combine(dir, "AirBridge.routing.txt")) == "route-keep"
   && File.ReadAllText(Path.Combine(dir, "AirBridge.buds.txt")) == "buds-keep"
   && File.ReadAllText(Path.Combine(dir, "AirBridge.headmouse.txt")) == "headmouse-keep"
   && File.ReadAllText(Path.Combine(dir, "AirBridge.release.url")) == "https://example.invalid/rel"
   && File.ReadAllText(Path.Combine(dir, "Notes.txt")) == "note-keep";
 }
 static bool CompileStub(string dir, string name, string body) {
  string cs = Path.Combine(dir, name + ".cs");
  string exe = Path.Combine(dir, name + ".exe");
  File.WriteAllText(cs, body, Utf8);
  string csc = Path.Combine(Environment.GetEnvironmentVariable("windir"), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
  var psi = new ProcessStartInfo(csc, "/nologo /target:exe /out:\"" + exe + "\" \"" + cs + "\"");
  psi.UseShellExecute = false;
  psi.CreateNoWindow = true;
  Process p = Process.Start(psi);
  if (!p.WaitForExit(30000)) return false;
  return p.ExitCode == 0 && File.Exists(exe);
 }
 static void KillImage(string path) {
  string temp = Path.GetTempPath();
  if (string.IsNullOrEmpty(path) || !path.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) return;
  string name = Path.GetFileNameWithoutExtension(path);
  Process[] list;
  try { list = Process.GetProcessesByName(name); }
  catch (Exception) { return; }
  foreach (Process p in list) {
   try {
    if (SamePath(p.MainModule.FileName, path)) {
     p.Kill();
     p.WaitForExit(2000);
    }
   } catch (Exception) {}
   finally { p.Dispose(); }
  }
 }
 static void CheckBind(ref int bad, string work, string stay, string exit0) {
  string root = Path.Combine(work, "state-bind");
  Directory.CreateDirectory(root);
  string liveDir = Path.Combine(work, "live-bind");
  Directory.CreateDirectory(liveDir);
  string live = Path.Combine(liveDir, InstallName);
  File.Copy(stay, live, true);
  string otherDir = Path.Combine(work, "other-bind");
  Directory.CreateDirectory(otherDir);
  string other = Path.Combine(otherDir, InstallName);
  File.Copy(exit0, other, true);
  string download = Path.Combine(work, "download-bind", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit0, download, true);
  Process child = StartExe(live, liveDir);
  try {
   if (child == null || child.WaitForExit(300)) { Miss(ref bad, "bind stub exited"); return; }
   var job = JobOf(1, child.Id, download, other, HashFile(download));
   job.AllowIdle = false;
   job.Started = child.StartTime.ToUniversalTime().Ticks;
   if (BindRunning(job, root)) Miss(ref bad, "bind accepted other image");
   job.Target = Path.GetFullPath(live);
   if (!BindRunning(job, root)) Miss(ref bad, "bind rejected running image");
   job.Pid = 0;
   if (BindRunning(job, root)) Miss(ref bad, "bind accepted dead pid");
  } finally {
   try { if (child != null && !child.HasExited) child.Kill(); }
   catch (Exception) {}
   if (child != null) child.Dispose();
  }
 }
 static void CheckSwappedTarget(ref int bad, string work, string exit0) {
  string root = Path.Combine(work, "state-swap");
  string aDir = Path.Combine(work, "install-swap-a");
  string bDir = Path.Combine(work, "install-swap-b");
  Directory.CreateDirectory(aDir);
  Directory.CreateDirectory(bDir);
  string a = Path.Combine(aDir, InstallName);
  string b = Path.Combine(bDir, InstallName);
  File.Copy(exit0, a, true);
  File.Copy(exit0, b, true);
  WritePrefs(aDir);
  WritePrefs(bDir);
  string download = Path.Combine(work, "download-swap", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit0, download, true);
  string hash = HashFile(download);
  Job bound = JobOf(0, 0, download, a, hash);
  Job forged = JobOf(0, 0, download, b, hash);
  forged.Nonce = bound.Nonce;
  forged.Pid = bound.Pid;
  forged.Started = bound.Started;
  forged.Stay = bound.Stay;
  WriteJob(root, forged);
  string beforeA = HashFile(a);
  string beforeB = HashFile(b);
  if (ApplyBound(root, bound, 1000, 400) == 0) Miss(ref bad, "swap code");
  if (!HashEquals(HashFile(a), beforeA) || !HashEquals(HashFile(b), beforeB)) Miss(ref bad, "swap bytes");
  if (!PrefsSame(aDir) || !PrefsSame(bDir)) Miss(ref bad, "swap prefs");
  if (File.Exists(Path.Combine(bDir, ErrorName))) Miss(ref bad, "swap wrote beside other");
 }
 static void CheckStagedRecheck(ref int bad, string work, string exit0, string exit1) {
  string root = Path.Combine(work, "state-staged");
  string install = Path.Combine(work, "install-staged");
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, InstallName);
  File.Copy(exit1, target, true);
  string download = Path.Combine(work, "download-staged", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit0, download, true);
  WritePrefs(install);
  string before = HashFile(target);
  WriteJob(root, JobOf(0, 0, download, target, HashFile(download)));
  StagedFaults = 1;
  try {
   if (Apply(root, 1000, 400) == 0) Miss(ref bad, "staged code");
   if (!HashEquals(HashFile(target), before)) Miss(ref bad, "staged bytes");
   if (!PrefsSame(install)) Miss(ref bad, "staged prefs");
   string err = File.Exists(Path.Combine(install, ErrorName)) ? File.ReadAllText(Path.Combine(install, ErrorName)) : "";
   if (err.IndexOf("digest", StringComparison.OrdinalIgnoreCase) < 0) Miss(ref bad, "staged error");
  } finally { StagedFaults = 0; }
 }
 static void CheckStaleReplay(ref int bad, string work, string exit0, string exit1) {
  string root = Path.Combine(work, "state-replay");
  string install = Path.Combine(work, "install-replay");
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, InstallName);
  File.Copy(exit0, target, true);
  string download = Path.Combine(work, "download-replay", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit1, download, true);
  WritePrefs(install);
  Job job = JobOf(0, 0, download, target, HashFile(download));
  MarkNonce(root, job.Nonce);
  WriteJob(root, job);
  string before = HashFile(target);
  if (ApplyBound(root, job, 1000, 400) == 0) Miss(ref bad, "replay code");
  if (!HashEquals(HashFile(target), before)) Miss(ref bad, "replay bytes");
  if (!PrefsSame(install)) Miss(ref bad, "replay prefs");
 }
 static void CheckRealHelper(ref int bad, string work, string exit0, string exit1, string stay) {
  string fixture = FixtureExe();
  if (string.IsNullOrEmpty(fixture) || !File.Exists(fixture)) { Miss(ref bad, "fixture exe"); return; }
  Console.WriteLine("FIXTURE " + fixture);
  CheckRealCase(ref bad, work, fixture, stay, exit0, "replace", null);
  CheckRealCase(ref bad, work, fixture, exit1, exit0, "rollback", null);
  string other = Path.Combine(work, "real-other", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(other));
  File.Copy(exit0, other, true);
  CheckRealCase(ref bad, work, fixture, stay, exit0, "target", other);
  CheckRealCase(ref bad, work, fixture, stay, exit0, "digest", null);
  CheckRealStaleLaunch(ref bad, work, fixture, exit0);
 }
 static void CheckRealCase(ref int bad, string work, string fixture, string payload, string decoySrc, string kind, string other) {
  string tag = kind;
  string root = Path.Combine(work, "root-" + tag);
  string install = Path.Combine(work, "app-" + tag);
  string download = Path.Combine(work, "dl-" + tag, InstallName);
  string decoy = Path.Combine(work, "decoy-" + tag, InstallName);
  Directory.CreateDirectory(install);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  Directory.CreateDirectory(Path.GetDirectoryName(decoy));
  string target = Path.Combine(install, InstallName);
  File.Copy(fixture, target, true);
  File.Copy(payload, download, true);
  File.Copy(decoySrc, decoy, true);
  WritePrefs(install);
  string oldHash = HashFile(target);
  string newHash = HashFile(download);
  string decoyHash = HashFile(decoy);
  string otherHash = null;
  if (!string.IsNullOrEmpty(other)) otherHash = HashFile(other);
  string tamper = kind == "target" ? "target" : kind == "digest" ? "digest" : null;
  int mark = bad;
  Process parent = LaunchParent(target, root, download, newHash, tamper, other);
  if (parent == null) { Miss(ref bad, tag + " parent"); return; }
  if (!parent.WaitForExit(20000)) {
   try { parent.Kill(); } catch (Exception) {}
   parent.Dispose();
   Miss(ref bad, tag + " parent hung");
   return;
  }
  int parentCode = parent.ExitCode;
  parent.Dispose();
  if (parentCode != 0) {
   Miss(ref bad, tag + " parent code " + parentCode + " " + NoteFile(Path.Combine(root, "parent.error")));
   return;
  }
  string helper = Path.Combine(root, "helper", InstallName);
  if (!WaitUntil(30000, delegate { return !ImageRunning(helper); })) Miss(ref bad, tag + " helper hung");
  bool bytesNew = HashEquals(HashFile(target), newHash);
  bool bytesOld = HashEquals(HashFile(target), oldHash);
  if (!HashEquals(HashFile(decoy), decoyHash)) Miss(ref bad, tag + " decoy");
  if (!PrefsSame(install)) Miss(ref bad, tag + " prefs");
  string err = File.Exists(Path.Combine(install, ErrorName)) ? File.ReadAllText(Path.Combine(install, ErrorName)) : "";
  if (kind == "replace") {
   if (!bytesNew) Miss(ref bad, tag + " bytes");
   if (err.Length != 0) Miss(ref bad, tag + " error");
   if (!ImageRunning(target)) Miss(ref bad, tag + " not restarted");
   KillImage(target);
  } else if (kind == "rollback") {
   if (!bytesOld) Miss(ref bad, tag + " bytes");
   if (err.IndexOf("did not start", StringComparison.OrdinalIgnoreCase) < 0 && err.IndexOf("restored", StringComparison.OrdinalIgnoreCase) < 0)
    Miss(ref bad, tag + " error");
  } else if (kind == "target") {
   if (!bytesOld) Miss(ref bad, tag + " bytes");
   if (!string.IsNullOrEmpty(other) && !HashEquals(HashFile(other), otherHash)) Miss(ref bad, tag + " other bytes");
   if (err.IndexOf("Refused", StringComparison.OrdinalIgnoreCase) < 0) Miss(ref bad, tag + " error");
   if (!string.IsNullOrEmpty(other) && File.Exists(Path.Combine(Path.GetDirectoryName(other), ErrorName))) Miss(ref bad, tag + " other error");
  } else if (kind == "digest") {
   if (!bytesOld) Miss(ref bad, tag + " bytes");
   if (err.IndexOf("digest", StringComparison.OrdinalIgnoreCase) < 0) Miss(ref bad, tag + " error");
  }
  if (bad == mark) Pass("real " + tag);
 }
 static void CheckRealStaleLaunch(ref int bad, string work, string fixture, string exit0) {
  string root = Path.Combine(work, "root-stale-launch");
  string install = Path.Combine(work, "app-stale-launch");
  Directory.CreateDirectory(install);
  string target = Path.Combine(install, InstallName);
  File.Copy(fixture, target, true);
  string download = Path.Combine(work, "dl-stale-launch", InstallName);
  Directory.CreateDirectory(Path.GetDirectoryName(download));
  File.Copy(exit0, download, true);
  WritePrefs(install);
  WriteJob(root, JobOf(1, 0, download, target, HashFile(download)));
  string before = HashFile(target);
  int mark = bad;
  var psi = new ProcessStartInfo();
  psi.FileName = target;
  psi.Arguments = HelperSwitch + " 999999 999998";
  psi.UseShellExecute = false;
  psi.CreateNoWindow = true;
  psi.WorkingDirectory = install;
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_ROOT"] = root;
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_HOST"] = "1";
  Process child = Process.Start(psi);
  if (!child.WaitForExit(15000)) {
   try { child.Kill(); } catch (Exception) {}
   child.Dispose();
   Miss(ref bad, "stale launch hung");
   return;
  }
  int code = child.ExitCode;
  child.Dispose();
  if (code == 0) Miss(ref bad, "stale launch code");
  if (!HashEquals(HashFile(target), before)) Miss(ref bad, "stale launch bytes");
  if (!PrefsSame(install)) Miss(ref bad, "stale launch prefs");
  if (bad == mark) Pass("real stale launch");
 }
 static Process LaunchParent(string installExe, string root, string source, string hash, string tamper, string other) {
  var psi = new ProcessStartInfo();
  psi.FileName = installExe;
  psi.Arguments = "--airbridge-parent";
  psi.UseShellExecute = false;
  psi.CreateNoWindow = true;
  psi.WorkingDirectory = Path.GetDirectoryName(installExe);
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_ROOT"] = root;
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_SOURCE_EXE"] = source;
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_HASH"] = hash;
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_VERSION"] = "0.17.11";
  psi.EnvironmentVariables["AIRBRIDGE_UPDATE_HOST"] = "1";
  if (!string.IsNullOrEmpty(tamper)) psi.EnvironmentVariables["AIRBRIDGE_UPDATE_TAMPER"] = tamper;
  if (!string.IsNullOrEmpty(other)) psi.EnvironmentVariables["AIRBRIDGE_UPDATE_OTHER"] = other;
  return Process.Start(psi);
 }
 static string FixtureExe() {
  if (Environment.GetEnvironmentVariable("AIRBRIDGE_UPDATE_HOST") == "1") {
   try {
    string self = Process.GetCurrentProcess().MainModule.FileName;
    if (!string.IsNullOrEmpty(self) && File.Exists(self)) return self;
   } catch (Exception) {}
  }
  return CompileFixture();
 }
 static string CompileFixture() {
  string installer = FindRepoFile("outputs\\UpdateInstaller.cs");
  string fixture = FindRepoFile("tests\\UpdateInstallerFixture.cs");
  if (installer == null || fixture == null) return null;
  string dir = Path.Combine(Path.GetTempPath(), "airbridge-update-fixture-" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(dir);
  string exe = Path.Combine(dir, "UpdateInstallerFixture.exe");
  string csc = Path.Combine(Environment.GetEnvironmentVariable("windir"), @"Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe");
  string args = "/nologo /target:exe /platform:x64 /define:AIRBRIDGE_TEST /out:\"" + exe + "\" \"" + installer + "\" \"" + fixture + "\"";
  var psi = new ProcessStartInfo(csc, args);
  psi.UseShellExecute = false;
  psi.CreateNoWindow = true;
  Process p = Process.Start(psi);
  if (!p.WaitForExit(60000)) return null;
  p.Dispose();
  if (!File.Exists(exe)) return null;
  return exe;
 }
 static string FindRepoFile(string rel) {
  string env = Environment.GetEnvironmentVariable("AIRBRIDGE_REPO");
  if (!string.IsNullOrEmpty(env)) {
   string p = Path.Combine(env, rel);
   if (File.Exists(p)) return Path.GetFullPath(p);
  }
  string dir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
  for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++) {
   string p = Path.Combine(dir, rel);
   if (File.Exists(p)) return p;
   string parent = Path.GetDirectoryName(dir.TrimEnd('\\'));
   if (string.IsNullOrEmpty(parent) || string.Equals(parent, dir, StringComparison.OrdinalIgnoreCase)) break;
   dir = parent;
  }
  return null;
 }
 static string TreeStamp(string dir) {
  try {
   if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "absent";
   string[] files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
   Array.Sort(files, StringComparer.OrdinalIgnoreCase);
   var sb = new StringBuilder();
   for (int i = 0; i < files.Length; i++) {
    var info = new FileInfo(files[i]);
    sb.Append(files[i].Substring(dir.Length));
    sb.Append('|');
    sb.Append(info.Length);
    sb.Append('|');
    sb.Append(info.LastWriteTimeUtc.Ticks);
    sb.Append('\n');
   }
   return sb.ToString();
  } catch (Exception ex) { return "err:" + ex.GetType().Name; }
 }
 static bool WaitUntil(int ms, Func<bool> done) {
  int start = Environment.TickCount;
  while (true) {
   if (done()) return true;
   if (unchecked(Environment.TickCount - start) >= ms) return false;
   Thread.Sleep(100);
  }
 }
 static bool ImageRunning(string path) {
  if (string.IsNullOrEmpty(path)) return false;
  string name = Path.GetFileNameWithoutExtension(path);
  Process[] list;
  try { list = Process.GetProcessesByName(name); }
  catch (Exception) { return false; }
  bool live = false;
  foreach (Process p in list) {
   try {
    if (!p.HasExited && SamePath(p.MainModule.FileName, path)) live = true;
   } catch (Exception) {}
   finally { p.Dispose(); }
  }
  return live;
 }
 static void KillUnder(string dir) {
  if (string.IsNullOrEmpty(dir)) return;
  string root;
  try { root = Path.GetFullPath(dir); }
  catch (Exception) { return; }
  if (!UnderTemp(root)) return;
  if (!root.EndsWith("\\")) root += "\\";
  string[] names = new string[] { "AirBridge", "exit0", "exit1", "stay", "aap-headtracker", "UpdateInstallerFixture", "UpdateInstaller.Isolated" };
  int self = Process.GetCurrentProcess().Id;
  for (int n = 0; n < names.Length; n++) {
   Process[] list;
   try { list = Process.GetProcessesByName(names[n]); }
   catch (Exception) { continue; }
   foreach (Process p in list) {
    try {
     if (p.Id == self) continue;
     string path = p.MainModule.FileName;
     if (!string.IsNullOrEmpty(path) && Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase)) {
      if (!p.HasExited) {
       p.Kill();
       p.WaitForExit(2000);
      }
     }
    } catch (Exception) {}
    finally { p.Dispose(); }
   }
  }
 }
 static string NoteFile(string path) {
  try { if (File.Exists(path)) return File.ReadAllText(path).Trim(); }
  catch (Exception) {}
  return "";
 }
 static void Pass(string why) { Console.WriteLine("PASS " + why); }
 static void Miss(ref int bad, string why) { bad++; Console.WriteLine("FAIL " + why); }
#endif
}
