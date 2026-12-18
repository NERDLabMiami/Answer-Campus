using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Answer Campus > Build Closing Credits Scene: creates Assets/Scenes/Closing Credits.unity
// (camera + ClosingCredits) and adds it to Build Settings.
public static class ClosingCreditsSceneBuilder
{
    const string ScenePath = "Assets/Scenes/" + ClosingCredits.SceneName + ".unity";
    const string TextPath  = "Assets/Data/ClosingCredits.txt";
    const string FontPath  = "Assets/Fonts/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

    [MenuItem("Answer Campus/Build Closing Credits Scene")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        if (System.IO.File.Exists(ScenePath) &&
            !EditorUtility.DisplayDialog("Closing Credits", $"{ScenePath} already exists. Rebuild it?", "Rebuild", "Cancel"))
            return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGO = new GameObject("Main Camera", typeof(Camera));
        camGO.tag = "MainCamera";
        var cam = camGO.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.orthographic = true;

        var creditsGO = new GameObject("Closing Credits", typeof(ClosingCredits));
        var credits = creditsGO.GetComponent<ClosingCredits>();
        credits.creditsText = AssetDatabase.LoadAssetAtPath<TextAsset>(TextPath);
        credits.font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(FontPath);
        if (credits.creditsText == null)
            Debug.LogWarning($"[ClosingCreditsSceneBuilder] {TextPath} not found; assign creditsText manually.");

        EditorSceneManager.SaveScene(scene, ScenePath);

        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        Debug.Log($"[ClosingCreditsSceneBuilder] Built {ScenePath} and added it to Build Settings.");
    }
}
