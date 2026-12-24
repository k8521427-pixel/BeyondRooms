using UnityEngine;

/// Процедурные спрайты для UI. Встроенные UI/Skin/*.psd в этой сборке не
/// грузятся («could not be loaded from the resource file»), поэтому рисуем
/// нужные спрайты сами кодом.
///
/// Цвет запекается прямо в спрайт: uGUI-переходы (ColorTint) умножают цвет
/// картинки на белый и не «съедают» его, поэтому заливка на спрайте — самый
/// надёжный способ задать внешний вид.
public static class UISprites
{
    private static Sprite _knob, _check, _arrow, _rounded;
    private static Texture2D _heartFull, _heartEmpty;
    private static Texture2D _octagon, _circle, _ring;

    /// Белый восьмиугольник с мягким краем (альфа-маска).
    ///
    /// Форма из скриншота Hello Neighbor: кнопки и джойстик — не круги, а
    /// октагоны. Считаем через метрику правильного восьмиугольника:
    /// max(|x|, |y|, (|x|+|y|)/√2) ≤ r. Цвет задаётся через GUI.color,
    /// поэтому текстура белая и одна на всё.
    public static Texture2D Octagon()
    {
        if (_octagon != null) return _octagon;

        const int n = 96;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;

        var c = (n - 1) * 0.5f;
        var r = c - 1f;
        var inv = 1f / Mathf.Sqrt(2f);

        for (var y = 0; y < n; y++)
        for (var x = 0; x < n; x++)
        {
            var dx = Mathf.Abs(x - c);
            var dy = Mathf.Abs(y - c);

            // Метрика октагона; 0 — центр, 1 — граница.
            var m = Mathf.Max(dx, Mathf.Max(dy, (dx + dy) * inv)) / r;

            // Мягкий край в пределах ~1.5 пикселя.
            var a = Mathf.Clamp01((1f - m) * r * 1.2f);
            t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }

        t.Apply();
        _octagon = t;
        return _octagon;
    }

    /// Белый круг с мягким краем (мобильные кнопки как на референсе).
    public static Texture2D Circle()
    {
        if (_circle != null) return _circle;
        const int n = 128;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
        var c = (n - 1) * 0.5f; var r = c - 1f;
        for (var y = 0; y < n; y++)
        for (var x = 0; x < n; x++)
        {
            var d = Mathf.Sqrt((x-c)*(x-c) + (y-c)*(y-c)) / r;
            t.SetPixel(x, y, new Color(1f,1f,1f, Mathf.Clamp01((1f-d)*r*1.2f)));
        }
        t.Apply(); _circle = t; return _circle;
    }

    /// Белое кольцо-обводка для джойстика и круглых кнопок.
    public static Texture2D Ring()
    {
        if (_ring != null) return _ring;
        const int n = 160;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear;
        var c = (n - 1) * 0.5f; var r = c - 1f;
        for (var y = 0; y < n; y++)
        for (var x = 0; x < n; x++)
        {
            var d = Mathf.Sqrt((x-c)*(x-c) + (y-c)*(y-c)) / r;
            var a = Mathf.Clamp01((1f-d)*r*1.2f) * Mathf.Clamp01((d-0.90f)*r*0.55f);
            t.SetPixel(x, y, new Color(1f,1f,1f,a));
        }
        t.Apply(); _ring = t; return _ring;
    }

    /// Текстура сердца для HUD (процедурная, без внешних картинок).
    ///
    /// Форма задаётся классической неявной кривой
    /// `(u² + v² − 1)³ − u²·v³ ≤ 0`: она даёт сердце с двумя долями сверху и
    /// остриём снизу. Края сглаживаются 2×2 подвыборками внутри пикселя —
    /// иначе на 30 px контур выглядит рваным.
    ///
    /// filled = true — красное сердце, false — тёмная «пустая» форма.
    public static Texture2D HeartTexture(bool filled)
    {
        if (filled && _heartFull != null) return _heartFull;
        if (!filled && _heartEmpty != null) return _heartEmpty;

        const int n = 64;
        var t = NewTex(n, n);
        var px = new Color[n * n];
        var fill = filled
            ? new Color(0.58f, 0.05f, 0.08f, 1f)      // тёмный бордово-красный
            : new Color(0f, 0f, 0f, 0.55f);

        for (var y = 0; y < n; y++)
        for (var x = 0; x < n; x++)
        {
            var acc = 0f;
            for (var sy = 0; sy < 2; sy++)
            for (var sx = 0; sx < 2; sx++)
            {
                // 2.9 с центром 1.45 — сердце влезает целиком с полями:
                // по кривой оно занимает u ∈ [−1.15, 1.15], v ∈ [−1.0, 1.25].
                var u = ((x + (sx + 0.5f) * 0.5f) / n) * 2.9f - 1.45f;
                var v = ((y + (sy + 0.5f) * 0.5f) / n) * 2.9f - 1.45f;

                var a = u * u + v * v - 1f;
                var f = a * a * a - u * u * v * v * v;
                if (f <= 0f) acc += 1f;
            }

            var c = fill;
            c.a *= acc * 0.25f;
            px[y * n + x] = c;
        }

        t.SetPixels(px);
        t.Apply();

        if (filled) _heartFull = t; else _heartEmpty = t;
        return t;
    }

    /// Сплошной цветной прямоугольник: фон кнопок, панелей, маска.
    /// Не кэшируется — цветов несколько, а текстура 8×8 копеечная.
    public static Sprite Solid(Color c)
    {
        var t = NewTex(8, 8);
        Fill(t, c);
        t.Apply();
        return ToSprite(t);
    }

    /// Белый прямоугольник со скруглёнными углами и 9-slice-рамкой. Цвет
    /// задаётся через Image.color (ColorTint), поэтому спрайт белый. Кнопки
    /// тянут середину, а углы сохраняют радиус — получаются «мягкие» кнопки.
    public static Sprite Rounded()
    {
        if (_rounded != null) return _rounded;
        const int n = 64;
        const float r = 22f;
        var t = NewTex(n, n);
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var dx = Mathf.Max(r - x, x - (n - 1 - r), 0f);
                var dy = Mathf.Max(r - y, y - (n - 1 - r), 0f);
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                var a = Mathf.Clamp01(r - d + 0.5f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        var border = new Vector4(r, r, r, r);
        _rounded = Sprite.Create(t, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect, border);
        return _rounded;
    }

    /// Круглая ручка слайдера.
    public static Sprite Knob(Color c)
    {
        if (_knob != null) return _knob;
        const int n = 48;
        var t = NewTex(n, n);
        var ctr = (n - 1) * 0.5f;
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var d = Mathf.Sqrt((x - ctr) * (x - ctr) + (y - ctr) * (y - ctr));
                var col = c;
                col.a = Mathf.Clamp01(ctr - d) * c.a;   // мягкий край
                t.SetPixel(x, y, col);
            }
        t.Apply();
        _knob = ToSprite(t);
        return _knob;
    }

    /// Галочка для тумблера. Спрайт всегда БЕЛЫЙ, цвет задаёт Image.color:
    /// раньше цвет запекался тёмным (0.1), а в настройках фон чекбокса тоже
    /// тёмный и Image.color светлый — умножение давало тёмную галочку на
    /// тёмном фоне, то есть невидимую. Параметр c оставлен для совместимости.
    public static Sprite Check(Color c)
    {
        if (_check != null) return _check;
        const int n = 32;
        var t = NewTex(n, n);
        Fill(t, new Color(0f, 0f, 0f, 0f));
        DrawLine(t, 5, 16, 13, 7, 3, Color.white);
        DrawLine(t, 13, 7, 26, 25, 3, Color.white);
        t.Apply();
        _check = ToSprite(t);
        return _check;
    }

    /// Треугольник-стрелка для выпадающего списка (вершиной вниз).
    public static Sprite Arrow(Color c)
    {
        if (_arrow != null) return _arrow;
        const int n = 24;
        var t = NewTex(n, n);
        Fill(t, new Color(0f, 0f, 0f, 0f));
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var half = (n * 0.5f) * (y / (float)(n - 1));
                if (Mathf.Abs(x - n * 0.5f) <= half) t.SetPixel(x, y, c);
            }
        t.Apply();
        _arrow = ToSprite(t);
        return _arrow;
    }

    // --- Вспомогательное ---------------------------------------------------

    private static Texture2D NewTex(int w, int h)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;
        return t;
    }

    private static void Fill(Texture2D t, Color c)
    {
        var px = new Color[t.width * t.height];
        for (var i = 0; i < px.Length; i++) px[i] = c;
        t.SetPixels(px);
    }

    /// Толстая линия (для галочки).
    private static void DrawLine(Texture2D t, int x0, int y0, int x1, int y1, int r, Color c)
    {
        var steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) + 1;
        for (var i = 0; i < steps; i++)
        {
            var f = i / (float)(steps - 1);
            var cx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, f));
            var cy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, f));
            for (var dy = -r; dy <= r; dy++)
                for (var dx = -r; dx <= r; dx++)
                {
                    var x = cx + dx;
                    var y = cy + dy;
                    if (x < 0 || y < 0 || x >= t.width || y >= t.height) continue;
                    if (dx * dx + dy * dy <= r * r) t.SetPixel(x, y, c);
                }
        }
    }

    private static Sprite ToSprite(Texture2D t)
    {
        return Sprite.Create(t, new Rect(0f, 0f, t.width, t.height),
            new Vector2(0.5f, 0.5f), 100f);
    }
}
