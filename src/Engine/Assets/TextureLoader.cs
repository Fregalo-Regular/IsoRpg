using Engine.Graphics;
using Silk.NET.OpenGL;
using StbImageSharp;

namespace Engine.Assets;

/// Загрузка изображений в текстуру. Путь резолвится так же, как у glTF/сцен.
public static class TextureLoader
{
    public static bool Exists(string relativePath) => File.Exists(AssetPath.Resolve(relativePath));

    public static Texture2D LoadRgba(GL gl, string relativePath)
    {
        var img = ImageResult.FromMemory(File.ReadAllBytes(AssetPath.Resolve(relativePath)),
                                         ColorComponents.RedGreenBlueAlpha);
        return Texture2D.FromRgba(gl, img.Width, img.Height, img.Data);
    }
}