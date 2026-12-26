using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

// Read-only update check. One HTTPS GET. No download, file replace, installer, elevation, or extra query data.
[assembly: System.Reflection.AssemblyVersion("0.9.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.9.1.0")]
[assembly: System.Reflection.AssemblyTitle("AirBridge")]
[assembly: System.Reflection.AssemblyProduct("AirBridge")]

static class Updates {
 public const string Current = "0.9.1";
 // origin in .git/config is https://github.com/pdog47/AirBridge.git
 public const string DefaultUrl = "https://api.github.com/repos/pdog47/AirBridge/releases/latest";
 public const string SettingName = "AirBridge.release.url";
 public const int TimeoutMs = 10000;
 const int MaxBody = 262144;

 public sealed class Info {
  public string Version, Notes, Download;
  public int Files;
 }
 public sealed class Outcome {
  public string Kind, Message, Current, Available, Notes, Download;
 }
 sealed class UpdateException : Exception {
  public readonly string Kind;
  public UpdateException(string kind, string message) : base(message) { Kind = kind; }
 }

 public static bool IsHttps(string url) {
  if (string.IsNullOrEmpty(url)) return false;
  Uri u;
  if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
  if (!string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
  if (string.IsNullOrEmpty(u.Host)) return false;
  if (!string.IsNullOrEmpty(u.UserInfo)) return false;
  return true;
 }
 public static bool IsUnset(string url) {
  return string.IsNullOrEmpty(url) || url.IndexOf("REPLACE_WITH_OFFICIAL_AIRBRIDGE_RELEASE_URL", StringComparison.OrdinalIgnoreCase) >= 0;
 }
 public static bool TryParts(string text, out int[] parts) {
  parts = null;
  if (string.IsNullOrEmpty(text)) return false;
  text = text.Trim();
  if (text.Length > 0 && (text[0] == 'v' || text[0] == 'V')) text = text.Substring(1);
  if (text.Length == 0) return false;
  string[] bits = text.Split('.');
  if (bits.Length == 0 || bits.Length > 8) return false;
  var nums = new int[bits.Length];
  for (int i = 0; i < bits.Length; i++) {
   if (bits[i].Length == 0 || bits[i].Length > 6) return false;
   for (int c = 0; c < bits[i].Length; c++) if (bits[i][c] < '0' || bits[i][c] > '9') return false;
   int val;
   if (!int.TryParse(bits[i], out val)) return false;
   nums[i] = val;
  }
  parts = nums;
  return true;
 }
 public static int Compare(string a, string b) {
  int[] x, y;
  if (!TryParts(a, out x) || !TryParts(b, out y)) throw new FormatException("unknown");
  int n = x.Length > y.Length ? x.Length : y.Length;
  for (int i = 0; i < n; i++) {
   int p = i < x.Length ? x[i] : 0;
   int q = i < y.Length ? y[i] : 0;
   if (p != q) return p < q ? -1 : 1;
  }
  return 0;
 }
 public static string ReadConfiguredUrl(string text) {
  if (string.IsNullOrEmpty(text)) return null;
  string[] lines = text.Replace("\r", "").Split('\n');
  for (int i = 0; i < lines.Length; i++) {
   string line = lines[i].Trim();
   if (line.Length == 0 || line[0] == '#') continue;
   return line;
  }
  return null;
 }
 public static string LoadUrl() {
  try {
   string dir = Path.GetDirectoryName(Application.ExecutablePath);
   string path = Path.Combine(dir, SettingName);
   if (File.Exists(path)) {
    string url = ReadConfiguredUrl(File.ReadAllText(path));
    if (!string.IsNullOrEmpty(url)) return url;
   }
  } catch (Exception) {}
  return DefaultUrl;
 }
 public static string RedirectTarget(string current, string location) {
  if (string.IsNullOrEmpty(current) || string.IsNullOrEmpty(location)) return null;
  Uri baseUri, next;
  if (!Uri.TryCreate(current, UriKind.Absolute, out baseUri)) return null;
  if (!Uri.TryCreate(baseUri, location.Trim(), out next)) return null;
  if (!IsHttps(next.AbsoluteUri)) return null;
  return next.AbsoluteUri;
 }
 public static bool OpenPage(string url, Action<string> launch) {
  if (!IsHttps(url) || IsUnset(url)) return false;
  launch(url);
  return true;
 }

 public static Info Parse(string body) {
  var doc = new Doc(body);
  return doc.Read();
 }
 public static Outcome Check(string url) { return Check(url, HttpGet); }
 public static Outcome Check(string url, Func<string, int, string> get) {
  var o = new Outcome();
  o.Current = Current;
  int[] self;
  if (!TryParts(Current, out self)) {
   o.Kind = "unknown";
   o.Available = "Unknown";
   o.Message = "This build's version is unknown, so it was not compared. Nothing was requested.";
   return o;
  }
  if (IsUnset(url)) {
   o.Kind = "configured";
   o.Available = "Not configured";
   o.Message = "No official release URL is set. Put one HTTPS address in AirBridge.release.url next to AirBridge.exe. Nothing was requested.";
   return o;
  }
  if (!IsHttps(url)) {
   o.Kind = "refused";
   o.Available = "Not checked";
   o.Message = "The release URL must be HTTPS, with no user name or password. Nothing was requested.";
   return o;
  }
  string text;
  try { text = get(url, TimeoutMs); }
  catch (UpdateException ex) {
   o.Kind = ex.Kind;
   o.Message = ex.Message;
   o.Available = "Unknown";
   return o;
  }
  catch (WebException ex) { return MapWeb(o, ex); }
  catch (Exception) {
   o.Kind = "failed";
   o.Available = "Unknown";
   o.Message = "The update check failed. Nothing was downloaded.";
   return o;
  }
  Info info;
  try { info = Parse(text); }
  catch (FormatException ex) {
   o.Available = "Unknown";
   if (ex.Message == "unknown") {
    o.Kind = "unknown";
    o.Message = "The update server did not give a recognizable version. Nothing was downloaded.";
   } else {
    o.Kind = "malformed";
    o.Message = "The update server returned a response AirBridge could not read. Nothing was downloaded.";
   }
   return o;
  }
  o.Available = info.Version;
  o.Notes = info.Notes;
  o.Download = info.Download;
  int cmp = Compare(Current, info.Version);
  if (cmp == 0) { o.Kind = "same"; o.Message = "You are on the current published version."; }
  else if (cmp < 0) { o.Kind = "newer"; o.Message = "A newer version is published. Open the page when you want it. AirBridge will not download or install it."; }
  else { o.Kind = "older"; o.Message = "This build is newer than the published version."; }
  if (info.Files > 1 && string.IsNullOrEmpty(info.Download)) o.Message += " This release has more than one file. Choose the file on the release page.";
  return o;
 }

 static Outcome MapWeb(Outcome o, WebException ex) {
  o.Available = "Unknown";
  WebExceptionStatus st = ex.Status;
  if (st == WebExceptionStatus.Timeout) { o.Kind = "timeout"; o.Message = "The update check timed out. Nothing was downloaded."; return o; }
  if (st == WebExceptionStatus.TrustFailure || st == WebExceptionStatus.SecureChannelFailure) {
   o.Kind = "tls"; o.Message = "The update server certificate was rejected. Nothing was downloaded."; return o;
  }
  if (st == WebExceptionStatus.ProtocolError) {
   o.Kind = "server"; o.Message = "The update server returned an error. Nothing was downloaded."; return o;
  }
  if (st == WebExceptionStatus.NameResolutionFailure || st == WebExceptionStatus.ConnectFailure
   || st == WebExceptionStatus.ProxyNameResolutionFailure || st == WebExceptionStatus.SendFailure
   || st == WebExceptionStatus.ReceiveFailure || st == WebExceptionStatus.ConnectionClosed
   || st == WebExceptionStatus.KeepAliveFailure || st == WebExceptionStatus.PipelineFailure) {
   o.Kind = "offline"; o.Message = "Offline or the update server could not be reached. Nothing was downloaded."; return o;
  }
  o.Kind = "failed";
  o.Message = "The update check failed. Nothing was downloaded.";
  return o;
 }
 static string HttpGet(string url, int timeoutMs) {
  try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
  catch (NotSupportedException) {}
  string current = url;
  for (int hop = 0; hop < 4; hop++) {
   if (!IsHttps(current)) throw new UpdateException("refused", "The release URL redirected off HTTPS. Nothing was downloaded.");
   var req = (HttpWebRequest)WebRequest.Create(current);
   req.Method = "GET";
   req.Timeout = timeoutMs;
   req.ReadWriteTimeout = timeoutMs;
   req.AllowAutoRedirect = false;
   req.UserAgent = "AirBridge";
   req.Accept = "application/vnd.github+json, application/json";
   req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
   req.UseDefaultCredentials = false;
   req.Credentials = null;
   req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
   HttpWebResponse res;
   try { res = (HttpWebResponse)req.GetResponse(); }
   catch (WebException ex) {
    var http = ex.Response as HttpWebResponse;
    if (http == null) throw;
    int code = (int)http.StatusCode;
    try { http.Close(); } catch (Exception) {}
    if (code == 404) throw new UpdateException("missing", "No published release was found. Nothing was downloaded.");
    if (code == 403 || code == 429) throw new UpdateException("refused", "The update server refused the check. Nothing was downloaded.");
    throw new UpdateException("server", "The update server returned an error. Nothing was downloaded.");
   }
   using (res) {
    int code = (int)res.StatusCode;
    if (code >= 300 && code < 400) {
     string next = RedirectTarget(current, res.Headers["Location"]);
     if (next == null) throw new UpdateException("refused", "The release URL redirected off HTTPS. Nothing was downloaded.");
     current = next;
     continue;
    }
    if (code != 200) throw new UpdateException("server", "The update server returned an error. Nothing was downloaded.");
    return ReadCap(res);
   }
  }
  throw new UpdateException("refused", "The release URL redirected too many times. Nothing was downloaded.");
 }
 static string ReadCap(HttpWebResponse res) {
  using (var stream = res.GetResponseStream()) {
   var buf = new byte[MaxBody + 1];
   int got = 0;
   while (got < buf.Length) {
    int n = stream.Read(buf, got, buf.Length - got);
    if (n <= 0) break;
    got += n;
   }
   if (got > MaxBody) throw new UpdateException("malformed", "The update server returned a response AirBridge could not read. Nothing was downloaded.");
   return Encoding.UTF8.GetString(buf, 0, got);
  }
 }
 static void OpenBrowser(string url) {
  var info = new ProcessStartInfo(url);
  info.UseShellExecute = true;
  Process.Start(info);
 }
 public static void Show(IWin32Window owner) {
  using (var form = new Form()) {
   form.Text = "Check for updates";
   form.FormBorderStyle = FormBorderStyle.FixedDialog;
   form.MaximizeBox = false;
   form.MinimizeBox = false;
   form.StartPosition = FormStartPosition.CenterScreen;
   form.ClientSize = new Size(520, 292);
   form.Font = new Font("Segoe UI", 9);
   form.BackColor = Color.FromArgb(242, 246, 251);
   var owned = owner as Form;
   if (owned != null && owned.Icon != null) form.Icon = owned.Icon;
   var notice = new Label();
   notice.Bounds = new Rectangle(16, 12, 488, 36);
   notice.Text = "This check only reads a release page. It does not download, replace files, or install.";
   var current = new Label();
   current.Bounds = new Rectangle(16, 52, 488, 22);
   current.Text = "Current version: " + Current;
   var available = new Label();
   available.Bounds = new Rectangle(16, 76, 488, 22);
   available.Text = "Available version: …";
   var status = new Label();
   status.Bounds = new Rectangle(16, 104, 488, 72);
   status.Text = "Checking…";
   var notes = MakeButton("Open release notes", 16, 184, 230);
   var download = MakeButton("Open download page", 258, 184, 246);
   var again = MakeButton("Check again", 16, 232, 160);
   var close = MakeButton("Close", 344, 232, 160);
   notes.Enabled = false;
   download.Enabled = false;
   form.Controls.Add(notice);
   form.Controls.Add(current);
   form.Controls.Add(available);
   form.Controls.Add(status);
   form.Controls.Add(notes);
   form.Controls.Add(download);
   form.Controls.Add(again);
   form.Controls.Add(close);
   form.CancelButton = close;
   string noteLink = null, fileLink = null;
   bool busy = false;
   Action<Outcome> apply = delegate(Outcome o) {
    busy = false;
    again.Enabled = true;
    current.Text = "Current version: " + Current;
    available.Text = "Available version: " + (string.IsNullOrEmpty(o.Available) ? "Unknown" : o.Available);
    status.Text = o.Message;
    noteLink = o.Notes;
    notes.Enabled = IsHttps(noteLink);
    if (IsHttps(o.Download)) { download.Text = "Open download page"; fileLink = o.Download; download.Enabled = true; }
    else if (IsHttps(o.Notes)) { download.Text = "Open release page"; fileLink = o.Notes; download.Enabled = true; }
    else { download.Text = "Open download page"; fileLink = null; download.Enabled = false; }
   };
   Action go = null;
   go = delegate {
    if (busy) return;
    busy = true;
    again.Enabled = false;
    notes.Enabled = false;
    download.Enabled = false;
    status.Text = "Checking…";
    available.Text = "Available version: Checking…";
    string url = LoadUrl();
    Task.Factory.StartNew(delegate { return Check(url); }).ContinueWith(delegate(Task<Outcome> task) {
     Outcome outcome;
     try { outcome = task.Result; }
     catch (Exception) {
      outcome = new Outcome();
      outcome.Kind = "failed";
      outcome.Current = Current;
      outcome.Available = "Unknown";
      outcome.Message = "The update check failed. Nothing was downloaded.";
     }
     try {
      if (!form.IsDisposed) form.BeginInvoke(new Action(delegate { apply(outcome); }));
     } catch (Exception) {}
    });
   };
   notes.Click += delegate {
    try {
     if (!OpenPage(noteLink, OpenBrowser)) status.Text = "That link is not an HTTPS page. Nothing was opened.";
    } catch (Exception) { status.Text = "Could not open the page. Nothing was downloaded."; }
   };
   download.Click += delegate {
    try {
     if (!OpenPage(fileLink, OpenBrowser)) status.Text = "That link is not an HTTPS page. Nothing was opened.";
    } catch (Exception) { status.Text = "Could not open the page. Nothing was downloaded."; }
   };
   again.Click += delegate { go(); };
   close.Click += delegate { form.Close(); };
   using (var g = form.CreateGraphics()) {
    float scale = g.DpiX / 96f;
    if (scale != 1f) form.Scale(new SizeF(scale, scale));
   }
   form.Shown += delegate { go(); };
   form.ShowDialog(owner);
  }
 }
 static Button MakeButton(string text, int x, int y, int w) {
  var b = new Button();
  b.Text = text;
  b.Bounds = new Rectangle(x, y, w, 34);
  b.FlatStyle = FlatStyle.Flat;
  b.BackColor = Color.White;
  b.ForeColor = Color.FromArgb(28, 36, 48);
  return b;
 }

 sealed class Doc {
  readonly string s;
  int i, n;
  public Doc(string body) {
   if (body == null) body = "";
   if (body.Length > 0 && body[0] == '\uFEFF') body = body.Substring(1);
   s = body;
   n = s.Length;
  }
  public Info Read() {
   Skip();
   if (i >= n || s[i] != '{') throw new FormatException("malformed");
   i++;
   string version = null, tag = null, notes = null, download = null, html = null;
   var assets = new List<string>();
   Skip();
   if (i < n && s[i] == '}') { i++; End(); throw new FormatException("malformed"); }
   while (true) {
    string key = ReadString();
    Skip();
    if (i >= n || s[i] != ':') throw new FormatException("malformed");
    i++;
    Skip();
    if (key == "version") version = One(version);
    else if (key == "tag_name") tag = One(tag);
    else if (key == "notes") notes = One(notes);
    else if (key == "download") download = One(download);
    else if (key == "html_url") html = One(html);
    else if (key == "assets") ReadAssets(assets);
    else SkipValue();
    Skip();
    if (i >= n) throw new FormatException("malformed");
    if (s[i] == '}') { i++; break; }
    if (s[i] != ',') throw new FormatException("malformed");
    i++;
    Skip();
   }
   End();
   string chosen = !string.IsNullOrEmpty(version) ? version : tag;
   if (string.IsNullOrEmpty(chosen)) throw new FormatException("malformed");
   int[] parts;
   if (!TryParts(chosen, out parts)) throw new FormatException("unknown");
   var info = new Info();
   info.Version = chosen;
   info.Notes = HttpsOrAbsent(notes);
   if (info.Notes == null) info.Notes = HttpsOrAbsent(html);
   string file = HttpsOrAbsent(download);
   if (file == null && assets.Count == 1) file = assets[0];
   info.Download = file;
   info.Files = assets.Count;
   return info;
  }
  string One(string prior) {
   if (prior != null) throw new FormatException("malformed");
   return ReadString();
  }
  static string HttpsOrAbsent(string value) {
   if (string.IsNullOrEmpty(value)) return null;
   if (!IsHttps(value)) throw new FormatException("malformed");
   return value;
  }
  void ReadAssets(List<string> urls) {
   if (i >= n || s[i] != '[') throw new FormatException("malformed");
   i++;
   Skip();
   if (i < n && s[i] == ']') { i++; return; }
   while (true) {
    if (i >= n || s[i] != '{') throw new FormatException("malformed");
    i++;
    string file = null;
    Skip();
    if (!(i < n && s[i] == '}')) {
     while (true) {
      string key = ReadString();
      Skip();
      if (i >= n || s[i] != ':') throw new FormatException("malformed");
      i++;
      Skip();
      if (key == "browser_download_url") {
       if (file != null) throw new FormatException("malformed");
       string v = ReadString();
       if (IsHttps(v)) file = v;
       else if (!string.IsNullOrEmpty(v)) file = "";
      } else SkipValue();
      Skip();
      if (i >= n) throw new FormatException("malformed");
      if (s[i] == '}') { i++; break; }
      if (s[i] != ',') throw new FormatException("malformed");
      i++;
      Skip();
     }
    } else i++;
    if (IsHttps(file)) urls.Add(file);
    Skip();
    if (i >= n) throw new FormatException("malformed");
    if (s[i] == ']') { i++; return; }
    if (s[i] != ',') throw new FormatException("malformed");
    i++;
    Skip();
   }
  }
  void End() {
   Skip();
   if (i != n) throw new FormatException("malformed");
  }
  void Skip() { while (i < n && char.IsWhiteSpace(s[i])) i++; }
  string ReadString() {
   Skip();
   if (i >= n || s[i] != '"') throw new FormatException("malformed");
   i++;
   var buf = new StringBuilder();
   while (i < n) {
    char c = s[i++];
    if (c == '"') return buf.ToString();
    if (c == '\\') {
     if (i >= n) throw new FormatException("malformed");
     char e = s[i++];
     if (e == '"' || e == '\\' || e == '/') buf.Append(e);
     else if (e == 'b') buf.Append('\b');
     else if (e == 'f') buf.Append('\f');
     else if (e == 'n') buf.Append('\n');
     else if (e == 'r') buf.Append('\r');
     else if (e == 't') buf.Append('\t');
     else if (e == 'u') {
      if (i + 4 > n) throw new FormatException("malformed");
      int code = 0;
      for (int k = 0; k < 4; k++) {
       char h = s[i++];
       int d;
       if (h >= '0' && h <= '9') d = h - '0';
       else if (h >= 'a' && h <= 'f') d = h - 'a' + 10;
       else if (h >= 'A' && h <= 'F') d = h - 'A' + 10;
       else throw new FormatException("malformed");
       code = (code << 4) + d;
      }
      buf.Append((char)code);
     } else throw new FormatException("malformed");
    } else if (c < ' ') throw new FormatException("malformed");
    else buf.Append(c);
   }
   throw new FormatException("malformed");
  }
  void SkipValue() {
   Skip();
   if (i >= n) throw new FormatException("malformed");
   char c = s[i];
   if (c == '"') { ReadString(); return; }
   if (c == '{') { SkipObject(); return; }
   if (c == '[') { SkipArray(); return; }
   if (c == 't') { Literal("true"); return; }
   if (c == 'f') { Literal("false"); return; }
   if (c == 'n') { Literal("null"); return; }
   if (c == '-' || (c >= '0' && c <= '9')) { SkipNumber(); return; }
   throw new FormatException("malformed");
  }
  void SkipObject() {
   if (s[i] != '{') throw new FormatException("malformed");
   i++;
   Skip();
   if (i < n && s[i] == '}') { i++; return; }
   while (true) {
    ReadString();
    Skip();
    if (i >= n || s[i] != ':') throw new FormatException("malformed");
    i++;
    SkipValue();
    Skip();
    if (i >= n) throw new FormatException("malformed");
    if (s[i] == '}') { i++; return; }
    if (s[i] != ',') throw new FormatException("malformed");
    i++;
    Skip();
   }
  }
  void SkipArray() {
   if (s[i] != '[') throw new FormatException("malformed");
   i++;
   Skip();
   if (i < n && s[i] == ']') { i++; return; }
   while (true) {
    SkipValue();
    Skip();
    if (i >= n) throw new FormatException("malformed");
    if (s[i] == ']') { i++; return; }
    if (s[i] != ',') throw new FormatException("malformed");
    i++;
    Skip();
   }
  }
  void Literal(string word) {
   if (i + word.Length > n || s.Substring(i, word.Length) != word) throw new FormatException("malformed");
   i += word.Length;
  }
  void SkipNumber() {
   if (i < n && s[i] == '-') i++;
   int digits = i;
   while (i < n && s[i] >= '0' && s[i] <= '9') i++;
   if (i == digits) throw new FormatException("malformed");
   if (i < n && s[i] == '.') {
    i++;
    int frac = i;
    while (i < n && s[i] >= '0' && s[i] <= '9') i++;
    if (i == frac) throw new FormatException("malformed");
   }
   if (i < n && (s[i] == 'e' || s[i] == 'E')) {
    i++;
    if (i < n && (s[i] == '+' || s[i] == '-')) i++;
    int exp = i;
    while (i < n && s[i] >= '0' && s[i] <= '9') i++;
    if (i == exp) throw new FormatException("malformed");
   }
  }
 }

#if AIRBRIDGE_TEST || UPDATE_CHECK_TEST
 public static int SelfCheck() {
  int bad = 0;
  Action<bool, string> ok = delegate(bool cond, string why) { if (!cond) { bad++; Console.WriteLine("FAIL " + why); } };
  ok(DefaultUrl == "https://api.github.com/repos/pdog47/AirBridge/releases/latest", "default url");
  ok(Compare("0.6", "0.6.0") == 0 && Compare("v0.6", "0.6") == 0 && Compare("0.10", "0.9") > 0 && Compare(Current, "1.0") < 0, "compare");
  string gh = "{\"tag_name\":\"v0.7.0\",\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/v0.7.0\",\"author\":{\"html_url\":\"https://github.com/pdog47\",\"id\":1},\"assets\":[{\"name\":\"AirBridge.zip\",\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/v0.7.0/AirBridge.zip\",\"html_url\":\"https://github.com/pdog47/AirBridge/releases/download/v0.7.0\"},{\"name\":\"skip\",\"browser_download_url\":\"http://evil.example/x\"}],\"body\":\"ignore \\\"html_url\\\":https://evil.example/phish\"}";
  Info one = Parse(gh);
  ok(one.Version == "v0.7.0" && one.Notes == "https://github.com/pdog47/AirBridge/releases/tag/v0.7.0" && one.Download == "https://github.com/pdog47/AirBridge/releases/download/v0.7.0/AirBridge.zip" && one.Files == 1, "github one file");
  string many = "{\"tag_name\":\"v1.1\",\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/v1.1\",\"assets\":[{\"browser_download_url\":\"https://example.com/a.zip\"},{\"browser_download_url\":\"https://example.com/b.zip\"}]}";
  Info two = Parse(many);
  ok(two.Download == null && two.Files == 2 && two.Notes.IndexOf("/releases/tag/v1.1") > 0, "github many files");
  Info plain = Parse("{\"version\":\"0.6.1\",\"notes\":\"https://example.com/notes\",\"download\":\"https://example.com/file.zip\",\"extra\":true}");
  ok(plain.Version == "0.6.1" && plain.Notes == "https://example.com/notes" && plain.Download == "https://example.com/file.zip", "plain json");
  string[] badBodies = new string[] { "", "[]", "{", "{\"version\":1}", "{\"notes\":\"https://example.com/n\"}", "{\"version\":\"0.7\",\"download\":\"http://example.com/a\"}", "{\"version\":\"0.7\",\"notes\":\"https://user:pass@example.com/n\"}", "{\"tag_name\":\"v0.7\",\"html_url\":\"http://example.com/r\"}" };
  for (int b = 0; b < badBodies.Length; b++) {
   bool threw = false;
   try { Parse(badBodies[b]); } catch (FormatException ex) { threw = ex.Message == "malformed"; }
   ok(threw, "malformed " + b);
  }
  bool unknown = false;
  try { Parse("{\"version\":\"latest\"}"); } catch (FormatException ex) { unknown = ex.Message == "unknown"; }
  ok(unknown, "unknown version");
  int calls = 0;
  Outcome refused = Check("http://example.com/r", delegate(string u, int t) { calls++; return ""; });
  Outcome secret = Check("https://user:pass@example.com/r", delegate(string u, int t) { calls++; return ""; });
  Outcome unset = Check("https://REPLACE_WITH_OFFICIAL_AIRBRIDGE_RELEASE_URL.invalid/releases.json", delegate(string u, int t) { calls++; return ""; });
  ok(calls == 0 && refused.Kind == "refused" && secret.Kind == "refused" && unset.Kind == "configured", "no request");
  string seen = null;
  int seenMs = 0;
  Outcome newer = Check("https://example.com/releases.json", delegate(string u, int t) { calls++; seen = u; seenMs = t; return "{\"version\":\"1.0\",\"notes\":\"https://example.com/n\",\"download\":\"https://example.com/d\"}"; });
  ok(calls == 1 && seen == "https://example.com/releases.json" && seenMs == TimeoutMs && newer.Kind == "newer" && newer.Current == Current && newer.Available == "1.0" && newer.Download == "https://example.com/d" && newer.Notes == "https://example.com/n" && newer.Message.IndexOf("will not download") > 0, "newer exact");
  Outcome same = Check("https://example.com/releases.json", delegate(string u, int t) { return "{\"version\":\"" + Current + "\"}"; });
  ok(same.Kind == "same" && same.Download == null && same.Notes == null, "same");
  Outcome older = Check("https://example.com/releases.json", delegate(string u, int t) { return "{\"tag_name\":\"v0.5.0\",\"html_url\":\"https://example.com/rel\"}"; });
  ok(older.Kind == "older" && older.Notes == "https://example.com/rel", "older");
  Outcome multi = Check("https://example.com/releases.json", delegate(string u, int t) { return many; });
  ok(multi.Kind == "newer" && multi.Download == null && multi.Message.IndexOf("more than one file") > 0, "multi message");
  Outcome junk = Check("https://example.com/releases.json", delegate(string u, int t) { return "not json"; });
  ok(junk.Kind == "malformed", "junk");
  Outcome late = Check("https://example.com/releases.json", delegate(string u, int t) { throw new WebException("t", WebExceptionStatus.Timeout); });
  Outcome tls = Check("https://example.com/releases.json", delegate(string u, int t) { throw new WebException("c", WebExceptionStatus.TrustFailure); });
  Outcome channel = Check("https://example.com/releases.json", delegate(string u, int t) { throw new WebException("c", WebExceptionStatus.SecureChannelFailure); });
  Outcome offline = Check("https://example.com/releases.json", delegate(string u, int t) { throw new WebException("d", WebExceptionStatus.NameResolutionFailure); });
  Outcome down = Check("https://example.com/releases.json", delegate(string u, int t) { throw new WebException("d", WebExceptionStatus.ConnectFailure); });
  Outcome server = Check("https://example.com/releases.json", delegate(string u, int t) { throw new WebException("e", WebExceptionStatus.ProtocolError); });
  ok(late.Kind == "timeout" && tls.Kind == "tls" && channel.Kind == "tls" && offline.Kind == "offline" && down.Kind == "offline" && server.Kind == "server", "transport");
  ok(late.Message.IndexOf("timed out") >= 0 && tls.Message.IndexOf("certificate") >= 0 && offline.Message.IndexOf("Offline") >= 0, "transport text");
  Outcome missing = Check("https://example.com/releases.json", delegate(string u, int t) { throw new UpdateException("missing", "No published release was found. Nothing was downloaded."); });
  ok(missing.Kind == "missing" && missing.Message.IndexOf("No published release") == 0, "missing");
  ok(RedirectTarget("https://example.com/a", "https://example.com/b") == "https://example.com/b", "redirect https");
  ok(RedirectTarget("https://example.com/a", "http://example.com/b") == null, "redirect http");
  ok(RedirectTarget("https://example.com/a", "/b") == "https://example.com/b", "redirect relative");
  ok(RedirectTarget("https://example.com/a", null) == null, "redirect empty");
  string opened = null;
  ok(!OpenPage("http://example.com/x", delegate(string u) { opened = u; }) && opened == null, "block http open");
  ok(OpenPage("https://example.com/x", delegate(string u) { opened = u; }) && opened == "https://example.com/x", "open https");
  ok(ReadConfiguredUrl("# comment\r\n\r\nhttps://example.com/rel\r\n") == "https://example.com/rel", "setting line");
  ok(ReadConfiguredUrl("# only\n") == null, "setting empty");
  return bad;
 }
#endif
}

#if UPDATE_CHECK_TEST
class UpdateCheckProgram {
 static int Main(string[] args) {
  int bad = Updates.SelfCheck();
  Console.WriteLine("update-check bad=" + bad);
  if (args.Length > 0 && args[0] == "--live") {
   Updates.Outcome live = Updates.Check(Updates.DefaultUrl);
   Console.WriteLine("live kind=" + live.Kind);
   Console.WriteLine("live available=" + live.Available);
   Console.WriteLine("live message=" + live.Message);
  }
  return bad;
 }
}
#endif
