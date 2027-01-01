using UnityEditor;

namespace DH.EditorTools
{
    /// <summary>
    /// Import settings for the base bodies and the court, so nobody has to set them by hand. Model settings are only written the
    /// first time, so later changes in the Inspector are kept.
    /// </summary>
    sealed class BodyImport : AssetPostprocessor
    {
        const string Bodies = "Assets/Art/Characters/Base/", CourtArt = "Assets/Resources/Court/";

        /// <summary>Raise this to make Unity import everything again with new settings.</summary>
        public override uint GetVersion() => 3;

        void OnPreprocessModel()
        {
            bool court = assetPath.StartsWith(CourtArt);
            if (!court && !assetPath.StartsWith(Bodies)) return;
            ModelImporter m = (ModelImporter)assetImporter;
            // Always set. Worked-out normals for the face and build shapes split at tight folds, which leaves bright edges around the eyes, nose and mouth.
            if (!court) m.importBlendShapeNormals = ModelImporterNormals.None;
            if (!assetImporter.importSettingsMissing) return;
            m.importAnimation = false;
            if (court || assetPath.Contains("DH_Extras_")) { m.animationType = ModelImporterAnimationType.None; return; }
            m.animationType = ModelImporterAnimationType.Human;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.optimizeGameObjects = false;
            m.importBlendShapes = true;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Bodies) && !assetPath.StartsWith(CourtArt)) return;
            // These hold directions and amounts, not colours.
            if (assetPath.EndsWith("_TintMask.png") || assetPath.EndsWith("_Looks.png") || assetPath.EndsWith("_N.png")) ((TextureImporter)assetImporter).sRGBTexture = false;
        }
    }
}
