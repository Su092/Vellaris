using UnityEditor;

public sealed class BattleSpecialAmmoTextureImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (assetPath != "Assets/_Game/Resources/SpecialAmmo/Battle_atlas_FocusProgress.png") return;
        var texture = (TextureImporter)assetImporter;
        texture.textureType = TextureImporterType.Default;
        texture.alphaIsTransparency = true;
        texture.sRGBTexture = true;
        texture.npotScale = TextureImporterNPOTScale.None;
        texture.mipmapEnabled = false;
        texture.maxTextureSize = 512;
        texture.textureCompression = TextureImporterCompression.Uncompressed;
        texture.wrapMode = UnityEngine.TextureWrapMode.Clamp;
    }
}
