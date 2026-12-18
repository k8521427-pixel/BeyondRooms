using UnityEngine;

/// Форсирует альбомную ориентацию и прячет системные панели Android.
///
/// Панели приходится возвращать на каждом входе в фокус: MIUI (и большинство
/// других оболочек) показывает статус-бар с часами снова после каждого диалога,
/// сворачивания шторки и возврата из другого приложения. Один вызов на старте
/// через несколько минут перестаёт работать, и полоса с часами залезает
/// поверх верхнего края экрана — прямо на игровые кнопки.
public sealed class MobileScreen : MonoBehaviour
{
    /// Флаги systemUiVisibility:
    /// LAYOUT_STABLE | LAYOUT_HIDE_NAVIGATION | LAYOUT_FULLSCREEN |
    /// HIDE_NAVIGATION | FULLSCREEN | IMMERSIVE_STICKY
    private const int ImmersiveSticky = 0x0404 | 0x0002 | 0x0004 | 0x1000 | 0x0100 | 0x0200;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (!Application.isMobilePlatform) return;

        // Отдельный объект, живущий всю игру: сцену перезагружают при смене
        // комнат, а панели должны возвращаться в скрытое состояние каждый раз.
        var go = new GameObject("MobileScreen");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<MobileScreen>();
    }

    private void Awake()
    {
        Screen.autorotateToPortrait = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        HideSystemBars();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus) HideSystemBars();
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused) HideSystemBars();
    }

    /// Ставит флаги через Java: в манифесте Unity не пишет признак
    /// immersive, поэтому единственный способ убрать статус-бар — runtime.
    private static void HideSystemBars()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var window = activity.Call<AndroidJavaObject>("getWindow"))
            using (var decor = window.Call<AndroidJavaObject>("getDecorView"))
            {
                decor.Call("setSystemUiVisibility", ImmersiveSticky);
            }
        }
        catch (System.Exception e)
        {
            // Не критично: без этого просто останется статус-бар.
            Debug.LogWarning("MobileScreen: не удалось скрыть системные панели: " + e.Message);
        }
#endif
    }
}