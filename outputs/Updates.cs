using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Custom feeds stay read-only. A newer stable pdog47/AirBridge release can be installed only after the GitHub sha256 digest, size, and assembly identity match.
[assembly: System.Reflection.AssemblyVersion("0.17.17.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.17.17.0")]
[assembly: System.Reflection.AssemblyTitle("AirBridge")]
[assembly: System.Reflection.AssemblyProduct("AirBridge")]

static class Updates {
 public const string Current = "0.17.17";
 // origin in .git/config is https://github.com/pdog47/AirBridge.git
 public const string DefaultUrl = "https://api.github.com/repos/pdog47/AirBridge/releases/latest";
 public const string SettingName = "AirBridge.release.url";
 public const int TimeoutMs = 10000;
 public const int DownloadTimeoutMs = 20000;
 public const int DownloadBudgetMs = 60000;
 public const long MaxExeBytes = 8L * 1024L * 1024L;
 const int MaxBody = 262144;
 const string OfficialHost = "api.github.com";
 const string OfficialMetadataPath = "/repos/pdog47/AirBridge/releases/latest";
 const string AssetHost = "github.com";
 const string AssetName = "AirBridge.exe";
 static readonly string[] CdnHosts = new string[] {
  "release-assets.githubusercontent.com",
  "objects.githubusercontent.com",
  "github-releases.githubusercontent.com"
 };

 public sealed class Info {
  public string Version, Notes, Download, Tag;
  public int Files;
  public bool SawDraft, Draft, SawPrerelease, Prerelease;
  public List<FileAsset> Listed;
 }
 public sealed class FileAsset {
  public string Name, Url, Digest, State;
  public long Size;
  public bool SizeKnown;
 }
 public sealed class Offer {
  public bool Ok;
  public string Reason, Version, Tag, Url, Sha256;
  public long Size;
 }
 public sealed class StagedFile {
  public string Path, Sha256, Version;
 }
 public sealed class Outcome {
  public string Kind, Message, Current, Available, Notes, Download;
  public Offer Install;
 }
 sealed class Hold { public int Busy; }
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
 public static bool IsOfficialMetadataUrl(string url) {
  Uri u;
  if (!TryExactHttps(url, out u)) return false;
  if (url.IndexOf('%') >= 0 || !string.IsNullOrEmpty(u.Query)) return false;
  if (!string.Equals(u.Host, OfficialHost, StringComparison.OrdinalIgnoreCase)) return false;
  return string.Equals(u.AbsolutePath, OfficialMetadataPath, StringComparison.Ordinal);
 }
 public static bool IsOfficialAssetUrl(string url, string tag) {
  if (!SafeTag(tag)) return false;
  Uri u;
  if (!TryExactHttps(url, out u)) return false;
  if (url.IndexOf('%') >= 0) return false;
  if (!string.Equals(u.Host, AssetHost, StringComparison.OrdinalIgnoreCase)) return false;
  if (!string.IsNullOrEmpty(u.Query)) return false;
  string path = "/pdog47/AirBridge/releases/download/" + tag + "/" + AssetName;
  return string.Equals(u.AbsolutePath, path, StringComparison.Ordinal);
 }
 public static bool IsRepoPage(string url) {
  Uri u;
  if (!TryExactHttps(url, out u)) return false;
  if (url.IndexOf('%') >= 0) return false;
  if (!string.Equals(u.Host, AssetHost, StringComparison.OrdinalIgnoreCase)) return false;
  if (!string.IsNullOrEmpty(u.Query)) return false;
  string path = u.AbsolutePath;
  return path == "/pdog47/AirBridge" || path.StartsWith("/pdog47/AirBridge/", StringComparison.Ordinal);
 }
 public static bool IsCdnUrl(string url) {
  if (string.IsNullOrEmpty(url) || url.IndexOf('\\') >= 0) return false;
  Uri u;
  if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
  if (!string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
  if (!string.IsNullOrEmpty(u.UserInfo) || u.Port != 443 || !string.IsNullOrEmpty(u.Fragment)) return false;
  if (string.IsNullOrEmpty(u.AbsolutePath) || u.AbsolutePath == "/") return false;
  for (int i = 0; i < CdnHosts.Length; i++) {
   if (string.Equals(u.Host, CdnHosts[i], StringComparison.OrdinalIgnoreCase)) return true;
  }
  return false;
 }
 public static bool IsSafeMetadataRedirect(string current, string location) {
  if (!IsOfficialMetadataUrl(current)) return false;
  string next = RedirectTarget(current, location);
  return next != null && IsOfficialMetadataUrl(next);
 }
 public static bool IsSafeDownloadHop(string current, string location, string tag) {
  if (!IsTrustedDownloadUrl(current, tag)) return false;
  string next = RedirectTarget(current, location);
  if (next == null || next.IndexOf('\\') >= 0) return false;
  return IsTrustedDownloadUrl(next, tag);
 }
 static bool IsTrustedDownloadUrl(string url, string tag) {
  return IsOfficialAssetUrl(url, tag) || IsCdnUrl(url);
 }
 static bool TryExactHttps(string url, out Uri u) {
  u = null;
  if (string.IsNullOrEmpty(url) || url.IndexOf('\\') >= 0) return false;
  if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
  if (!string.Equals(u.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
  if (!string.IsNullOrEmpty(u.UserInfo) || u.Port != 443 || !string.IsNullOrEmpty(u.Fragment)) return false;
  return true;
 }
 static bool SafeTag(string tag) {
  if (string.IsNullOrEmpty(tag) || tag.Length > 32 || tag.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
  for (int i = 0; i < tag.Length; i++) {
   char c = tag[i];
   bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '.' || c == '_' || c == '-';
   if (!ok) return false;
  }
  int[] parts;
  return TryParts(tag, out parts) && parts.Length >= 2 && parts.Length <= 4;
 }
 public static string Canonical(string text) {
  int[] parts;
  if (!TryParts(text, out parts)) return null;
  var sb = new StringBuilder();
  for (int i = 0; i < parts.Length; i++) {
   if (i > 0) sb.Append('.');
   sb.Append(parts[i].ToString());
  }
  return sb.ToString();
 }
 public static bool TrySha256Digest(string digest, out string hex) {
  hex = null;
  if (string.IsNullOrEmpty(digest)) return false;
  const string prefix = "sha256:";
  if (digest.Length != prefix.Length + 64) return false;
  if (!digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
  for (int i = prefix.Length; i < digest.Length; i++) {
   char c = digest[i];
   bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
   if (!ok) return false;
  }
  hex = digest.Substring(prefix.Length).ToLowerInvariant();
  return true;
 }
 public static Offer Judge(string metadataUrl, Info info) {
  var offer = new Offer();
  if (!IsOfficialMetadataUrl(metadataUrl)) { offer.Reason = "custom"; return offer; }
  if (info == null) { offer.Reason = "malformed"; return offer; }
  if (!info.SawDraft || info.Draft || !info.SawPrerelease || info.Prerelease) { offer.Reason = "unstable"; return offer; }
  if (!SafeTag(info.Tag)) { offer.Reason = "tag"; return offer; }
  try {
   if (!string.IsNullOrEmpty(info.Version) && Compare(info.Version, info.Tag) != 0) { offer.Reason = "tag"; return offer; }
   if (Compare(Current, info.Tag) >= 0) { offer.Reason = "not-newer"; return offer; }
  } catch (FormatException) { offer.Reason = "tag"; return offer; }
  if (info.Listed == null) { offer.Reason = "asset"; return offer; }
  FileAsset hit = null;
  int found = 0;
  for (int i = 0; i < info.Listed.Count; i++) {
   FileAsset asset = info.Listed[i];
   if (asset != null && asset.Name == AssetName) { found++; hit = asset; }
  }
  if (found != 1 || hit == null) { offer.Reason = "asset"; return offer; }
  if (hit.State != null && !string.Equals(hit.State, "uploaded", StringComparison.Ordinal)) { offer.Reason = "asset"; return offer; }
  if (!IsOfficialAssetUrl(hit.Url, info.Tag)) { offer.Reason = "url"; return offer; }
  string hex;
  if (!TrySha256Digest(hit.Digest, out hex)) { offer.Reason = "digest"; return offer; }
  if (!hit.SizeKnown || hit.Size < 1 || hit.Size > MaxExeBytes) { offer.Reason = "size"; return offer; }
  offer.Ok = true;
  offer.Version = Canonical(info.Tag);
  offer.Tag = info.Tag;
  offer.Url = hit.Url;
  offer.Sha256 = hex;
  offer.Size = hit.Size;
  return offer;
 }
 public static bool AssemblyAccepted(string simpleName, Version version, string expectedVersion) {
  if (simpleName != "AirBridge" || version == null) return false;
  int[] parts;
  if (!TryParts(expectedVersion, out parts) || parts.Length < 2 || parts.Length > 4) return false;
  int build = parts.Length > 2 ? parts[2] : 0;
  int rev = parts.Length > 3 ? parts[3] : 0;
  return version.Major == parts[0] && version.Minor == parts[1] && version.Build == build && version.Revision == rev;
 }
 public static string VerifyAssemblyFile(string path, string expectedVersion) {
  AssemblyName name;
  try { name = AssemblyName.GetAssemblyName(path); }
  catch (Exception) { return "identity"; }
  if (name == null || name.Name != "AirBridge") return "identity";
  if (!AssemblyAccepted(name.Name, name.Version, expectedVersion)) return "version";
  return null;
 }
 public static string Sha256Hex(byte[] data) {
  if (data == null) data = new byte[0];
  using (SHA256 sha = SHA256.Create()) return Hex(sha.ComputeHash(data));
 }
 public static string HashFile(string path) {
  using (SHA256 sha = SHA256.Create())
  using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
   return Hex(sha.ComputeHash(stream));
 }
 public static bool HashEquals(string expectedHex, string actualHex) {
  if (expectedHex == null || actualHex == null || expectedHex.Length != 64 || actualHex.Length != 64) return false;
  int diff = 0;
  for (int i = 0; i < 64; i++) diff |= HexNibble(expectedHex[i]) ^ HexNibble(actualHex[i]);
  return diff == 0;
 }
 static int HexNibble(char c) {
  if (c >= '0' && c <= '9') return c - '0';
  if (c >= 'a' && c <= 'f') return c - 'a' + 10;
  if (c >= 'A' && c <= 'F') return c - 'A' + 10;
  return 256;
 }
 static string Hex(byte[] hash) {
  var sb = new StringBuilder(hash.Length * 2);
  for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
  return sb.ToString();
 }
 public static void CopyBounded(Stream input, Stream output, long maxBytes, Func<bool> expired, Action<long> progress) {
  if (input == null || output == null) throw new UpdateException("failed", ReasonText("failed"));
  if (maxBytes < 1 || maxBytes > MaxExeBytes) throw new UpdateException("size", ReasonText("size"));
  var buf = new byte[16384];
  long got = 0;
  while (got < maxBytes) {
   if (expired != null && expired()) throw new UpdateException("timeout", ReasonText("timeout"));
   int want = buf.Length;
   long room = maxBytes - got;
   if (room < want) want = (int)room;
   int n = input.Read(buf, 0, want);
   if (n <= 0) break;
   output.Write(buf, 0, n);
   got += n;
   if (progress != null) progress(got);
  }
  if (expired != null && expired()) throw new UpdateException("timeout", ReasonText("timeout"));
  if (got == maxBytes) {
   int extra = input.Read(buf, 0, 1);
   if (extra > 0) throw new UpdateException("size", ReasonText("size"));
  }
 }
 public static string CreatePrivateStageDir() {
  string root = Path.GetFullPath(Path.GetTempPath());
  string prefix = root.EndsWith("\\") ? root : root + "\\";
  string path = Path.GetFullPath(Path.Combine(root, "AirBridge-" + Guid.NewGuid().ToString("N")));
  if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new UpdateException("refused", ReasonText("refused"));
  Directory.CreateDirectory(path);
  try {
   var info = new DirectoryInfo(path);
   DirectorySecurity sec = info.GetAccessControl();
   sec.SetAccessRuleProtection(true, false);
   WindowsIdentity me = WindowsIdentity.GetCurrent();
   if (me == null || me.User == null) throw new InvalidOperationException("user");
   sec.AddAccessRule(new FileSystemAccessRule(me.User, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
   info.SetAccessControl(sec);
  } catch (Exception) {
   try { Directory.Delete(path, true); } catch (Exception) {}
   throw new UpdateException("refused", ReasonText("folder"));
  }
  return path;
 }
 static string ReasonText(string reason) {
  if (reason == "custom") return "Install and restart is only for the official AirBridge release. This check is read-only.";
  if (reason == "unstable") return "That release is a draft or a pre-release. Nothing was installed.";
  if (reason == "digest") return "This release has no published sha256 check. Nothing was installed.";
  if (reason == "mismatch") return "The download did not match the published sha256 check. Nothing was installed.";
  if (reason == "size") return "The download size was not the published size. Nothing was installed.";
  if (reason == "timeout") return "The download timed out. Nothing was installed.";
  if (reason == "tls") return "The download server certificate was rejected. Nothing was installed.";
  if (reason == "offline") return "Offline or the download server could not be reached. Nothing was installed.";
  if (reason == "server" || reason == "missing") return "The official release could not be read. Nothing was installed.";
  if (reason == "identity") return "The download is not AirBridge. Nothing was installed.";
  if (reason == "version") return "The download's version does not match the release. Nothing was installed.";
  if (reason == "url" || reason == "redirect" || reason == "refused") return "The download address is not the official AirBridge.exe. Nothing was installed.";
  if (reason == "folder") return "Could not prepare a private folder. Nothing was installed.";
  if (reason == "not-newer") return "The official release is not newer. Nothing was installed.";
  if (reason == "asset" || reason == "tag" || reason == "malformed") return "The official release did not include a checked AirBridge.exe. Nothing was installed.";
  return "The download failed. Nothing was installed.";
 }
 static string PublicError(Exception ex) {
  UpdateException update = ex as UpdateException;
  if (update != null && !string.IsNullOrEmpty(update.Message)) return update.Message;
  return ReasonText("failed");
 }
 static string MapKind(WebException ex) {
  WebExceptionStatus st = ex.Status;
  if (st == WebExceptionStatus.Timeout) return "timeout";
  if (st == WebExceptionStatus.TrustFailure || st == WebExceptionStatus.SecureChannelFailure) return "tls";
  if (st == WebExceptionStatus.ProtocolError) return "server";
  if (st == WebExceptionStatus.NameResolutionFailure || st == WebExceptionStatus.ConnectFailure
   || st == WebExceptionStatus.ProxyNameResolutionFailure || st == WebExceptionStatus.SendFailure
   || st == WebExceptionStatus.ReceiveFailure || st == WebExceptionStatus.ConnectionClosed
   || st == WebExceptionStatus.KeepAliveFailure || st == WebExceptionStatus.PipelineFailure) return "offline";
  return "failed";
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
  else if (cmp < 0) {
   Offer offer = Judge(url, info);
   if (offer.Ok) {
    o.Kind = "newer";
    o.Install = offer;
    o.Message = "A newer official version is published. Install and restart checks the file, then replaces this copy.";
   } else if (IsOfficialMetadataUrl(url)) {
    o.Kind = "newer";
    o.Message = "A newer version is published, but it is not a stable official AirBridge.exe with a sha256 check. Nothing was downloaded.";
   } else {
    o.Kind = "newer";
    o.Message = "A newer version is published. Open the page when you want it. AirBridge will not download or install it.";
   }
  }
  else { o.Kind = "older"; o.Message = "This build is newer than the published version."; }
  if (o.Install == null && info.Files > 1 && string.IsNullOrEmpty(info.Download)) o.Message += " This release has more than one file. Choose the file on the release page.";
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
 static string HttpGet(string url, int timeoutMs) { return HttpGet(url, timeoutMs, false); }
 static string HttpGet(string url, int timeoutMs, bool officialMetadata) {
  try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
  catch (NotSupportedException) {}
  string current = url;
  for (int hop = 0; hop < 4; hop++) {
   if (!IsHttps(current)) throw new UpdateException("refused", "The release URL redirected off HTTPS. Nothing was downloaded.");
   if (officialMetadata && !IsOfficialMetadataUrl(current)) throw new UpdateException("refused", ReasonText("url"));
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
     if (officialMetadata && !IsOfficialMetadataUrl(next)) throw new UpdateException("refused", ReasonText("redirect"));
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
 static Offer FetchOfficial() {
  try {
   string body = HttpGet(DefaultUrl, TimeoutMs, true);
   return Judge(DefaultUrl, Parse(body));
  } catch (UpdateException ex) {
   var offer = new Offer();
   offer.Reason = ex.Kind;
   return offer;
  } catch (WebException ex) {
   var offer = new Offer();
   offer.Reason = MapKind(ex);
   return offer;
  } catch (FormatException) {
   var offer = new Offer();
   offer.Reason = "malformed";
   return offer;
  } catch (Exception) {
   var offer = new Offer();
   offer.Reason = "failed";
   return offer;
  }
 }
 static void DownloadOfficial(Offer offer, string dest, Action<long, long> progress) {
  if (offer == null || !offer.Ok || !IsOfficialAssetUrl(offer.Url, offer.Tag)) throw new UpdateException("url", ReasonText("url"));
  try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
  catch (NotSupportedException) {}
  var clock = Stopwatch.StartNew();
  string current = offer.Url;
  for (int hop = 0; hop < 4; hop++) {
   if (clock.ElapsedMilliseconds > DownloadBudgetMs) throw new UpdateException("timeout", ReasonText("timeout"));
   if (!IsTrustedDownloadUrl(current, offer.Tag)) throw new UpdateException("redirect", ReasonText("redirect"));
   int left = (int)(DownloadBudgetMs - clock.ElapsedMilliseconds);
   if (left < 1) throw new UpdateException("timeout", ReasonText("timeout"));
   int slice = left < DownloadTimeoutMs ? left : DownloadTimeoutMs;
   var req = (HttpWebRequest)WebRequest.Create(current);
   req.Method = "GET";
   req.Timeout = slice;
   req.ReadWriteTimeout = slice;
   req.AllowAutoRedirect = false;
   req.UserAgent = "AirBridge";
   req.Accept = "application/octet-stream";
   req.AutomaticDecompression = DecompressionMethods.None;
   req.UseDefaultCredentials = false;
   req.Credentials = null;
   req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
   HttpWebResponse res;
   try { res = (HttpWebResponse)req.GetResponse(); }
   catch (WebException ex) {
    var http = ex.Response as HttpWebResponse;
    if (http == null) throw new UpdateException(MapKind(ex), ReasonText(MapKind(ex)));
    int err = (int)http.StatusCode;
    try { http.Close(); } catch (Exception) {}
    if (err == 404) throw new UpdateException("missing", ReasonText("missing"));
    if (err == 403 || err == 429) throw new UpdateException("refused", ReasonText("refused"));
    throw new UpdateException("server", ReasonText("server"));
   }
   using (res) {
    int code = (int)res.StatusCode;
    if (code >= 300 && code < 400) {
     string loc = res.Headers["Location"];
     if (!IsSafeDownloadHop(current, loc, offer.Tag)) throw new UpdateException("redirect", ReasonText("redirect"));
     current = RedirectTarget(current, loc);
     continue;
    }
    if (code != 200) throw new UpdateException("server", ReasonText("server"));
    if (!IsTrustedDownloadUrl(current, offer.Tag)) throw new UpdateException("redirect", ReasonText("redirect"));
    string enc = res.Headers["Content-Encoding"];
    if (!string.IsNullOrEmpty(enc) && !string.Equals(enc, "identity", StringComparison.OrdinalIgnoreCase)) throw new UpdateException("refused", ReasonText("refused"));
    string cl = res.Headers["Content-Length"];
    if (!string.IsNullOrEmpty(cl)) {
     long n;
     if (!long.TryParse(cl, out n) || n != offer.Size) throw new UpdateException("size", ReasonText("size"));
    }
    using (Stream input = res.GetResponseStream())
    using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
     CopyBounded(input, output, offer.Size, delegate { return clock.ElapsedMilliseconds > DownloadBudgetMs; }, delegate(long got) {
      if (progress != null) progress(got, offer.Size);
     });
    }
    return;
   }
  }
  throw new UpdateException("redirect", ReasonText("redirect"));
 }
 public static StagedFile StageVerified(Action<long, long> progress) {
  Offer fresh = FetchOfficial();
  if (fresh == null || !fresh.Ok) throw new UpdateException(fresh == null ? "failed" : fresh.Reason, ReasonText(fresh == null ? "failed" : fresh.Reason));
  string dir = null;
  try {
   dir = CreatePrivateStageDir();
   string dest = Path.Combine(dir, AssetName);
   string fullDir = Path.GetFullPath(dir);
   string fullDest = Path.GetFullPath(dest);
   string prefix = fullDir.EndsWith("\\") ? fullDir : fullDir + "\\";
   if (!fullDest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(fullDest) != AssetName) throw new UpdateException("folder", ReasonText("folder"));
   DownloadOfficial(fresh, fullDest, progress);
   if (new FileInfo(fullDest).Length != fresh.Size) throw new UpdateException("size", ReasonText("size"));
   if (!HashEquals(fresh.Sha256, HashFile(fullDest))) throw new UpdateException("mismatch", ReasonText("mismatch"));
   string ident = VerifyAssemblyFile(fullDest, fresh.Version);
   if (ident != null) throw new UpdateException(ident, ReasonText(ident));
   var staged = new StagedFile();
   staged.Path = fullDest;
   staged.Sha256 = fresh.Sha256;
   staged.Version = fresh.Version;
   dir = null;
   return staged;
  } catch {
   if (dir != null) try { Directory.Delete(dir, true); } catch (Exception) {}
   throw;
  }
 }
 static void DeleteStage(string file) {
  try {
   if (string.IsNullOrEmpty(file)) return;
   string dir = Path.GetDirectoryName(Path.GetFullPath(file));
   string temp = Path.GetFullPath(Path.GetTempPath());
   string prefix = temp.EndsWith("\\") ? temp : temp + "\\";
   if (string.IsNullOrEmpty(dir) || !dir.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
   if (!Path.GetFileName(dir).StartsWith("AirBridge-", StringComparison.Ordinal)) return;
   Directory.Delete(dir, true);
  } catch (Exception) {}
 }
 static void PaintInstall(Button install, bool on) {
  install.UseVisualStyleBackColor = false;
  install.Enabled = on;
  if (on) {
   install.BackColor = Color.FromArgb(20, 84, 150);
   install.ForeColor = Color.White;
  } else {
   install.BackColor = Color.FromArgb(226, 230, 236);
   install.ForeColor = Color.FromArgb(90, 98, 110);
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
   form.AutoScaleMode = AutoScaleMode.None;
   form.BackColor = Color.FromArgb(242, 246, 251);
   float dpi = 1f;
   using (var g = form.CreateGraphics()) dpi = g.DpiX / 96f;
   if (dpi < 1f) dpi = 1f;
   form.Font = new Font("Segoe UI", 9f * dpi);
   Func<int, int> S = delegate(int v) { return (int)Math.Round(v * dpi); };
   var owned = owner as Form;
   if (owned != null && owned.Icon != null) form.Icon = owned.Icon;
   var notice = new Label();
   notice.Text = "Custom release feeds stay read-only. Install and restart is only for a newer stable official GitHub release, after its sha256 check matches.";
   var current = new Label();
   current.Text = "Current version: " + Current;
   var available = new Label();
   available.Text = "Available version: …";
   var status = new Label();
   status.Text = "Checking…";
   var progress = new ProgressBar();
   progress.Minimum = 0;
   progress.Maximum = 1000;
   progress.Style = ProgressBarStyle.Continuous;
   var install = MakeButton("Install and restart", 0, 0, 10);
   PaintInstall(install, false);
   var notes = MakeButton("Open release notes", 0, 0, 10);
   var download = MakeButton("Open download page", 0, 0, 10);
   var again = MakeButton("Check again", 0, 0, 10);
   var close = MakeButton("Close", 0, 0, 10);
   notes.Enabled = false;
   download.Enabled = false;
   form.Controls.Add(notice);
   form.Controls.Add(current);
   form.Controls.Add(available);
   form.Controls.Add(status);
   form.Controls.Add(progress);
   form.Controls.Add(install);
   form.Controls.Add(notes);
   form.Controls.Add(download);
   form.Controls.Add(again);
   form.Controls.Add(close);
   form.CancelButton = close;
   Action layout = delegate {
    int pad = S(16);
    int inner = form.ClientSize.Width - pad * 2;
    if (inner < S(280)) inner = S(280);
    int y = S(12);
    notice.SetBounds(pad, y, inner, S(52)); y += S(56);
    current.SetBounds(pad, y, inner, S(22)); y += S(24);
    available.SetBounds(pad, y, inner, S(22)); y += S(26);
    status.SetBounds(pad, y, inner, S(68)); y += S(72);
    progress.SetBounds(pad, y, inner, S(16)); y += S(24);
    install.SetBounds(pad, y, inner, S(36)); y += S(44);
    int gap = S(12);
    int half = (inner - gap) / 2;
    notes.SetBounds(pad, y, half, S(34));
    download.SetBounds(pad + half + gap, y, inner - half - gap, S(34));
    y += S(42);
    int btn = Math.Min(S(160), (inner - gap) / 2);
    again.SetBounds(pad, y, btn, S(34));
    close.SetBounds(pad + inner - btn, y, btn, S(34));
   };
   form.ClientSize = new Size(S(560), S(420));
   layout();
   string noteLink = null, fileLink = null, checkedUrl = null;
   Outcome shown = null;
   bool busy = false;
   var hold = new Hold();
   Action links = delegate {
    bool officialView = IsOfficialMetadataUrl(checkedUrl);
    notes.Enabled = hold.Busy == 0 && IsHttps(noteLink) && (!officialView || IsRepoPage(noteLink));
    bool fileOk = IsHttps(fileLink) && (!officialView || IsRepoPage(fileLink));
    download.Enabled = hold.Busy == 0 && fileOk;
    bool canInstall = hold.Busy == 0 && officialView && shown != null && shown.Install != null && shown.Install.Ok;
    PaintInstall(install, canInstall);
   };
   Action<Outcome> apply = delegate(Outcome o) {
    busy = false;
    shown = o;
    again.Enabled = hold.Busy == 0;
    current.Text = "Current version: " + Current;
    available.Text = "Available version: " + (string.IsNullOrEmpty(o.Available) ? "Unknown" : o.Available);
    status.Text = o.Message;
    noteLink = o.Notes;
    if (IsHttps(o.Download)) { download.Text = "Open download page"; fileLink = o.Download; }
    else if (IsHttps(o.Notes)) { download.Text = "Open release page"; fileLink = o.Notes; }
    else { download.Text = "Open download page"; fileLink = null; }
    links();
   };
   Action<string> openChecked = delegate(string link) {
    try {
     if (hold.Busy != 0) return;
     if (IsOfficialMetadataUrl(checkedUrl) && !IsRepoPage(link)) { status.Text = "That link is not an official AirBridge page. Nothing was opened."; return; }
     if (!OpenPage(link, OpenBrowser)) status.Text = "That link is not an HTTPS page. Nothing was opened.";
    } catch (Exception) { status.Text = "Could not open the page. Nothing was downloaded."; }
   };
   Action go = null;
   go = delegate {
    if (busy || hold.Busy != 0) return;
    busy = true;
    again.Enabled = false;
    notes.Enabled = false;
    download.Enabled = false;
    PaintInstall(install, false);
    status.Text = "Checking…";
    available.Text = "Available version: Checking…";
    progress.Value = 0;
    string url = LoadUrl();
    checkedUrl = url;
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
   install.Click += delegate {
    if (hold.Busy != 0 || !install.Enabled) return;
    if (Interlocked.CompareExchange(ref hold.Busy, 1, 0) != 0) return;
    PaintInstall(install, false);
    again.Enabled = false;
    notes.Enabled = false;
    download.Enabled = false;
    progress.Value = 0;
    status.Text = "Downloading the official AirBridge.exe…";
    int[] lastPct = new int[1];
    Task.Factory.StartNew(delegate {
     return StageVerified(delegate(long got, long total) {
      int pct = 0;
      if (total > 0) pct = (int)Math.Min(1000L, got * 1000L / total);
      if (pct < lastPct[0]) return;
      lastPct[0] = pct;
      try {
       if (!form.IsDisposed) form.BeginInvoke(new Action(delegate {
        if (form.IsDisposed) return;
        if (pct > progress.Value) progress.Value = pct;
        status.Text = "Downloading the official AirBridge.exe… " + (pct / 10).ToString() + "%";
       }));
      } catch (Exception) {}
     });
    }).ContinueWith(delegate(Task<StagedFile> task) {
     StagedFile staged = null;
     Exception error = null;
     try { staged = task.Result; }
     catch (Exception ex) {
      error = ex;
      AggregateException agg = ex as AggregateException;
      if (agg != null && agg.InnerException != null) error = agg.InnerException;
     }
     try {
      if (form.IsDisposed) {
       if (staged != null) DeleteStage(staged.Path);
       return;
      }
      form.BeginInvoke(new Action(delegate {
       if (form.IsDisposed) {
        if (staged != null) DeleteStage(staged.Path);
        return;
       }
       if (error != null || staged == null || string.IsNullOrEmpty(staged.Path)) {
        status.Text = PublicError(error);
        progress.Value = 0;
        hold.Busy = 0;
        again.Enabled = true;
        links();
        return;
       }
       try {
        UpdateInstaller.Start(staged.Path, staged.Sha256, staged.Version);
       } catch (Exception ex) {
        InvalidOperationException denied = ex as InvalidOperationException;
        if (denied != null && denied.Message.IndexOf("://") < 0 && denied.Message.IndexOf(":\\") < 0) status.Text = denied.Message;
        else status.Text = "Install did not start. AirBridge is still running.";
        progress.Value = 0;
        hold.Busy = 0;
        again.Enabled = true;
        links();
        return;
       }
       // The helper replaces the exe only after this process dies, so exit
       // hard: a form that cancels closing would otherwise make the helper
       // wait out its 45 seconds and leave the old copy running.
       Environment.Exit(0);
      }));
     } catch (Exception) {
      if (staged != null) DeleteStage(staged.Path);
     }
    });
   };
   notes.Click += delegate { openChecked(noteLink); };
   download.Click += delegate { openChecked(fileLink); };
   again.Click += delegate { go(); };
   close.Click += delegate { form.Close(); };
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
   bool sawDraft = false, draft = false, sawPre = false, pre = false;
   var assets = new List<string>();
   var listed = new List<FileAsset>();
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
    else if (key == "draft") {
     if (sawDraft) throw new FormatException("malformed");
     sawDraft = true;
     draft = ReadBool();
    } else if (key == "prerelease") {
     if (sawPre) throw new FormatException("malformed");
     sawPre = true;
     pre = ReadBool();
    } else if (key == "assets") ReadAssets(assets, listed);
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
   info.Tag = tag;
   info.SawDraft = sawDraft;
   info.Draft = draft;
   info.SawPrerelease = sawPre;
   info.Prerelease = pre;
   info.Listed = listed;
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
  void ReadAssets(List<string> urls, List<FileAsset> listed) {
   if (i >= n || s[i] != '[') throw new FormatException("malformed");
   i++;
   Skip();
   if (i < n && s[i] == ']') { i++; return; }
   while (true) {
    if (i >= n || s[i] != '{') throw new FormatException("malformed");
    i++;
    string file = null, name = null, digest = null, state = null;
    long size = 0;
    bool sizeKnown = false, digestSeen = false;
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
      } else if (key == "name") {
       if (name != null) throw new FormatException("malformed");
       name = ReadString();
      } else if (key == "digest") {
       // GitHub uses null when an optional asset has no sha256. That is absent, not a broken document.
       if (digestSeen) throw new FormatException("malformed");
       digestSeen = true;
       digest = ReadStringOrNull();
      } else if (key == "state") {
       if (state != null) throw new FormatException("malformed");
       state = ReadString();
      } else if (key == "size") {
       if (sizeKnown) throw new FormatException("malformed");
       size = ReadLong();
       sizeKnown = true;
      } else SkipValue();
      Skip();
      if (i >= n) throw new FormatException("malformed");
      if (s[i] == '}') { i++; break; }
      if (s[i] != ',') throw new FormatException("malformed");
      i++;
      Skip();
     }
    } else i++;
    var item = new FileAsset();
    item.Name = name;
    item.Url = file;
    item.Digest = digest;
    item.State = state;
    item.Size = size;
    item.SizeKnown = sizeKnown;
    listed.Add(item);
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
  string ReadStringOrNull() {
   Skip();
   if (i + 4 <= n && s.Substring(i, 4) == "null" && (i + 4 == n || !IsIdent(s[i + 4]))) {
    i += 4;
    return null;
   }
   return ReadString();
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
  bool ReadBool() {
   Skip();
   if (i + 4 <= n && s.Substring(i, 4) == "true" && (i + 4 == n || !IsIdent(s[i + 4]))) { i += 4; return true; }
   if (i + 5 <= n && s.Substring(i, 5) == "false" && (i + 5 == n || !IsIdent(s[i + 5]))) { i += 5; return false; }
   throw new FormatException("malformed");
  }
  static bool IsIdent(char c) {
   return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_';
  }
  long ReadLong() {
   Skip();
   if (i >= n || s[i] < '0' || s[i] > '9') throw new FormatException("malformed");
   int start = i;
   while (i < n && s[i] >= '0' && s[i] <= '9') i++;
   if (i < n && (s[i] == '.' || s[i] == 'e' || s[i] == 'E')) throw new FormatException("malformed");
   long val;
   if (!long.TryParse(s.Substring(start, i - start), out val)) throw new FormatException("malformed");
   return val;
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
  ok(Current == "0.17.17", "current");
  ok(newer.Install == null, "custom no install");
  ok(IsOfficialMetadataUrl(DefaultUrl), "official meta");
  ok(!IsOfficialMetadataUrl(DefaultUrl + "?x=1"), "meta query");
  ok(!IsOfficialMetadataUrl("http://api.github.com/repos/pdog47/AirBridge/releases/latest"), "meta http");
  ok(!IsOfficialMetadataUrl("https://user:pass@api.github.com/repos/pdog47/AirBridge/releases/latest"), "meta user");
  ok(!IsOfficialMetadataUrl("https://api.github.com/repos/other/AirBridge/releases/latest"), "meta repo");
  ok(!IsOfficialMetadataUrl("https://example.com/repos/pdog47/AirBridge/releases/latest"), "meta host");
  ok(!IsSafeMetadataRedirect(DefaultUrl, "https://evil.example/a"), "meta redirect evil");
  ok(!IsSafeMetadataRedirect(DefaultUrl, "https://objects.githubusercontent.com/a"), "meta redirect cdn");
  ok(IsSafeMetadataRedirect(DefaultUrl, DefaultUrl), "meta redirect same");
  string hex64 = new string('a', 64);
  string assetUrl = "https://github.com/pdog47/AirBridge/releases/download/v0.17.18/AirBridge.exe";
  string good = "{\"tag_name\":\"v0.17.18\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/v0.17.18\",\"assets\":[{\"name\":\"AirBridge.exe\",\"state\":\"uploaded\",\"size\":205312,\"digest\":\"sha256:" + hex64 + "\",\"browser_download_url\":\"" + assetUrl + "\"}]}";
  Outcome offer = Check(DefaultUrl, delegate(string u, int t) { return good; });
  ok(offer.Kind == "newer" && offer.Install != null && offer.Install.Ok && offer.Install.Sha256 == hex64 && offer.Install.Url == assetUrl && offer.Install.Version == "0.17.18" && offer.Install.Size == 205312 && offer.Message.IndexOf("will not download") < 0, "official offer");
  Outcome feed = Check("https://example.com/releases.json", delegate(string u, int t) { return good; });
  ok(feed.Kind == "newer" && feed.Install == null && feed.Message.IndexOf("will not download") > 0, "custom feed read-only");
  Outcome pre = Check(DefaultUrl, delegate(string u, int t) { return good.Replace("\"prerelease\":false", "\"prerelease\":true"); });
  ok(pre.Install == null && pre.Kind == "newer", "prerelease blocked");
  Outcome draftRel = Check(DefaultUrl, delegate(string u, int t) { return good.Replace("\"draft\":false", "\"draft\":true"); });
  ok(draftRel.Install == null, "draft blocked");
  string nodigest = "{\"tag_name\":\"v0.17.18\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/v0.17.18\",\"assets\":[{\"name\":\"AirBridge.exe\",\"state\":\"uploaded\",\"size\":205312,\"browser_download_url\":\"" + assetUrl + "\"}]}";
  ok(Check(DefaultUrl, delegate(string u, int t) { return nodigest; }).Install == null, "digest required");
  ok(Check(DefaultUrl, delegate(string u, int t) { return good.Replace("sha256:" + hex64, "sha1:" + new string('b', 40)); }).Install == null, "digest algo");
  string nullExe = good.Replace("\"digest\":\"sha256:" + hex64 + "\"", "\"digest\":null");
  Info nullExeInfo = Parse(nullExe);
  Offer nullExeJudge = Judge(DefaultUrl, nullExeInfo);
  Outcome nullExeOffer = Check(DefaultUrl, delegate(string u, int t) { return nullExe; });
  ok(!nullExeJudge.Ok && nullExeJudge.Reason == "digest" && nullExeOffer.Install == null && nullExeOffer.Kind == "newer", "null exe digest");
  string nullZip = good.Replace("}]}", "},{\"name\":\"AirBridge-Tracker.zip\",\"state\":\"uploaded\",\"size\":100,\"digest\":null,\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/v0.17.18/AirBridge-Tracker.zip\"}]}");
  Outcome nullZipOffer = Check(DefaultUrl, delegate(string u, int t) { return nullZip; });
  ok(nullZipOffer.Kind == "newer" && nullZipOffer.Install != null && nullZipOffer.Install.Ok && nullZipOffer.Install.Sha256 == hex64 && nullZipOffer.Install.Url == assetUrl, "null zip digest");
  string nullZipFirst = "{\"tag_name\":\"v0.17.18\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/v0.17.18\",\"assets\":[{\"digest\":null,\"name\":\"AirBridge-Tracker.zip\",\"state\":\"uploaded\",\"size\":100,\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/v0.17.18/AirBridge-Tracker.zip\"},{\"name\":\"AirBridge.exe\",\"state\":\"uploaded\",\"size\":205312,\"digest\":\"sha256:" + hex64 + "\",\"browser_download_url\":\"" + assetUrl + "\"}]}";
  Outcome zipFirst = Check(DefaultUrl, delegate(string u, int t) { return nullZipFirst; });
  ok(zipFirst.Install != null && zipFirst.Install.Ok && zipFirst.Install.Sha256 == hex64 && zipFirst.Kind == "newer", "null zip first");
  bool dupDigest = false;
  try { Parse(good.Replace("\"digest\":\"sha256:" + hex64 + "\"", "\"digest\":null,\"digest\":\"sha256:" + hex64 + "\"")); }
  catch (FormatException ex) { dupDigest = ex.Message == "malformed"; }
  ok(dupDigest, "duplicate digest");
  ok(Check(DefaultUrl, delegate(string u, int t) { return good.Replace(assetUrl, "https://evil.example/AirBridge.exe"); }).Install == null, "evil asset");
  ok(Check(DefaultUrl, delegate(string u, int t) { return good.Replace("205312", "99999999"); }).Install == null, "size cap");
  ok(Check(DefaultUrl, delegate(string u, int t) { return good.Replace("v0.17.18", "v" + Current); }).Install == null, "not newer");
  string twice = good.Replace("}]}", "},{\"name\":\"AirBridge.exe\",\"state\":\"uploaded\",\"size\":205312,\"digest\":\"sha256:" + hex64 + "\",\"browser_download_url\":\"" + assetUrl + "\"}]}");
  Outcome twoExe = Check(DefaultUrl, delegate(string u, int t) { return twice; });
  ok(twoExe.Kind == "newer" && twoExe.Install == null, "two exe");
  ok(IsOfficialAssetUrl(assetUrl, "v0.17.18"), "asset exact");
  ok(!IsOfficialAssetUrl(assetUrl + "?a=1", "v0.17.18"), "asset query");
  ok(!IsOfficialAssetUrl(assetUrl.Replace("AirBridge.exe", "Other.exe"), "v0.17.18"), "asset name");
  ok(!IsOfficialAssetUrl(assetUrl, "v0.16.3"), "asset tag");
  ok(!IsOfficialAssetUrl("https://github.com/other/AirBridge/releases/download/v0.17.18/AirBridge.exe", "v0.17.18"), "asset owner");
  ok(IsSafeDownloadHop(assetUrl, "https://release-assets.githubusercontent.com/github-production-release-asset/1", "v0.17.18"), "cdn hop");
  ok(IsSafeDownloadHop(assetUrl, "https://objects.githubusercontent.com/github-production-release-asset/1?x=1", "v0.17.18"), "objects hop");
  ok(IsSafeDownloadHop("https://objects.githubusercontent.com/a", "https://github-releases.githubusercontent.com/b", "v0.17.18"), "cdn to cdn");
  ok(!IsSafeDownloadHop(assetUrl, "http://release-assets.githubusercontent.com/a", "v0.17.18"), "cdn http");
  ok(!IsSafeDownloadHop(assetUrl, "https://evil.example/a", "v0.17.18"), "evil hop");
  ok(!IsSafeDownloadHop(assetUrl, "https://raw.githubusercontent.com/pdog47/AirBridge/main/AirBridge.exe", "v0.17.18"), "raw hop");
  ok(!IsSafeDownloadHop(assetUrl, "https://github.com/pdog47/AirBridge/archive/refs/tags/v0.17.18.zip", "v0.17.18"), "archive hop");
  ok(!IsSafeDownloadHop(assetUrl, "https://user:pass@objects.githubusercontent.com/a", "v0.17.18"), "cdn creds");
  ok(!IsSafeDownloadHop("https://evil.example/a", "https://objects.githubusercontent.com/a", "v0.17.18"), "from evil");
  ok(IsRepoPage("https://github.com/pdog47/AirBridge/releases/tag/v0.17.18"), "repo page");
  ok(!IsRepoPage("https://github.com/other/AirBridge/releases/tag/v0.17.18"), "other repo page");
  ok(!IsRepoPage("https://evil.example/pdog47/AirBridge"), "evil page");
  string parsedHex;
  ok(TrySha256Digest("sha256:" + hex64, out parsedHex) && parsedHex == hex64, "digest ok");
  ok(TrySha256Digest("SHA256:" + hex64.ToUpperInvariant(), out parsedHex) && parsedHex == hex64, "digest case");
  ok(!TrySha256Digest("sha1:" + new string('a', 40), out parsedHex), "digest sha1");
  ok(!TrySha256Digest(hex64, out parsedHex), "digest bare");
  ok(AssemblyAccepted("AirBridge", new Version(0, 17, 17, 0), "v0.17.17"), "asm ok");
  ok(!AssemblyAccepted("AirBridge", new Version(0, 11, 1, 0), "0.16.1"), "asm old");
  ok(!AssemblyAccepted("Other", new Version(0, 17, 0, 0), "0.17.17"), "asm name");
  ok(!AssemblyAccepted("airbridge", new Version(0, 17, 0, 0), "0.17.17"), "asm case");
  ok(VerifyAssemblyFile(Path.Combine(Path.GetTempPath(), "no-such-airbridge-" + Guid.NewGuid().ToString("N")), "0.17.17") == "identity", "asm missing");
  ok(Sha256Hex(new byte[0]) == "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "sha256 empty");
  ok(HashEquals(hex64, hex64.ToUpperInvariant()) && !HashEquals(hex64, new string('b', 64)), "hash compare");
  var big = new MemoryStream(new byte[100]);
  var smallOut = new MemoryStream();
  bool capped = false;
  try { CopyBounded(big, smallOut, 50, null, null); } catch (UpdateException ex) { capped = ex.Kind == "size"; }
  ok(capped && smallOut.Length == 50, "cap size");
  var exactOut = new MemoryStream();
  CopyBounded(new MemoryStream(new byte[50]), exactOut, 50, null, null);
  ok(exactOut.Length == 50, "exact size");
  bool timed = false;
  try { CopyBounded(new MemoryStream(new byte[10]), new MemoryStream(), 10, delegate { return true; }, null); } catch (UpdateException ex) { timed = ex.Kind == "timeout"; }
  ok(timed, "copy timeout");
  string d1 = null, d2 = null;
  try {
   d1 = CreatePrivateStageDir();
   d2 = CreatePrivateStageDir();
   string temp = Path.GetFullPath(Path.GetTempPath());
   string prefix = temp.EndsWith("\\") ? temp : temp + "\\";
   ok(d1 != d2 && Directory.Exists(d1) && Directory.Exists(d2) && d1.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && d2.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "private dirs");
   string sample = Path.Combine(d1, "AirBridge.exe");
   File.WriteAllBytes(sample, Encoding.UTF8.GetBytes("airbridge"));
   ok(HashFile(sample) == Sha256Hex(Encoding.UTF8.GetBytes("airbridge")), "file hash");
  } finally {
   if (d1 != null) try { Directory.Delete(d1, true); } catch (Exception) {}
   if (d2 != null) try { Directory.Delete(d2, true); } catch (Exception) {}
  }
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
