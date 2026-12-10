using DualRoster.Workshop;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DualRoster.Shared;

var root = Path.Combine(Path.GetTempPath(), "DualRosterChecks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(root, "runtime"));
int count = 0;
void Check(bool condition, string label) { if (!condition) throw new Exception(label); Console.WriteLine("PASS " + label); count++; }
void Reject(Action action, string label) { try { action(); } catch (Exception e) when (e is InvalidDataException or IOException or JsonException) { Check(true, label); return; } throw new Exception("Accepted " + label); }
var manifestPath = Path.Combine(root, "runtime", "workshop-loader.json");
void Write(WorkshopPackage p, string? extraEntry = null)
{
    var body = JsonSerializer.Serialize(p);
    File.WriteAllText(manifestPath, extraEntry == null ? body : body[..^1] + "," + extraEntry + "}");
}
WorkshopPackage Manifest(byte[] bytes) => new()
{
    Schema = 1,
    LoaderApi = 1,
    BootstrapApi = 1,
    WorkshopId = WorkshopPackage.ItemId,
    PackageGameHash = WorkshopPackage.GameHash,
    CompatibilityId = WorkshopPackage.Compatibility,
    Version = "0.9.9",
    Sha256 = Convert.ToHexString(SHA256.HashData(bytes))
};
var dll = Path.Combine(root, "runtime", "DualRoster.dll");
var cache = Path.Combine(root, "cache");

Check(WorkshopPackage.State(0) == PackageState.Unsubscribed, "No subscription");
Check(WorkshopPackage.State(4) == PackageState.Unsubscribed, "Cached files do not override unsubscribe");
Check(WorkshopPackage.State(1) == PackageState.WaitingForDownload, "New subscription waits for installation");
foreach (uint bit in new uint[] { 8, 16, 32 }) Check(WorkshopPackage.State(5 | bit) == PackageState.WaitingForDownload, "Never load while updating: " + bit);
Check(WorkshopPackage.State(5) == PackageState.Ready, "Subscribed installed content is ready");
byte[] first = { 1, 3, 5, 7 };
File.WriteAllBytes(dll, first); Write(Manifest(first));
var package = WorkshopPackage.Read(root);
var snapshot = package.Snapshot(root, cache);
Check(File.ReadAllBytes(Path.Combine(snapshot, "DualRoster.dll")).SequenceEqual(first), "Verified snapshot matches package");
File.WriteAllBytes(Path.Combine(snapshot, "DualRoster.dll"), new byte[] { 0 });
package.Snapshot(root, cache);
Check(File.ReadAllBytes(Path.Combine(snapshot, "DualRoster.dll")).SequenceEqual(first), "Damaged cache is replaced");
File.WriteAllText(Path.Combine(snapshot, "extra.txt"), "unexpected cached file");
Check(package.Snapshot(root, cache) == snapshot && Directory.GetFileSystemEntries(snapshot).Length == 1 &&
    File.ReadAllBytes(Path.Combine(snapshot, "DualRoster.dll")).SequenceEqual(first),
    "The plugin scan directory is rebuilt with exactly the verified assembly");
Check(Directory.EnumerateDirectories(cache, "*.quarantine-*").Any(path => File.Exists(Path.Combine(path, "extra.txt"))),
    "Unexpected cached content is retained outside the plugin scan directory");
byte[] updated = { 2, 4, 6, 8 };
File.WriteAllBytes(dll, updated);
Reject(() => package.Snapshot(root, cache), "Partial update/hash mismatch rejected");
Write(Manifest(updated) with { Version = "0.9.10" });
var nextSnapshot = WorkshopPackage.Read(root).Snapshot(root, cache);
Check(snapshot != nextSnapshot, "Update gets a separate snapshot");
Check(File.ReadAllBytes(Path.Combine(snapshot, "DualRoster.dll")).SequenceEqual(first), "Running version remains unchanged");
Check(File.ReadAllBytes(Path.Combine(nextSnapshot, "DualRoster.dll")).SequenceEqual(updated), "Next launch sees updated bytes");
var valid = Manifest(updated);
Write(valid with { PackageGameHash = new string('F', 64) });
Reject(() => WorkshopPackage.Read(root), "Incompatible game assembly fingerprint rejected");
Write(valid with { BootstrapApi = 2 });
Reject(() => WorkshopPackage.Read(root), "Incompatible bootstrap API rejected");
Write(Manifest(updated), extraEntry: "\"schema\":1");
Reject(() => WorkshopPackage.Read(root), "Duplicate manifest fields rejected");
Write(Manifest(updated), extraEntry: "\"GameMetadataHash\":\"" + new string('F', 64) + "\"");
Reject(() => WorkshopPackage.Read(root), "Incompatible declared metadata fingerprint rejected");
Write(Manifest(updated), extraEntry: "\"GameMetadataHash\":null");
Reject(() => WorkshopPackage.Read(root), "Null declared metadata fingerprint rejected");
Write(Manifest(updated), extraEntry: "\"GameMetadataHash\":\"" + GameCompatibility.MetadataSha256 + "\"");
File.WriteAllText(manifestPath, File.ReadAllText(manifestPath), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
var manifestSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manifestPath)));
Check(WorkshopPackage.Read(root, manifestSha256).Version == "0.9.9", "Verified receipt and UTF-8 BOM are accepted");
File.AppendAllText(manifestPath, Environment.NewLine);
Reject(() => WorkshopPackage.Read(root, manifestSha256), "Changed manifest no longer matches the installation receipt");
foreach (var (name, manifest) in new[]
{
    ("schema", valid with { Schema = 2 }),
    ("api", valid with { LoaderApi = 2 }),
    ("item", valid with { WorkshopId = 1 }),
    ("compatibility", valid with { CompatibilityId = "other-build" }),
    ("version", valid with { Version = "../bad" }),
    ("hash", valid with { Sha256 = new string('Z', 64) }),
    ("null hash", valid with { Sha256 = null! })
})
{
    Write(manifest);
    Reject(() => WorkshopPackage.Read(root), "Incompatible " + name);
}
Write(Manifest(updated)); File.Delete(dll);
Reject(() => WorkshopPackage.Read(root).Snapshot(root, cache), "Missing DLL rejected without cached fallback");
using (var oversized = File.Create(dll)) oversized.SetLength(33 * 1024 * 1024);
try { Reject(() => WorkshopPackage.Read(root).Snapshot(root, cache), "Oversized DLL rejected before reading"); }
finally { File.Delete(dll); }
File.WriteAllText(Path.Combine(root, "runtime", "workshop-loader.json"), "{");
Reject(() => WorkshopPackage.Read(root), "Truncated manifest rejected");
File.WriteAllText(Path.Combine(root, "runtime", "workshop-loader.json"), new string(' ', 20000));
Reject(() => WorkshopPackage.Read(root), "Oversized manifest rejected");
foreach (var phase in Enum.GetValues<LoaderPhase>())
{
    Check(CareerGatePolicy.CanEnter(phase, false) == (phase == LoaderPhase.Ready), "Career waits in state " + phase);
    Check(CareerGatePolicy.CanEnter(phase, true), "Explicit unmodded confirmation in state " + phase);
}
UiText.LanguageProvider = () => "ru-RU";
Check(UiText.Main == "Основа" && UiText.Decline == "Отказаться" && UiText.GateWarning.Contains("академии"), "Russian actions and risk explanation");
UiText.LanguageProvider = () => "en-GB";
Check(UiText.Main == "Main team" && UiText.Decline == "Decline" && UiText.GateWarning.Contains("academy"), "English actions and risk explanation");
Check(UiText.Register(true) != UiText.Register(false), "Translated actions identify the intended roster");
UiText.LanguageProvider = () => "fr-FR";
Check(!UiText.IsRussian && UiText.GateTitle == "The mod is not ready", "Unsupported game language falls back to English");
UiText.LanguageProvider = null;
Console.WriteLine($"{count} package, career gate and localization checks passed. Temporary fixtures: {root}");
