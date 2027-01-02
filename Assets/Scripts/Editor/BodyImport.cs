using UnityEditor;

namespace DH.EditorTools
{
    /// <summary>
    /// Import settings for the base bodies, the clothes, the faces and the court, so nobody has to set them by hand. Model settings are only written the
    /// first time, so later changes in the Inspector are kept.
    /// </summary>
    sealed class BodyImport : AssetPostprocessor
    {
        const string Bodies = "Assets/Art/Characters/Base/", CourtArt = "Assets/Resources/Court/", Clothes = "Assets/Resources/Clothes/", FaceArt = "Assets/Resources/Faces/";

        /// <summary>Raise this to make Unity import everything again with new settings.</summary>
        public override uint GetVersion() => 5;

        void OnPreprocessModel()
        {
            bool court = assetPath.StartsWith(CourtArt);
            if (!court && !assetPath.StartsWith(Bodies)) return;
            ModelImporter m = (ModelImporter)assetImporter;
            // Always set. Worked-out normals for the face and build shapes split at tight folds, which leaves bright edges around the eyes, nose and mouth.
            if (!court) m.importBlendShapeNormals = ModelImporterNormals.None;
            // The game bends the head into each face, so it has to be able to read the points.
            if (!court) m.isReadable = true;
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
            if (!assetPath.StartsWith(Bodies) && !assetPath.StartsWith(CourtArt) && !assetPath.StartsWith(Clothes) && !assetPath.StartsWith(FaceArt)) return;
            // Stops the far side of a map showing along its edge.
            if (assetPath.StartsWith(FaceArt)) ((TextureImporter)assetImporter).wrapMode = UnityEngine.TextureWrapMode.Clamp;
            // These hold directions and amounts, not colours.
            if (assetPath.EndsWith("_TintMask.png") || assetPath.EndsWith("_Looks.png") || assetPath.EndsWith("_N.png") || assetPath.EndsWith("_Map.png") || assetPath.StartsWith(FaceArt + "Edge_")) ((TextureImporter)assetImporter).sRGBTexture = false;
        }
    }
}
