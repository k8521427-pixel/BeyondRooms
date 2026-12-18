using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Создаёт две сцены прототипа кодом, чтобы не собирать их вручную:
///   Menu.unity — камера + MenuManager (главное меню)
///   Game.unity — GameBootstrap (сам уровень)
/// и прописывает их в Build Settings.
public static class SceneBuilder
{
    private const string ScenesDir = "Assets/Scenes";
    private const string MenuPath = ScenesDir + "/Menu.unity";
    private const string GamePath = ScenesDir + "/Game.unity";

    [MenuItem("Beyond Rooms/Создать сцены")]
    public static void BuildScenes()
    {
        if (!Directory.Exists(ScenesDir)) Directory.CreateDirectory(ScenesDir);

        // --- Меню ---
        var menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("MenuCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.04f, 0.04f, 0.03f);
        camGo.tag = "MainCamera";
        new GameObject("MenuManager").AddComponent<MenuManager>();
        EditorSceneManager.SaveScene(menu, MenuPath);

        // --- Уровень ---
        var game = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("GameBootstrap").AddComponent<GameBootstrap>();
        EditorSceneManager.SaveScene(game, GamePath);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MenuPath, true),
            new EditorBuildSettingsScene(GamePath, true),
        };
        AssetDatabase.SaveAssets();
        Debug.Log("SCENES: созданы " + MenuPath + " и " + GamePath);
    }
}
