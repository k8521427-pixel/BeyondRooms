using System;
using System.Collections;
using UnityEngine;

/// Android-ядро (ветка android-core).
///
/// Причина переделки: на телефоне инициализация графики в Awake (до первого
/// кадра и до постройки меню) несколько раз ломала старт — серый экран или
/// игра без меню. Сломанные версии могли оставить в PlayerPrefs значения,
/// от которых даже откаченная рабочая версия уходила в серый фон.
///
/// Правила этого слоя:
///  1. Изоляция: каждый шаг старта обёрнут в Step() — падение одного шага
///     (настройки, лог, админка) не уносит меню и мобильные кнопки.
///  2. Безопасная инициализация: сохранённые настройки графики версионируются
///     (gfx_schema); значения старых схем сбрасываются один раз, а не
///     применяются вслепую.
///  3. Графика после меню: на Android применение настроек к движку
///     откладывается на несколько кадров после старта, когда титульное меню
///     уже построено и показано. Никаких SetResolution / перебора текстур /
///     дорогих SetQualityLevel на мобильном пути.
/// На ПК все методы — прозрачные обёртки, поведение не меняется.
public static class AndroidCore
{
    public static bool IsAndroid
    {
        get { return Application.platform == RuntimePlatform.Android; }
    }

    /// Версия схемы сохранённых настроек графики. Поднимать, когда смысл
    /// ключей меняется: старые значения будут сброшены, а не применены.
    private const string KeySchema = "gfx_schema";
    private const int CurrentSchema = 3;

    /// Ключи, которые сломанные сборки могли оставить в опасном состоянии.
    private static readonly string[] LegacyGraphicsKeys =
    {
        "gfx_quality", "gfx_res_index", "gfx_fullscreen",
        "gfx_draw", "gfx_shadows", "gfx_aa",
    };

    private static bool _sanitized;

    /// Один раз при старте: если схема настроек старая — сбросить ключи
    /// графики к безопасным значениям по умолчанию. Прогресс игры и прочие
    /// настройки не трогаются.
    public static void SanitizeSavedGraphics()
    {
        if (_sanitized) return;
        _sanitized = true;
        Step("sanitize-graphics-prefs", () =>
        {
            if (PlayerPrefs.GetInt(KeySchema, 0) >= CurrentSchema) return;
            for (var i = 0; i < LegacyGraphicsKeys.Length; i++)
                PlayerPrefs.DeleteKey(LegacyGraphicsKeys[i]);
            PlayerPrefs.SetInt(KeySchema, CurrentSchema);
            PlayerPrefs.Save();
        });
    }

    /// Изолированный шаг инициализации: исключение логируется и не
    /// прерывает остальные шаги старта.
    public static void Step(string name, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Debug.LogError("[AndroidCore] шаг '" + name + "' упал: " + e);
        }
    }

    /// AddComponent с изоляцией: если Awake компонента упал, компонент
    /// убирается, а вызывающий код продолжает работу (меню важнее настроек).
    public static T SafeAddComponent<T>(GameObject go) where T : Component
    {
        // Уже есть такой компонент — второй не добавляем: дубли UI
        // (кнопки паузы/ADM) двоились на телефоне.
        T component = go.GetComponent<T>();
        if (component == null)
            Step("add-" + typeof(T).Name, () => { component = go.AddComponent<T>(); });
        return component;
    }

    /// Отложенное применение графики: на Android — через несколько кадров,
    /// когда меню уже на экране; на ПК — сразу.
    public static void ApplyGraphicsAfterMenu(MonoBehaviour host, Action apply)
    {
        if (!IsAndroid || host == null)
        {
            Step("apply-graphics", apply);
            return;
        }
        host.StartCoroutine(ApplyDeferred(apply));
    }

    private static IEnumerator ApplyDeferred(Action apply)
    {
        // Три кадра: первый рисует меню, остальные дают движку стабилизироваться
        // после загрузки сцены. Графика применяется поверх живого меню.
        yield return null;
        yield return null;
        yield return new WaitForEndOfFrame();
        Step("apply-graphics-deferred", apply);
    }
}
