using System.Collections.Generic;
using UnityEngine;

/// Кэш GUI-стилей для IMGUI.
///
/// `new GUIStyle(GUI.skin.label)` в OnGUI создаёт объект каждый кадр — это
/// заметный мусор в GC на телефоне. Стили неизменяемы по размеру/выравниванию,
/// поэтому создаём один раз и переиспользуем; цвет и текст меняются на месте
/// перед отрисовкой.
public static class GuiStyles
{
    private static readonly Dictionary<int, GUIStyle> _labels = new Dictionary<int, GUIStyle>(32);
    private static readonly Dictionary<int, GUIStyle> _buttons = new Dictionary<int, GUIStyle>(8);

    /// Пиксельный шрифт игры. Press Start 2P шире обычного примерно в 1.6 раза,
    /// поэтому размеры уменьшаем коэффициентом, иначе подписи не влезают.
    private const float PixelScale = 0.72f;

    private static Font _font;

    public static Font PixelFont()
    {
        if (_font == null) _font = Resources.Load<Font>("Fonts/PressStart2P");
        if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return _font;
    }

    private static int Scaled(int size)
    {
        return Mathf.Max(8, Mathf.RoundToInt(size * PixelScale * UiScale()));
    }

    /// Масштаб интерфейса под плотность экрана.
    ///
    /// Все размеры HUD заданы в пикселях кадра 1080p, то есть рассчитаны на
    /// монитор с плотностью около 96 dpi. На телефоне кадр часто тоже 1080p,
    /// но пиксели втрое мельче: те же 18 px — это 1.6 мм текста на ладони.
    /// Поэтому масштаб растёт пропорционально плотности. Делитель 220 подобран
    /// так, чтобы типичный телефон (300–440 dpi) получал 1.4–2.0, а планшет
    /// (около 220 dpi) оставался при 1.0 — там интерфейс и так читается.
    ///
    /// На ПК коэффициент 1: там экран крупный и мышь точнее пальца.
    public static float UiScale()
    {
        if (!Application.isMobilePlatform) return 1f;

        var dpi = Screen.dpi;
        // Часть устройств отдаёт 0 или мусор — тогда считаем экран плотным:
        // кадр выше 1000 px на телефоне почти всегда означает высокую dpi.
        if (dpi < 60f || dpi > 900f) dpi = Screen.height >= 1000 ? 400f : 260f;

        return Mathf.Clamp(dpi / 220f, 1f, 2f);
    }

    private static int Key(int size, TextAnchor anchor, FontStyle style, bool rich)
    {
        return (size & 0x3FF) | ((int)anchor << 10) | ((int)style << 15) | (rich ? 1 << 19 : 0);
    }

    public static GUIStyle Label(int size, TextAnchor anchor,
        FontStyle style = FontStyle.Normal, bool rich = false)
    {
        var key = Key(size, anchor, style, rich);
        GUIStyle s;
        if (_labels.TryGetValue(key, out s) && s != null) return s;

        s = new GUIStyle(GUI.skin.label);
        s.font = PixelFont();
        s.fontSize = Scaled(size);
        s.alignment = anchor;
        s.fontStyle = style;
        s.richText = rich;
        s.wordWrap = false;
        _labels[key] = s;
        return s;
    }

    public static GUIStyle Button(int size, FontStyle style = FontStyle.Bold)
    {
        var key = Key(size, TextAnchor.MiddleCenter, style, false);
        GUIStyle s;
        if (_buttons.TryGetValue(key, out s) && s != null) return s;

        s = new GUIStyle(GUI.skin.button);
        s.font = PixelFont();
        s.fontSize = Scaled(size);
        s.fontStyle = style;
        _buttons[key] = s;
        return s;
    }

    /// Сброс кэша — на случай смены скина (например, после перезагрузки сцены).
    public static void Clear()
    {
        _labels.Clear();
        _buttons.Clear();
        _font = null;
    }
}
