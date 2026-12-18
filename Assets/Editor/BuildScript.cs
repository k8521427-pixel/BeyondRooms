using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// Сборка Windows и Android. Сцены берутся из Build Settings
/// (их создаёт Beyond Rooms/Создать сцены).
public static class BuildScript
{
    private const string WinDir = "Builds/Windows";
    private const string WinExe = "Connections.exe";
    private const string AndroidDir = "Builds/Android";
    private const string ApkName = "BeyondRooms.apk";

    [MenuItem("Beyond Rooms/Собрать Windows x64")]
    public static void BuildWin64()
    {
        Directory.CreateDirectory(WinDir);
        Build(BuildTarget.StandaloneWindows64, Path.Combine(WinDir, WinExe));
    }

    [MenuItem("Beyond Rooms/Собрать Android (APK)")]
    public static void BuildAndroid()
    {
        Directory.CreateDirectory(AndroidDir);
        PlayerSettings.productName = "Beyond Rooms";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.example.beyondrooms");
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;

        // Только альбомная ориентация. По умолчанию Unity пишет в манифест
        // android:screenOrientation="fullSensor" (13), и телефон при повороте
        // уезжает в портрет, где интерфейс и кнопки едут в угол.
        //
        // AutoRotation с запретом портрета даёт userLandscape (11), но он
        // уважает блокировку автоповорота в настройках MIUI — при включённой
        // блокировке приложение остаётся в портрете. Фиксированная альбомная
        // даёт android:screenOrientation="landscape" и не зависит от настроек
        // телефона.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        // Панели Android: Default = immersive, статус-бар и навигация скрыты,
        // а свайп от края показывает их ненадолго. Вариант
        // ShowTransientBarsBySwipe (то, что было прописано в проекте) оставляет
        // статус-бар на экране постоянно, и он накрывает верхние кнопки.
        PlayerSettings.Android.systemBarsBehavior = AndroidSystemBarsBehavior.Default;

        // Sensor, а не User: иначе MIUI со включённой блокировкой автоповорота
        // разворачивает игру в портрет.
        PlayerSettings.Android.autoRotationBehavior = AndroidAutoRotationBehavior.Sensor;

        // Рисуем под вырез/чёлку, а не внутри безопасной зоны.
        PlayerSettings.Android.renderOutsideSafeArea = true;

        // Часть телефонов на 64-битном SoC (например Redmi 9C, Helio G80) сидит
        // на 32-битной Android — им нужен armeabi-v7a, иначе INSTALL_FAILED_NO_MATCHING_ABIS.
        PlayerSettings.Android.targetArchitectures =
            AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;

        // Старые телефоны (Adreno 505/506 и т.п.) плохо тянут Vulkan —
        // оставляем только OpenGLES3. Это ещё и уменьшает размер сборки.
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.openGLRequireES31 = false;
        PlayerSettings.openGLRequireES31AEP = false;
        PlayerSettings.openGLRequireES32 = false;
        PlayerSettings.gpuSkinning = false;
        PlayerSettings.SetMobileMTRendering(BuildTargetGroup.Android, true);

        SetupAndroidSigning();
        Build(BuildTarget.Android, Path.Combine(AndroidDir, ApkName));
    }

    /// Без подписи Android не устанавливает APK. Используем отладочный
    /// keystore из стандартного места; генерируем его, если его нет.
    private static void SetupAndroidSigning()
    {
        var dir = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".android");
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        var ks = Path.Combine(dir, "debug.keystore");
        if (!File.Exists(ks))
        {
            var kt = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool.exe");
            if (!File.Exists(kt)) kt = "keytool";
            var args = string.Format(
                "-genkeypair -v -keystore \"{0}\" -storepass android -alias androiddebugkey " +
                "-keypass android -keyalg RSA -keysize 2048 -validity 10950 " +
                "-dname \"CN=Android Debug,O=Android,C=US\"", ks);
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"" + kt + "\" " + args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            var p = System.Diagnostics.Process.Start(psi);
            if (p != null)
            {
                p.WaitForExit(60000);
                Debug.Log("keystore: " + p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd());
            }
        }
        Debug.Log("Signing with keystore: " + ks + " exists=" + File.Exists(ks));

        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = ks;
        PlayerSettings.Android.keystorePass = "android";
        PlayerSettings.Android.keyaliasName = "androiddebugkey";
        PlayerSettings.Android.keyaliasPass = "android";
    }

    private static void Build(BuildTarget target, string outPath)
    {
        var scenes = new List<string>();
        foreach (var s in EditorBuildSettings.scenes)
            if (s.enabled) scenes.Add(s.path);
        if (scenes.Count == 0)
        {
            Debug.LogError("BUILD RESULT: Failed — нет сцен в Build Settings. Запусти Beyond Rooms/Создать сцены.");
            return;
        }

        var opts = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = outPath,
            target = target,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        var s2 = report.summary;
        Debug.Log(string.Format("BUILD RESULT: {0} ошибок={1} размер={2} путь={3}",
            s2.result, s2.totalErrors, s2.totalSize, outPath));

        WriteBuildInfo(target, outPath, s2);
    }

    /// Пишет рядом со сборкой файл BUILD_INFO.txt.
    ///
    /// Зачем: у Windows-сборки сам Connections.exe всегда датирован днём первой
    /// сборки — Unity перезаписывает лаунчер только при смене настроек плеера.
    /// Из-за этого новый чат (и человек) решает, что сборка старая, и ищет
    /// «правильный» exe по дате. Этот файл даёт однозначный ответ: когда
    /// собрано, что именно и сколько весит.
    private static void WriteBuildInfo(BuildTarget target, string outPath, BuildSummary s)
    {
        try
        {
            var abs = Path.GetFullPath(outPath);
            var dir = Path.GetDirectoryName(abs);
            if (string.IsNullOrEmpty(dir)) return;

            var size = File.Exists(abs) ? new FileInfo(abs).Length : 0;

            // Для Windows отдельно отмечаем дату кода: именно она показывает
            // свежесть сборки, в отличие от даты лаунчера.
            var codeStamp = "—";
            if (target == BuildTarget.StandaloneWindows64)
            {
                var dll = Path.Combine(dir, "Connections_Data", "Managed", "Assembly-CSharp.dll");
                if (File.Exists(dll))
                    codeStamp = File.GetLastWriteTime(dll).ToString("yyyy-MM-dd HH:mm:ss");
            }

            var nl = System.Environment.NewLine;
            var text =
                "BUILD INFO" + nl +
                "==================" + nl +
                "target      : " + target + nl +
                "built at    : " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + nl +
                "result      : " + s.result + nl +
                "errors      : " + s.totalErrors + nl +
                "output      : " + abs + nl +
                "exists      : " + File.Exists(abs) + nl +
                "bytes       : " + size + nl +
                "code dll at : " + codeStamp + nl +
                "unity       : " + Application.unityVersion + nl;

            // Пояснение про дату лаунчера имеет смысл только для Windows:
            // у Android файла Connections.exe нет вообще.
            if (target == BuildTarget.StandaloneWindows64)
                text += nl +
                    "ВАЖНО: дата файла Connections.exe не показательна — Unity" + nl +
                    "перезаписывает его только при смене настроек плеера. Смотри" + nl +
                    "строку 'code dll at' выше." + nl;

            File.WriteAllText(Path.Combine(dir, "BUILD_INFO.txt"), text,
                new System.Text.UTF8Encoding(false));
            Debug.Log("BUILD INFO: " + Path.Combine(dir, "BUILD_INFO.txt"));
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("BUILD INFO: не удалось записать: " + e.Message);
        }
    }
}
