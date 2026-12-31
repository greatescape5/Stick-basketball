using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DH.EditorTools
{
    /// <summary>One-click Windows build. The game sets itself up in any scene, so an empty one is all it needs.</summary>
    static class BuildMenu
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Street Ball/Build for Windows")]
        static void Windows()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory("Assets/Scenes");
                EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single), ScenePath);
            }
            BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Windows/StreetBall.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.ShowBuiltPlayer
            });
        }
    }
}
