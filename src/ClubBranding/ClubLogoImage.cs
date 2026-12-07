using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DualRoster.ClubBranding;

internal sealed class ClubLogoImage : IDisposable
{
    private readonly Texture2D _texture;
    internal Sprite Sprite { get; }

    private ClubLogoImage(Texture2D texture, Sprite sprite)
    {
        _texture = texture;
        Sprite = sprite;
    }

    internal static ClubLogoImage Decode(ClubLogoPng png)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(png.Bytes), true) ||
                texture.width != png.Width || texture.height != png.Height)
                throw new InvalidDataException("The PNG data could not be decoded.");
            var sprite = Sprite.Create(texture, new Rect(0, 0, png.Width, png.Height), new Vector2(.5f, .5f), 100f);
            if (sprite == null) throw new InvalidDataException("The PNG did not produce a sprite.");
            return new ClubLogoImage(texture, sprite);
        }
        catch
        {
            Object.Destroy(texture);
            throw;
        }
    }

    public void Dispose()
    {
        Object.Destroy(Sprite);
        Object.Destroy(_texture);
    }
}

internal sealed class ClubLogoDraft : IDisposable
{
    private readonly ClubLogoPng _png;
    private ClubLogoImage? _preview;
    internal ClubLogoPng? Data => _preview == null ? null : _png;
    internal Sprite? Sprite => _preview?.Sprite;

    internal ClubLogoDraft(ClubLogoPng png, ClubLogoImage preview)
    {
        _png = png;
        _preview = preview;
    }

    public void Dispose()
    {
        var image = _preview;
        _preview = null;
        image?.Dispose();
    }
}

internal sealed record ClubLogoSnapshot(string Path, ClubLogoPng? Data);
