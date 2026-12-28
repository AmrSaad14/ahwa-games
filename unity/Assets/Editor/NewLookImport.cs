// The new look's pictures (Resources/UI/New) keep their own size and shape: Unity would otherwise stretch them to
// powers of two and soften them.
using UnityEditor;

public class NewLookImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/Resources/UI/New/")) return;
        var t = (TextureImporter)assetImporter;
        t.npotScale = TextureImporterNPOTScale.None;
        t.maxTextureSize = 4096;
        t.textureCompression = TextureImporterCompression.Compressed;
        // (the pictures of the screens are drawn at their size: no smaller copies; the table and boards need them)
        string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        bool flat = n == "lobby" || n.StartsWith("splash") || n.StartsWith("t_") || n.StartsWith("w_") || n.StartsWith("g_");
        t.mipmapEnabled = !flat;
        t.anisoLevel = flat ? 1 : 4;
    }
}
