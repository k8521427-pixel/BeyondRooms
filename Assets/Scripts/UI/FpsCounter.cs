using UnityEngine;
using UnityEngine.UI;

/// Счётчик кадров в секунду: подпись в левом верхнем углу экрана.
/// Видимость переключается настройкой «Показывать FPS» и сохраняется в
/// PlayerPrefs. Считает по реальному времени (unscaled), поэтому пауза и
/// свёрнутое окно не искажают число.
public class FpsCounter : MonoBehaviour
{
    /// Текущий экземпляр (создаётся вместе с UI паузы).
    public static FpsCounter I;

    /// Ключ PlayerPrefs: 1 — показывать, 0 — скрывать.
    public const string PrefKey = "ShowFps";

    private Text _label;
    private float _smooth;
    private bool _visible;
    private bool _menuHidden;   // скрыт, пока открыт любой экран меню

    /// Строит счётчик внутри уже готового Canvas.
    public static FpsCounter Create(Transform canvasParent, Font font)
    {
        var go = new GameObject("FpsCounter", typeof(RectTransform));
        go.transform.SetParent(canvasParent, false);
        var rt = go.GetComponent<RectTransform>();
        // Правый верхний угол: в левом верхнем HUD рисует подсказки, и счётчик
        // наезжал на них.
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-20f, -16f);
        rt.sizeDelta = new Vector2(340f, 46f);

        var textGo = new GameObject("Label", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(1f, 1f);
        trt.anchoredPosition = Vector2.zero;
        trt.sizeDelta = new Vector2(340f, 46f);

        var t = textGo.AddComponent<Text>();
        t.font = font;
        t.fontSize = 18;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.UpperRight;
        t.color = new Color(0.85f, 1f, 0.7f, 1f);
        // Не перехватываем клики: иначе счётчик мешал бы играть.
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var outline = textGo.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1.6f, -1.6f);

        var c = go.AddComponent<FpsCounter>();
        c._label = t;
        // Читаем настройку, не трогая сохранение при первом запуске.
        c._visible = PlayerPrefs.GetInt(PrefKey, 0) != 0;
        c.Apply();
        I = c;
        return c;
    }

    /// Показывать ли счётчик. Записывается в PlayerPrefs.
    public bool Visible
    {
        get { return _visible; }
        set
        {
            _visible = value;
            Apply();
            PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    private void Apply()
    {
        if (_label != null) _label.gameObject.SetActive(_visible && !_menuHidden);
    }

    /// Скрыть счётчик, пока открыт экран меню (титульник/пауза/настройки).
    /// В игре счётчик снова виден, если включён настройкой.
    public void SetMenuHidden(bool hidden)
    {
        _menuHidden = hidden;
        Apply();
    }

    private void Update()
    {
        if (!_visible || _menuHidden || _label == null) return;

        var dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        var instant = 1f / dt;

        // Скользящее среднее: сырое число слишком дёргается и нечитаемо.
        _smooth = _smooth <= 0f ? instant : Mathf.Lerp(_smooth, instant, 0.1f);
        _label.text = string.Format("FPS: {0:0}", _smooth);
    }
}
