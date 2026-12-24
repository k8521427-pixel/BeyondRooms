using System.Collections.Generic;
using UnityEngine;

/// Фабрика стандартных примитивов. Ничего, кроме Cube из GameObject.CreatePrimitive,
/// здесь нет — ни одного внешнего ассета.
public static class Greybox
{
    private static Material _base;

    /// Базовый материал из Resources/GB_Lit. Так шейдер Standard гарантированно
    /// попадает в сборку: если бы мы звали Shader.Find напрямую, в билде он мог
    /// бы оказаться вырезан (null) и создание материала упало бы с исключением.
    private static Material Base()
    {
        if (_base == null) _base = Resources.Load<Material>("GB_Lit");
        return _base;
    }

    /// Базовый шейдер (Standard из GB_Lit). Открыт для Props: лужи, пятна и
    /// мусор делают свои материалы с блеском/прозрачностью.
    private static Shader _surface;

    /// Шейдер поверхностей игры.
    ///
    /// Приоритет:
    ///   1. `BeautySurface` — гладкий свет, мягкий блик, подсветка краёв.
    ///      Это основной шейдер: PS2-вид (ступени, дизеринг) оказался слишком
    ///      «ретро», нужен аккуратный современный вид.
    ///   2. `PS2Surface` — запасной, если Beauty почему-то не собрался.
    ///   3. Standard из `GB_Lit` — последний резерв.
    ///
    /// Материалы лежат в Resources: шейдер, на который не ссылается ни один
    /// материал, в сборку не попадает, и ошибки GLES3 всплыли бы только
    /// на телефоне.
    public static Shader StdShader()
    {
        if (_surface != null) return _surface;

        var beauty = Resources.Load<Material>("BeautySurface");
        if (beauty != null) _surface = beauty.shader;

        if (_surface == null)
        {
            var ps2 = Resources.Load<Material>("PS2Surface");
            if (ps2 != null) _surface = ps2.shader;
        }

        if (_surface == null) _surface = Shader.Find("Backrooms/BeautySurface");
        if (_surface == null) _surface = Shader.Find("Backrooms/PS2Surface");

        if (_surface == null)
        {
            var b = Base();
            _surface = b != null ? b.shader : Shader.Find("Standard");
        }
        return _surface;
    }

    /// Значения PS2-шейдера по умолчанию: ступенчатый свет, плоские нормали,
    /// лёгкий дизеринг. Без них материал получает значения свойств шейдера,
    /// а не материала из Resources.
    private static void Ps2Defaults(Material m)
    {
        if (m == null) return;
        if (m.HasProperty("_ColorSteps")) m.SetFloat("_ColorSteps", 8f);
        if (m.HasProperty("_FlatNormals")) m.SetFloat("_FlatNormals", 1f);
        if (m.HasProperty("_VertexColorOn")) m.SetFloat("_VertexColorOn", 0f);
        // Дизеринг только чтобы разбить ступени света. 0.5 на плоской стене
        // давал ровную точечную сетку на каждой поверхности — картинка
        // выглядела однотипной «обоями».
        if (m.HasProperty("_DitherStrength")) m.SetFloat("_DitherStrength", 0.15f);
        if (m.HasProperty("_DitherScale")) m.SetFloat("_DitherScale", 1f);
        if (m.HasProperty("_Specular")) m.SetFloat("_Specular", 0.05f);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f);
    }

    /// Кэш материалов: комнат несколько (4 пары), а текстуры одни и те же.
    /// Без кэша мы создавали бы десятки одинаковых материалов и теряли батчинг.
    private static readonly Dictionary<string, Material> _cache = new Dictionary<string, Material>();
    private static readonly Dictionary<Texture2D, Texture2D> _smoothCache = new Dictionary<Texture2D, Texture2D>();

    /// Материал нужного цвета. Кэшируется по цвету и помечается как
    /// инстансируемый: без этого каждый вызов создавал новый материал, и
    /// объекты (коробки, столы, колонны) не батчировались.
    public static Material Mat(Color c)
    {
        var key = "C|" + c.r.ToString("F3") + "_" + c.g.ToString("F3") + "_"
                  + c.b.ToString("F3") + "_" + c.a.ToString("F3");
        Material cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        var m = new Material(StdShader());
        Ps2Defaults(m);
        m.color = c;
        m.enableInstancing = true;
        _cache[key] = m;
        return m;
    }

    /// PBR-материал из набора текстур в Resources/Textures: <set>_color,
    /// <set>_normal, <set>_rough. Из шероховатости в рантайме делается карта
    /// гладкости (шейдер Standard ждёт гладкость в альфе metallic-gloss).
    public static Material Textured(string set, float tiling, Color? tint = null, float metallic = 0f)
    {
        var key = set + "|" + tiling.ToString("F2") + "|" + (tint.HasValue ? tint.Value.ToString() : "w");
        Material cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        var m = new Material(StdShader());
        Ps2Defaults(m);
        m.color = tint ?? Color.white;

        var albedo = Resources.Load<Texture2D>("Textures/" + set + "_color");
        if (albedo != null)
        {
            Smooth(albedo);
            m.SetTexture("_MainTex", albedo);
            m.SetTextureScale("_MainTex", new Vector2(tiling, tiling));
        }

        var normal = Resources.Load<Texture2D>("Textures/" + set + "_normal");
        if (normal != null)
        {
            Smooth(normal);
            m.SetTexture("_BumpMap", normal);
            m.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }

        var rough = Resources.Load<Texture2D>("Textures/" + set + "_rough");
        var smooth = InvertRoughness(rough);
        if (smooth != null)
        {
            m.SetTexture("_MetallicGlossMap", smooth);
            m.SetTextureScale("_MetallicGlossMap", new Vector2(tiling, tiling));
            m.EnableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Metallic", metallic);
            // Гладкость берём из альфы карты металличности (режим Standard).
            m.SetFloat("_SmoothnessTextureChannel", 0f);
        }
        else
        {
            m.SetFloat("_Glossiness", 0.35f);
            m.SetFloat("_Metallic", metallic);
        }

        // GPU-инстансинг: сотни однотипных объектов (коробки, колонны, плитки
        // пола) рисуются пачкой, а не по одному вызову на объект.
        m.enableInstancing = true;
        _cache[key] = m;
        return m;
    }

    /// Матовый вариант Textured: только цветовая карта (и нормаль), без карты
    /// металличности/гладкости. Нужен там, где блик мешает: жёлтые обои
    /// бэкрумса с картой гладкости бликовали и читались как «золото».
    public static Material TexturedMatte(string set, float tiling, Color? tint = null)
    {
        return TexturedMatteScaled(set, new Vector2(tiling, tiling), tint);
    }

    /// Матовый материал с разным повторением по осям: нужно обоям, где
    /// повтор считается от размера стены в метрах, иначе узор тянется.
    public static Material TexturedMatteScaled(string set, Vector2 scale, Color? tint = null)
    {
        var key = "MS|" + set + "|" + scale.x.ToString("F3") + "x" + scale.y.ToString("F3")
                  + "|" + (tint.HasValue ? tint.Value.ToString() : "w");
        Material cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        var m = new Material(StdShader());
        Ps2Defaults(m);
        m.color = tint ?? Color.white;

        var albedo = Resources.Load<Texture2D>("Textures/" + set + "_color");
        if (albedo != null)
        {
            Smooth(albedo);
            m.SetTexture("_MainTex", albedo);
            m.SetTextureScale("_MainTex", scale);
        }

        var normal = Resources.Load<Texture2D>("Textures/" + set + "_normal");
        if (normal != null)
        {
            Smooth(normal);
            m.SetTexture("_BumpMap", normal);
            m.SetTextureScale("_BumpMap", scale);
            m.SetFloat("_BumpScale", 0.7f);
            m.EnableKeyword("_NORMALMAP");
        }

        // Полностью матовая поверхность: карты металличности нет, блик сведён
        // к нулю — остаётся только текстура.
        m.SetFloat("_Glossiness", 0.0f);
        m.SetFloat("_Metallic", 0.0f);

        m.enableInstancing = true;
        _cache[key] = m;
        return m;
    }

    /// Снимает точечную фильтрацию с текстуры. Уже импортированные текстуры
    /// сохраняют в .meta старый FilterMode.Point (импортёр меняет только новые),
    /// поэтому приводим фильтр к билинейному прямо в рантайме. Иначе близкие
    /// поверхности остаются крупно-пиксельными.
    public static void Smooth(Texture2D t)
    {
        if (t == null) return;
        if (t.filterMode == FilterMode.Point) t.filterMode = FilterMode.Bilinear;
        if (t.anisoLevel < 4) t.anisoLevel = 8;
    }

    /// Матовый вариант произвольного материала: те же цвет и карты (альбедо и
    /// нормаль), но без карты металличности/гладкости. Нужен для комнат,
    /// запечённых в сцене со старым «золочёным» материалом: пересобирать сцену
    /// ради этого не хочется, поэтому материал заменяем в рантайме.
    public static Material MatteFrom(Material src)
    {
        if (src == null) return null;

        var main = src.HasProperty("_MainTex") ? src.GetTexture("_MainTex") as Texture2D : null;
        var bump = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") as Texture2D : null;
        var col = src.HasProperty("_Color") ? src.color : Color.white;
        var ns = src.HasProperty("_BumpScale") ? src.GetFloat("_BumpScale") : 0.7f;

        var key = "MF|" + (main != null ? main.name : "0") + "|" +
            (bump != null ? bump.name : "0") + "|" + col.ToString();
        Material cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        var m = new Material(StdShader());
        Ps2Defaults(m);
        m.color = col;
        if (main != null) m.SetTexture("_MainTex", main);
        if (bump != null)
        {
            m.SetTexture("_BumpMap", bump);
            m.SetFloat("_BumpScale", ns);
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Metallic", 0f);
        m.SetFloat("_Glossiness", 0f);
        m.enableInstancing = true;
        _cache[key] = m;
        return m;
    }

    /// Материал с однородной заливкой и только картой нормалей из набора.
    /// Нужен для по-настоящему белых стен: умножением цвета поверх серой
    /// текстуры белого не получить, поэтому берём альбедо = цвет, а рельеф —
    /// из normal-карты.
    public static Material TexturedNormalOnly(string set, float tiling, Color tint)
    {
        var key = "N|" + set + "|" + tiling.ToString("F2") + "|" + tint.ToString();
        Material cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        var m = new Material(StdShader());
        Ps2Defaults(m);
        m.color = tint;

        var normal = Resources.Load<Texture2D>("Textures/" + set + "_normal");
        if (normal != null)
        {
            Smooth(normal);
            m.SetTexture("_BumpMap", normal);
            m.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
            m.SetFloat("_BumpScale", 0.7f);
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Glossiness", 0.22f);
        m.SetFloat("_Metallic", 0f);

        // GPU-инстансинг: сотни однотипных объектов (коробки, колонны, плитки
        // пола) рисуются пачкой, а не по одному вызову на объект.
        m.enableInstancing = true;
        _cache[key] = m;
        return m;
    }

    /// Шероховатость (R) -> гладкость (1 - R) в альфе. RGB = 0 (не металл).
    private static Texture2D InvertRoughness(Texture2D rough)
    {
        if (rough == null) return null;
        Texture2D cached;
        if (_smoothCache.TryGetValue(rough, out cached) && cached != null) return cached;
        // Если текстура нечитаемая — не падаем, просто отдаём null (скалярный fallback).
        Texture2D src = rough;
        try
        {
            if (!rough.isReadable)
            {
                // Перерисовываем в промежуточный RenderTexture и читаем обратно.
                var rt = RenderTexture.GetTemporary(rough.width, rough.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(rough, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                src = new Texture2D(rough.width, rough.height, TextureFormat.RGBA32, true, true);
                src.ReadPixels(new Rect(0, 0, rough.width, rough.height), 0, 0);
                src.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
        catch { return null; }

        var px = src.GetPixels32();
        var outPx = new Color32[px.Length];
        for (var i = 0; i < px.Length; i++)
        {
            var smoothness = (byte)(255 - px[i].r);
            outPx[i] = new Color32(0, 0, 0, smoothness);
        }
        var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true, true);
        tex.SetPixels32(outPx);
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 4;
        tex.Apply(true);
        _smoothCache[rough] = tex;
        return tex;
    }

    /// Светящийся (emissive) материал. Панель-лампа должна «гореть», а не просто
    /// быть светлым куском: это даёт контраст и читаемость источника.
    public static Material Emissive(Color c, float intensity)
    {
        // Кэш по цвету и интенсивности — как Mat/Textured: одинаковые панели
        // делят один материал и батчатся, а не плодят материал на объект.
        // ВНИМАНИЕ: материал общий на всех с тем же ключом, мутировать его
        // после получения нельзя (изменится у всех панелей сразу).
        var key = "E|" + c.r.ToString("F3") + "_" + c.g.ToString("F3") + "_"
                  + c.b.ToString("F3") + "_" + c.a.ToString("F3")
                  + "|" + intensity.ToString("F3");

        Material cached;
        if (_cache.TryGetValue(key, out cached) && cached != null) return cached;

        var m = new Material(StdShader());
        Ps2Defaults(m);
        m.color = c;
        if (m.HasProperty("_Specular")) m.SetFloat("_Specular", 0f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c * intensity);
        m.enableInstancing = true;

        _cache[key] = m;
        return m;
    }

    /// Пересчитывает UV куба по box-mapping, чтобы текстура имела одинаковый
    /// физический масштаб на всех гранях. У CreatePrimitive UV всегда 0..1 на
    /// грань, из-за чего рисунок растягивается на всю стену/пол.
    /// metersPerTile — сколько метров укладывается в один повтор текстуры.
    /// Кэш мешей box-mapping: ключ — масштаб куба и размер плитки.
    ///
    /// Раньше на КАЖДЫЙ куб создавался свой меш (Instantiate + RecalculateTangents).
    /// При 2748 рендерерах это тысячи одинаковых мешей: одинаковые габариты дают
    /// одинаковые UV, и держать их порознь незачем. Тангенсы считаются один раз
    /// на размер вместо одного раза на объект — это заметная экономия времени
    /// загрузки и памяти.
    private static readonly Dictionary<string, Mesh> _uvMeshCache = new Dictionary<string, Mesh>();

    public static GameObject ApplyBoxUV(GameObject go, float metersPerTile)
    {
        var mf = go.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return go;

        var src = mf.sharedMesh;
        var verts = src.vertices;
        var norms = src.normals;
        var s = go.transform.localScale;

        var key = metersPerTile.ToString("F3") + "|" + s.x.ToString("F2") + "|"
                  + s.y.ToString("F2") + "|" + s.z.ToString("F2");

        Mesh cached;
        if (_uvMeshCache.TryGetValue(key, out cached) && cached != null)
        {
            mf.sharedMesh = cached;
            return go;
        }

        var inv = 1f / Mathf.Max(0.0001f, metersPerTile);

        var uv = new Vector2[verts.Length];
        for (var i = 0; i < verts.Length; i++)
        {
            var n = norms[i];
            // Проецируем на доминирующую ось нормали, переводя локальные
            // координаты куба в метры через его масштаб.
            Vector2 p;
            if (Mathf.Abs(n.x) > Mathf.Abs(n.y) && Mathf.Abs(n.x) > Mathf.Abs(n.z))
                p = new Vector2(verts[i].z * s.z, verts[i].y * s.y);
            else if (Mathf.Abs(n.y) >= Mathf.Abs(n.z))
                p = new Vector2(verts[i].x * s.x, verts[i].z * s.z);
            else
                p = new Vector2(verts[i].x * s.x, verts[i].y * s.y);
            uv[i] = p * inv;
        }

        // Меш берём из кэша по габаритам: одинаковые кубы дают одинаковые UV.
        // Меш общий на все такие объекты — менять его после нельзя, поэтому
        // и клонируем его один раз на размер, а не на каждый объект.
        var mesh = Object.Instantiate(src);
        mesh.name = "BoxUV_" + key;
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uv;
        mesh.uv2 = uv;
        mesh.RecalculateTangents();
        _uvMeshCache[key] = mesh;
        mf.sharedMesh = mesh;
        return go;
    }

    /// Создаёт окрашенный куб (legacy-обёртка над GameObject.CreatePrimitive).
    public static GameObject Box(Transform parent, string name, Vector3 center, Vector3 size, Color c, bool collider = true)
    {
        return BoxMat(parent, name, center, size, Mat(c), collider);
    }

    /// Куб с готовым материалом (созданный вручную — например, текстурированный).
    public static GameObject BoxMat(Transform parent, string name, Vector3 center, Vector3 size, Material m, bool collider = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        // Именно localPosition: объекты собираются из примитивов внутри
        // родителя, который уже несёт смещение по миру. С мировой позицией
        // все части мебели схлопывались в начало координат комнаты — та самая
        // «куча в центре».
        go.transform.localPosition = center;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) r.sharedMaterial = m;
        if (!collider)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
        }
        return go;
    }

    /// Куб чисто визуальный: без коллайдера, физику не трогает.
    public static GameObject Decal(Transform parent, string name, Vector3 center, Vector3 size, Color c)
    {
        return Box(parent, name, center, size, c, false);
    }

    /// Светящаяся панель (коллайдера нет).
    public static GameObject Glow(Transform parent, string name, Vector3 center, Vector3 size, Color c, float intensity)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null)
        {
            r.sharedMaterial = Emissive(c, intensity);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
        return go;
    }

    /// Точечная лампа. shadows — включать тени (на мобилке дорого, по умолчанию
    /// выключены). flicker > 0 добавляет мерцание (шум Перлина).
    /// warm — сдвиг цвета при мерцании: в бэкрумсе лампы мигают жёлтым,
    /// в обычном мире свет должен оставаться белым (warm = 0).
    public static Light PointLight(Transform parent, string name, Vector3 pos, Color color,
        float intensity, float range, bool shadows = false, float flicker = 0f, float warm = 0.12f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        if (shadows)
        {
            // Мобильный компромисс: тени есть, но разрешение низкое, а bias
            // подобран так, чтобы у мелкого блока (0.9 м) не было «акне» и
            // отслоения тени. Полное разрешение на телефоне не тянет.
            l.shadowStrength = 0.9f;
            l.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Low;
            l.shadowBias = 0.05f;
            l.shadowNormalBias = 0.35f;
        }
        if (flicker > 0f)
        {
            var f = go.AddComponent<FlickerLight>();
            f.Amount = flicker;
            f.WarmShift = warm;
        }
        return l;
    }
}
