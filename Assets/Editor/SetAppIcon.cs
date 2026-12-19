using UnityEditor;
using UnityEditor.Android;
using UnityEngine;

/// Ставит иконку приложения (Assets/Icons/app-icon.png) и версию 1.4.
/// Запуск: Unity -batchmode -executeMethod SetAppIcon.Apply
public static class SetAppIcon
{
    public static void Apply()
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icons/app-icon.png");
        if (tex == null)
        {
            Debug.LogError("ICON: не нашлась Assets/Icons/app-icon.png");
            EditorApplication.Exit(1);
            return;
        }

        // Обычные иконки по платформам.
        var sizes = PlayerSettings.GetIconSizesForTargetGroup(BuildTargetGroup.Android);
        Debug.Log("ICON sizes Android: " + string.Join(",", sizes));
        var icons = new Texture2D[sizes.Length];
        for (int i = 0; i < icons.Length; i++) icons[i] = tex;
        PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Android, icons, IconKind.Any);
        PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Android, icons, IconKind.Application);
        PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Standalone, new[] { tex }, IconKind.Any);

        // Android adaptive icon: фон — та же картинка, передний план
        // прозрачный (иначе маска обрежет сцену).
        foreach (var kind in new[] { AndroidPlatformIconKind.Adaptive })
        {
            var platformIcons = PlayerSettings.GetPlatformIcons(BuildTargetGroup.Android, kind);
            foreach (var icon in platformIcons)
            {
                // Слой 0 — foreground, слой 1 — background.
                icon.SetTexture(null, 0);
                if (kind == AndroidPlatformIconKind.Adaptive && icon.maxLayerCount > 1)
                    icon.SetTexture(tex, 1);
            }
            PlayerSettings.SetPlatformIcons(BuildTargetGroup.Android, kind, platformIcons);
        }

        PlayerSettings.bundleVersion = "1.4";
        PlayerSettings.Android.bundleVersionCode = 5;
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.kaktys.beyondrooms");

        AssetDatabase.SaveAssets();
        Debug.Log("ICON OK: иконка поставлена, версия 1.4 (5), пакет com.kaktys.beyondrooms");
    }
}
