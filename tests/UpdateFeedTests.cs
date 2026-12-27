using System;
using System.IO;

// Independent feed checks for outputs/Updates.cs. No install, no app edits.
// Compile with the .NET Framework csc from outputs/Build.ps1, plus UpdateInstaller.cs.
// Optional args: <latest.json> <redirect-location.txt>
class UpdateFeedTests {
 static int bad;
 const string ExeDigest = "sha256:2546bae8fb32b269a2a5f8b282037e6072cfe857f694f736411237e26193e6ae";
 const string ZipHex = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
 const string Official = Updates.DefaultUrl;

 static int Main(string[] args) {
  string raw = LiveOrFixture(args);
  Case("parse", delegate { ParseLive(raw); });
  Case("both orders", delegate { BothOrders(raw); });
  Case("valid sha256", delegate { ValidSha(raw); });
  Case("duplicate exe", delegate { DuplicateExe(raw); });
  Case("missing digest", delegate { MissingDigest(raw); });
  Case("null digest", delegate { NullDigest(raw); });
  Case("custom feed", delegate { CustomFeed(raw); });
  Case("stale version", delegate { Stale(raw); });
  Case("wrong origin", delegate { WrongOrigin(raw); });
  Case("redirect", delegate { Redirect(args); });
  if (bad == 0) Console.WriteLine("PASS");
  else Console.WriteLine("bad=" + bad);
  return bad;
 }

 static string LiveOrFixture(string[] args) {
  if (args != null && args.Length > 0 && File.Exists(args[0])) {
   Note("payload file " + args[0] + " bytes=" + new FileInfo(args[0]).Length);
   return File.ReadAllText(args[0]);
  }
  Note("payload embedded fixture (no latest.json argument)");
  return Fixture();
 }

 static void ParseLive(string raw) {
  Updates.Info info = Updates.Parse(raw);
  Expect(!string.IsNullOrEmpty(info.Tag) && info.Version == info.Tag, "tag " + info.Tag);
  Expect(info.SawDraft && !info.Draft && info.SawPrerelease && !info.Prerelease, "stable flags");
  Updates.FileAsset exe = ExeOf(info);
  Expect(exe.Name == "AirBridge.exe" && exe.State == "uploaded" && exe.SizeKnown && exe.Size > 0 && exe.Size <= Updates.MaxExeBytes, "exe fields");
  string hex;
  Expect(Updates.TrySha256Digest(exe.Digest, out hex), "published digest");
  Expect(Updates.IsOfficialAssetUrl(exe.Url, info.Tag), "exe url");
  if (info.Files == 1) Expect(info.Download == exe.Url, "single-asset download filled");
  else Expect(string.IsNullOrEmpty(info.Download), "multi-asset download stays empty");
  Expect(info.Notes != null && info.Notes.IndexOf("https://github.com/pdog47/AirBridge/releases/tag/") == 0, "notes " + info.Notes);
  if (info.Tag == "v0.9.1" && info.Files == 1) {
   Expect(exe.Digest == ExeDigest && exe.Size == 173056, "v0.9.1 pin");
   Expect(info.Download == "https://github.com/pdog47/AirBridge/releases/download/v0.9.1/AirBridge.exe", "v0.9.1 download");
  }
  Note("public latest tag=" + info.Tag + " files=" + info.Files);
 }

 static void BothOrders(string raw) {
  string newer = Newer(OnlyExe(raw));
  Updates.FileAsset exe = ExeOf(Updates.Parse(newer));
  string zip = ZipAsset(Updates.Parse(newer).Tag);
  CheckOrder(Splice(newer, zip, false), "exe then zip", exe);
  CheckOrder(Splice(newer, zip, true), "zip then exe", exe);
 }

 static void CheckOrder(string body, string name, Updates.FileAsset exe) {
  Updates.Info info = Updates.Parse(body);
  Expect(info.Files == 2 && info.Listed.Count == 2 && string.IsNullOrEmpty(info.Download), name + " files=" + info.Files + " download empty=" + string.IsNullOrEmpty(info.Download));
  Updates.Outcome o = OfficialCheck(body);
  bool offered = o.Kind == "newer" && o.Install != null && o.Install.Ok;
  Expect(offered, name + " offer kind=" + o.Kind + " install=" + (o.Install != null && o.Install.Ok));
  if (o.Install != null) {
   Expect(o.Install.Url == "https://github.com/pdog47/AirBridge/releases/download/" + info.Tag + "/AirBridge.exe", name + " url");
   Expect(o.Install.Sha256 == HexOf(exe.Digest) && o.Install.Size == exe.Size && o.Install.Version == Updates.Canonical(info.Tag), name + " sha/size/version");
   Expect(o.Install.Url.IndexOf("AirBridge-Tracker.zip") < 0, name + " not the zip");
  }
  Expect(o.Message != null && o.Message.IndexOf("more than one file") < 0 && o.Message.IndexOf("will not download") < 0, name + " message");
  if (info.Files == 2 && string.IsNullOrEmpty(info.Download) && offered) NoteAssetCount();
 }

 static bool assetCountNoted;
 static void NoteAssetCount() {
  if (assetCountNoted) return;
  assetCountNoted = true;
  Note("asset count: install ignores extra files, but Outcome.Download is set only when exactly one https asset exists. With exe+zip the download link stays empty and the window falls back to the release page.");
 }

 static void ValidSha(string raw) {
  string body = Newer(OnlyExe(raw));
  Updates.FileAsset exe = ExeOf(Updates.Parse(body));
  string hex = HexOf(exe.Digest);
  Updates.Outcome o = OfficialCheck(body);
  Expect(o.Kind == "newer" && o.Install != null && o.Install.Ok, "one exe offer");
  if (o.Install == null) return;
  Expect(o.Install.Sha256 == hex, "hex " + o.Install.Sha256);
  string parsed;
  Expect(Updates.TrySha256Digest(exe.Digest, out parsed) && Updates.HashEquals(parsed, o.Install.Sha256), "digest parse");
  Expect(o.Install.Size == exe.Size && o.Install.Size <= Updates.MaxExeBytes, "size within cap");
  Updates.Offer judged = Updates.Judge(Official, Updates.Parse(body));
  Expect(judged.Ok && judged.Reason == null && judged.Sha256 == hex, "judge ok");
 }

 static void DuplicateExe(string raw) {
  string newer = Newer(OnlyExe(raw));
  string twice = Splice(newer, AssetInner(newer), false);
  Updates.Info info = Updates.Parse(twice);
  int exe = 0;
  for (int i = 0; i < info.Listed.Count; i++) if (info.Listed[i].Name == "AirBridge.exe") exe++;
  Expect(exe == 2 && info.Files == 2, "duplicate listed " + exe);
  Updates.Offer offer = Updates.Judge(Official, info);
  Updates.Outcome o = OfficialCheck(twice);
  Expect(!offer.Ok && offer.Reason == "asset" && o.Install == null && o.Kind == "newer", "duplicate blocked reason=" + offer.Reason);
  Expect(o.Message != null && o.Message.IndexOf("more than one file") >= 0, "duplicate message mentions file choice");
 }

 static void MissingDigest(string raw) {
  string newer = Newer(OnlyExe(raw));
  Updates.FileAsset exe = ExeOf(Updates.Parse(newer));
  string body = OmitDigest(newer, exe.Digest);
  Updates.Info info = Updates.Parse(body);
  Expect(info.Listed.Count == 1 && info.Listed[0].Digest == null, "digest omitted");
  Updates.Offer offer = Updates.Judge(Official, info);
  Updates.Outcome o = OfficialCheck(body);
  Expect(!offer.Ok && offer.Reason == "digest" && o.Install == null && o.Kind == "newer", "missing digest reason=" + offer.Reason);
  Expect(o.Message != null && o.Message.IndexOf("more than one file") < 0, "one file, no choice sentence");
  string zip = ZipAsset(Updates.Parse(newer).Tag);
  string mixed = OmitDigest(Splice(newer, zip, true), exe.Digest);
  Updates.Outcome multi = OfficialCheck(mixed);
  Updates.Offer multiOffer = Updates.Judge(Official, Updates.Parse(mixed));
  Expect(!multiOffer.Ok && multiOffer.Reason == "digest" && multi.Install == null, "zip digest does not cover a missing exe digest");
  Expect(multi.Message != null && multi.Message.IndexOf("more than one file") >= 0, "missing exe digest still adds the multi-file sentence");
 }

 static void NullDigest(string raw) {
  string basis = Newer(OnlyExe(raw));
  Updates.Info basisInfo = Updates.Parse(basis);
  string tag = basisInfo.Tag;
  Updates.FileAsset exe = ExeOf(basisInfo);
  string zipNull = ZipAsset(tag).Replace("\"digest\":\"sha256:" + ZipHex + "\"", "\"digest\":null");
  CheckNullZip(Splice(basis, zipNull, false), "exe then null zip");
  CheckNullZip(Splice(basis, zipNull, true), "null zip then exe");
  string exeNull = basis.Replace("\"digest\":\"" + exe.Digest + "\"", "\"digest\":null");
  CheckNullExe(exeNull, "null exe", false);
  string zip = ZipAsset(tag);
  CheckNullExe(Splice(exeNull, zip, false), "null exe then zip", true);
  CheckNullExe(Splice(exeNull, zip, true), "zip then null exe", true);
  string digestFirst = "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/" + tag + "\",\"assets\":[{\"digest\":null,\"name\":\"AirBridge.exe\",\"state\":\"uploaded\",\"size\":" + exe.Size.ToString() + ",\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/" + tag + "/AirBridge.exe\"}]}";
  CheckNullExe(digestFirst, "null digest before name", false);
  string swapped = Splice(basis, zipNull, true).Replace(
   "https://github.com/pdog47/AirBridge/releases/download/" + tag + "/AirBridge.exe",
   "https://github.com/other/AirBridge/releases/download/" + tag + "/AirBridge.exe");
  Updates.Offer badOrigin = Updates.Judge(Official, Updates.Parse(swapped));
  Updates.Outcome denied = OfficialCheck(swapped);
  Expect(!badOrigin.Ok && badOrigin.Reason == "url" && denied.Install == null, "null zip keeps a bad exe origin reason=" + badOrigin.Reason);
  bool dup = false;
  try {
   Updates.Parse(basis.Replace("\"digest\":\"" + exe.Digest + "\"", "\"digest\":null,\"digest\":\"" + exe.Digest + "\""));
  } catch (FormatException ex) { dup = ex.Message == "malformed"; }
  Expect(dup, "duplicate digest key");
 }

 static void CheckNullZip(string body, string name) {
  Updates.Info info = Updates.Parse(body);
  Updates.FileAsset exe = ExeOf(info);
  Expect(info.Files == 2 && exe.Digest != null, name + " parsed");
  Updates.Outcome o = OfficialCheck(body);
  Updates.Offer offer = Updates.Judge(Official, info);
  Expect(offer.Ok && offer.Reason == null && o.Kind == "newer" && o.Install != null && o.Install.Ok, name + " kind=" + o.Kind);
  if (o.Install != null) {
   Expect(o.Install.Sha256 == HexOf(exe.Digest) && o.Install.Url.IndexOf("/AirBridge.exe") >= 0 && o.Install.Url.IndexOf("AirBridge-Tracker.zip") < 0, name + " exe");
  }
  Expect(o.Message != null && o.Message.IndexOf("more than one file") < 0, name + " message");
 }

 static void CheckNullExe(string body, string name, bool multi) {
  Updates.Info info = Updates.Parse(body);
  Updates.FileAsset exe = ExeOf(info);
  Expect(exe.Digest == null, name + " stored null");
  Updates.Offer offer = Updates.Judge(Official, info);
  Updates.Outcome o = OfficialCheck(body);
  Expect(!offer.Ok && offer.Reason == "digest" && o.Install == null && o.Kind == "newer", name + " reason=" + offer.Reason + " kind=" + o.Kind);
  if (o.Message == null) { Expect(false, name + " message"); return; }
  if (multi) Expect(o.Message.IndexOf("more than one file") >= 0, name + " multi");
  else Expect(o.Message.IndexOf("more than one file") < 0, name + " one file");
 }

 static void CustomFeed(string raw) {
  string newer = Newer(OnlyExe(raw));
  string body = Splice(newer, ZipAsset(Updates.Parse(newer).Tag), false);
  string custom = "https://example.com/releases.json";
  Updates.Outcome o = Updates.Check(custom, delegate(string u, int t) { return body; });
  Updates.Offer offer = Updates.Judge(custom, Updates.Parse(body));
  Expect(o.Kind == "newer" && o.Install == null && !offer.Ok && offer.Reason == "custom", "custom reason=" + offer.Reason);
  Expect(o.Message != null && o.Message.IndexOf("will not download") >= 0, "custom read-only");
  Expect(!Updates.IsOfficialMetadataUrl(custom), "example is not official");
  if (o.Message != null && o.Message.IndexOf("more than one file") >= 0) Note("custom two-file feed also gets the choose-a-file sentence");
 }

 static void Stale(string raw) {
  Updates.Info info = Updates.Parse(raw);
  Updates.FileAsset exe = ExeOf(info);
  string liveHex;
  Expect(Updates.TrySha256Digest(exe.Digest, out liveHex), "live exe digest");
  int cmp = Updates.Compare(Updates.Current, info.Version);
  Updates.Outcome o = OfficialCheck(raw);
  Updates.Offer offer = Updates.Judge(Official, info);
  if (cmp > 0) {
   Expect(o.Kind == "older" && o.Install == null, "stale kind=" + o.Kind);
   Expect(!offer.Ok && offer.Reason == "not-newer", "judge stale reason=" + offer.Reason);
   Expect(o.Message != null && o.Message.IndexOf("newer than the published version") >= 0, "stale message");
   Expect(o.Install == null, "valid sha on an older release is not an install");
  } else if (cmp == 0) {
   Expect(o.Kind == "same" && o.Install == null, "published matches this build kind=" + o.Kind);
   Expect(!offer.Ok && offer.Reason == "not-newer", "judge current reason=" + offer.Reason);
  } else if (liveHex != null) {
   Expect(o.Kind == "newer" && o.Install != null && o.Install.Ok && o.Install.Sha256 == liveHex, "newer feed offers the checked exe");
  } else {
   Expect(o.Kind == "newer" && o.Install == null, "newer feed without an exe digest is not an install");
  }
  Note("published " + info.Version + " vs " + Updates.Current);
  if (string.IsNullOrEmpty(info.Tag)) throw new InvalidOperationException("tag");
  string same = raw.Replace(info.Tag, "v" + Updates.Current);
  Updates.Outcome cur = OfficialCheck(same);
  Expect(cur.Kind == "same" && cur.Install == null, "equal version kind=" + cur.Kind);
  if (info.Tag != "v0.0.1") {
   Updates.Outcome older = OfficialCheck(raw.Replace(info.Tag, "v0.0.1"));
   Expect(older.Kind == "older" && older.Install == null, "forced older kind=" + older.Kind);
  }
 }

 static void WrongOrigin(string raw) {
  string newer = Newer(OnlyExe(raw));
  string tag = Updates.Parse(newer).Tag;
  string body = Splice(newer, ZipAsset(tag), false);
  string[] urls = new string[] {
   "https://api.github.com/repos/other/AirBridge/releases/latest",
   "https://api.github.com/repos/pdog47/NotAirBridge/releases/latest",
   "https://github.com/pdog47/AirBridge/releases/latest",
   "https://api.github.com/repos/pdog47/AirBridge/releases/tags/v0.10.1"
  };
  for (int i = 0; i < urls.Length; i++) {
   string url = urls[i];
   Updates.Outcome o = Updates.Check(url, delegate(string u, int t) { return body; });
   Updates.Offer offer = Updates.Judge(url, Updates.Parse(body));
   Expect(o.Install == null && !offer.Ok && offer.Reason == "custom" && !Updates.IsOfficialMetadataUrl(url), "origin " + url);
  }
  string swapped = body.Replace(
   "https://github.com/pdog47/AirBridge/releases/download/" + tag + "/AirBridge.exe",
   "https://github.com/other/AirBridge/releases/download/" + tag + "/AirBridge.exe");
  Updates.Offer asset = Updates.Judge(Official, Updates.Parse(swapped));
  Updates.Outcome denied = OfficialCheck(swapped);
  Expect(!asset.Ok && asset.Reason == "url" && denied.Install == null, "asset owner reason=" + asset.Reason);
 }

 static void Redirect(string[] args) {
  string asset = "https://github.com/pdog47/AirBridge/releases/download/v0.9.1/AirBridge.exe";
  Expect(Updates.IsOfficialAssetUrl(asset, "v0.9.1"), "v0.9.1 asset url");
  Expect(Updates.IsSafeDownloadHop(asset, "https://release-assets.githubusercontent.com/github-production-release-asset/1?sp=r&sv=2018-11-09", "v0.9.1"), "cdn shape");
  Expect(!Updates.IsSafeDownloadHop(asset, "https://github-production-release-asset-2e65be.s3.amazonaws.com/AirBridge.exe", "v0.9.1"), "s3 host rejected");
  Expect(!Updates.IsSafeMetadataRedirect(Official, "https://release-assets.githubusercontent.com/a"), "metadata does not follow the cdn");
  if (args == null || args.Length < 2 || !File.Exists(args[1])) {
   Note("no captured redirect file; live hop not checked");
   Fail("live redirect", "missing redirect file");
   return;
  }
  string loc = File.ReadAllText(args[1]).Trim();
  Uri u;
  bool parsed = Uri.TryCreate(loc, UriKind.Absolute, out u);
  Expect(parsed, "redirect uri");
  if (!parsed) return;
  bool safe = Updates.IsSafeDownloadHop(asset, loc, "v0.9.1");
  string next = Updates.RedirectTarget(asset, loc);
  Expect(safe && next != null, "live hop host=" + u.Host + " query=" + (u.Query.Length > 0) + " safe=" + safe);
  Expect(string.Equals(u.Host, "release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase), "live host " + u.Host);
  Note("v0.9.1 AirBridge.exe redirect host=" + u.Host + " accepted=" + safe + ". No file was installed.");
 }

 static Updates.Outcome OfficialCheck(string body) {
  return Updates.Check(Official, delegate(string u, int t) {
   if (u != Official || t != Updates.TimeoutMs) throw new InvalidOperationException("check args");
   return body;
  });
 }

 static string Newer(string raw) {
  Updates.Info info = Updates.Parse(raw);
  if (info.Tag == null || raw.IndexOf(info.Tag) < 0) throw new InvalidOperationException("payload tag missing");
  string next = NextTag(info.Tag);
  if (next == info.Tag) throw new InvalidOperationException("tag did not advance");
  return raw.Replace(info.Tag, next);
 }

 static string NextTag(string tag) {
  if (Updates.Compare(tag, "0.11.10") < 0) return "v0.11.10";
  int[] parts;
  if (!Updates.TryParts(tag, out parts)) throw new InvalidOperationException("tag");
  parts[parts.Length - 1] = parts[parts.Length - 1] + 1;
  string next = "v";
  for (int i = 0; i < parts.Length; i++) {
   if (i > 0) next += ".";
   next += parts[i].ToString();
  }
  return next;
 }

 static string OnlyExe(string raw) {
  Updates.Info info = Updates.Parse(raw);
  Updates.FileAsset exe = ExeOf(info);
  if (exe.Digest == null || !exe.SizeKnown || string.IsNullOrEmpty(exe.State) || string.IsNullOrEmpty(info.Tag)) throw new InvalidOperationException("exe fields");
  return "{\"tag_name\":\"" + info.Tag + "\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/" + info.Tag + "\",\"assets\":[{\"name\":\"AirBridge.exe\",\"state\":\"" + exe.State + "\",\"size\":" + exe.Size.ToString() + ",\"digest\":\"" + exe.Digest + "\",\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/" + info.Tag + "/AirBridge.exe\"}]}";
 }

 static Updates.FileAsset ExeOf(Updates.Info info) {
  if (info == null || info.Listed == null) throw new InvalidOperationException("no assets");
  Updates.FileAsset hit = null;
  int found = 0;
  for (int i = 0; i < info.Listed.Count; i++) {
   if (info.Listed[i] != null && info.Listed[i].Name == "AirBridge.exe") { found++; hit = info.Listed[i]; }
  }
  if (found != 1 || hit == null) throw new InvalidOperationException("exe count " + found);
  return hit;
 }

 static string HexOf(string digest) {
  string hex;
  if (!Updates.TrySha256Digest(digest, out hex)) throw new InvalidOperationException("digest");
  return hex;
 }

 static string OmitDigest(string json, string digest) {
  string token = ",\"digest\":\"" + digest + "\"";
  int at = json.IndexOf(token);
  if (at < 0) throw new InvalidOperationException("digest token missing");
  return json.Remove(at, token.Length);
 }

 static string AssetInner(string json) {
  int open, close;
  AssetsSpan(json, out open, out close);
  return json.Substring(open + 1, close - open - 1).Trim();
 }

 static string Splice(string json, string extraObject, bool extraFirst) {
  int open, close;
  AssetsSpan(json, out open, out close);
  string inner = json.Substring(open + 1, close - open - 1).Trim();
  string joined = extraFirst ? extraObject + "," + inner : inner + "," + extraObject;
  return json.Substring(0, open + 1) + joined + json.Substring(close);
 }

 static void AssetsSpan(string json, out int open, out int close) {
  int mark = json.IndexOf("\"assets\":[");
  if (mark < 0) throw new InvalidOperationException("no assets");
  open = json.IndexOf('[', mark);
  close = MatchBracket(json, open);
 }

 static int MatchBracket(string s, int openBracket) {
  int depth = 0;
  bool inStr = false, esc = false;
  for (int i = openBracket; i < s.Length; i++) {
   char c = s[i];
   if (inStr) {
    if (esc) { esc = false; continue; }
    if (c == '\\') { esc = true; continue; }
    if (c == '"') inStr = false;
    continue;
   }
   if (c == '"') { inStr = true; continue; }
   if (c == '[' || c == '{') depth++;
   else if (c == ']' || c == '}') {
    depth--;
    if (depth == 0) return i;
   }
  }
  throw new InvalidOperationException("unbalanced");
 }

 static string ZipAsset(string tag) {
  return "{\"url\":\"https://api.github.com/repos/pdog47/AirBridge/releases/assets/9\",\"id\":9,\"node_id\":\"RA_kwDO\",\"name\":\"AirBridge-Tracker.zip\",\"label\":null,\"uploader\":{\"login\":\"pdog47\",\"id\":1,\"html_url\":\"https://github.com/pdog47\"},\"content_type\":\"application/zip\",\"state\":\"uploaded\",\"size\":24576,\"digest\":\"sha256:" + ZipHex + "\",\"download_count\":0,\"created_at\":\"2026-12-26T00:00:00Z\",\"updated_at\":\"2026-12-26T00:00:00Z\",\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/" + tag + "/AirBridge-Tracker.zip\"}";
 }

 static string Fixture() {
  return "{\"tag_name\":\"v0.9.1\",\"draft\":false,\"prerelease\":false,\"html_url\":\"https://github.com/pdog47/AirBridge/releases/tag/v0.9.1\",\"upload_url\":\"https://uploads.github.com/repos/pdog47/AirBridge/releases/1/assets{?name,label}\",\"author\":{\"login\":\"pdog47\",\"html_url\":\"https://github.com/pdog47\"},\"assets\":[{\"url\":\"https://api.github.com/repos/pdog47/AirBridge/releases/assets/1\",\"id\":1,\"node_id\":\"RA_kwDO\",\"name\":\"AirBridge.exe\",\"label\":null,\"uploader\":{\"login\":\"pdog47\",\"id\":1,\"html_url\":\"https://github.com/pdog47\"},\"content_type\":\"application/octet-stream\",\"state\":\"uploaded\",\"size\":173056,\"digest\":\"" + ExeDigest + "\",\"download_count\":0,\"created_at\":\"2026-12-26T00:00:00Z\",\"updated_at\":\"2026-12-26T00:00:00Z\",\"browser_download_url\":\"https://github.com/pdog47/AirBridge/releases/download/v0.9.1/AirBridge.exe\"}],\"body\":\"Check for updates.\"}";
 }

 static void Case(string name, Action act) {
  try { act(); }
  catch (Exception ex) {
   bad++;
   Console.WriteLine("FAIL " + name + " threw " + ex.GetType().Name + ": " + ex.Message);
  }
 }

 static void Expect(bool cond, string name) {
  if (!cond) { bad++; Console.WriteLine("FAIL " + name); }
  else Console.WriteLine("OK " + name);
 }

 static void Fail(string name, string detail) {
  bad++;
  Console.WriteLine("FAIL " + name + " " + detail);
 }

 static void Note(string text) { Console.WriteLine("NOTE " + text); }
}
