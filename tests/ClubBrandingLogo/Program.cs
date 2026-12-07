using System.Buffers.Binary;
using DualRoster.ClubBranding;

static void Check(bool result, string name)
{
    if (!result) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}

var sample = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNo2DLtPwAGTALKKtM96QAAAABJRU5ErkJggg==");
Check(ClubLogoPng.TryRead(sample, out var valid) && valid is { Width: 1, Height: 1 }, "A small PNG stages at its original dimensions");
Check(!ClubLogoPng.TryRead(sample[..^2], out _), "A truncated PNG is rejected before native decode");
Check(!ClubLogoPng.TryRead(sample.Concat(new byte[] { 5 }).ToArray(), out _), "Trailing unrelated bytes are rejected");
Check(!ClubLogoPng.TryRead(new byte[ClubLogoPng.MaximumBytes + 1], out _), "Oversized files are rejected");
var giant = sample.ToArray();
BinaryPrimitives.WriteUInt32BigEndian(giant.AsSpan(16, 4), ClubLogoPng.MaximumDimension + 1);
Check(!ClubLogoPng.TryRead(giant, out _), "Image dimensions are bounded before native decode");
var extra = new byte[] { 0, 0, 0, 4, 0x74, 0x45, 0x58, 0x74, 1, 2, 3, 4, 0, 0, 0, 0 };
var annotated = sample[..33].Concat(extra).Concat(sample[33..]).ToArray();
Check(ClubLogoPng.TryRead(annotated, out var cleaned) && cleaned!.Bytes.SequenceEqual(sample),
    "The copy carries image data without ancillary text or source metadata");
var impossible = sample.ToArray();
impossible[33] = 0x7f;
Check(!ClubLogoPng.TryRead(impossible, out _), "A declared chunk length cannot overrun the provided file");

var root = Path.Combine(Path.GetTempPath(), "DualRoster-clublogo-" + Guid.NewGuid().ToString("N"));
var home = ClubLogoFile.CareerPath(root, "88197", 27, "club");
var otherClub = ClubLogoFile.CareerPath(root, "88197", 27, "another");
var nextSave = ClubLogoFile.CareerPath(root, "88198", 27, "club");
var nextWorld = ClubLogoFile.CareerPath(root, "88197", 28, "club");
Check(home != null && home != otherClub && home != nextSave && home != nextWorld, "Save, world and club each isolate the local logo");
Check(ClubLogoFile.CareerPath(root, "../users", 27, "club") == null, "A slot cannot move the write outside its career folder");
var own = new ClubLogoKeys("club", "Phantom Esports", "Phantom", "shared");
var academy = new ClubLogoKeys("academy", "Phantom Academy", "Phantom A", "shared");
var aliases = own.UniqueFallbacks(new[] { own, academy, new ClubLogoKeys("Phantom", "Other", "Other", "Other") });
Check(!aliases.Contains("shared") && !aliases.Contains("Phantom") && aliases.Contains("Phantom Esports") && aliases.Contains("club"),
    "An academy's shared logo key and someone else's ID cannot pick up the club override");
try
{
    ClubLogoFile.Write(home!, valid!.Bytes);
    Check(ClubLogoFile.Read(home!)?.Bytes.SequenceEqual(sample) == true && ClubLogoFile.Read(otherClub!) == null,
        "The stored copy survives reload and leaves other clubs untouched");
    var previous = ClubLogoFile.Read(home!);
    ClubLogoFile.Write(home!, null);
    Check(ClubLogoFile.Read(home!) == null, "Reset removes only the local override");
    ClubLogoFile.Write(home!, previous!.Bytes);
    Check(ClubLogoFile.Read(home!)?.Bytes.SequenceEqual(sample) == true, "Restoring a captured override is reversible");
}
finally
{
    if (File.Exists(home)) File.Delete(home!);
}
