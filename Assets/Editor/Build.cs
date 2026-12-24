using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class Build
{
    static string[] Setup()
    {
        Directory.CreateDirectory("Assets/Scenes");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };
        PlayerSettings.companyName = "Kaktys";
        PlayerSettings.productName = "BeyondRooms";
        PlayerSettings.bundleVersion = "2.0.0";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.kaktys.beyondrooms");
        PlayerSettings.Android.bundleVersionCode = 27;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = "/home/hatch/.android/debug.keystore";
        PlayerSettings.Android.keystorePass = "android";
        PlayerSettings.Android.keyaliasName = "androiddebugkey";
        PlayerSettings.Android.keyaliasPass = "android";
        var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        arr.arraySize = 2;
        arr.GetArrayElementAtIndex(0).objectReferenceValue = Shader.Find("Standard");
        arr.GetArrayElementAtIndex(1).objectReferenceValue = Shader.Find("Unlit/Color");
        so.ApplyModifiedProperties();
        return new[] { "Assets/Scenes/Main.unity" };
    }
    public static void Android()
    {
        var scenes = Setup();
        Directory.CreateDirectory("Builds/Android");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = scenes, locationPathName = "Builds/Android/BeyondRooms.apk",
            target = BuildTarget.Android, options = BuildOptions.None });
        Debug.Log("BUILD RESULT: " + r.summary.result + " errors=" + r.summary.totalErrors);
        if (r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(2);
    }
    public static void Linux()
    {
        var scenes = Setup();
        Directory.CreateDirectory("Builds/Linux");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = scenes, locationPathName = "Builds/Linux/BeyondRooms",
            target = BuildTarget.StandaloneLinux64, options = BuildOptions.None });
        Debug.Log("BUILD RESULT: " + r.summary.result + " errors=" + r.summary.totalErrors);
        if (r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(2);
    }
}
