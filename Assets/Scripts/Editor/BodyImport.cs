using UnityEditor;

namespace DH.EditorTools
{
    /// <summary>First-time import settings for the base bodies, so nobody has to set Humanoid by hand. Later changes in the Inspector are kept.</summary>
    sealed class BodyImport : AssetPostprocessor
    {
        const string Folder = "Assets/Art/Characters/Base/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder) || !assetImporter.importSettingsMissing) return;
            ModelImporter m = (ModelImporter)assetImporter;
            m.animationType = ModelImporterAnimationType.Human;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.optimizeGameObjects = false;
            m.importAnimation = false;
            m.importBlendShapes = true;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder) || !assetImporter.importSettingsMissing) return;
            if (assetPath.EndsWith("_TintMask.png")) ((TextureImporter)assetImporter).sRGBTexture = false;
        }
    }
}
