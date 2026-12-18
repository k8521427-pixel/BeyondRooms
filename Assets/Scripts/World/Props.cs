using UnityEngine;

/// Набор процедурных объектов для комнат: колонны, коробки, офисная мебель,
/// трубы, решётки, лужи, пятна, указатели выхода, мусор.
///
/// Всё строится кодом из примитивов — в проекте нет внешних моделей, кроме
/// тумбы, и это осознанно: любой объект можно поправить прямо в скрипте, а
/// сборка не зависит от сторонних .fbx. Blender для этого не нужен.
///
/// Объекты статичные (кроме тумб-блоков), поэтому годятся для статической
/// батчировки — см. RoomDeco.
public static class Props
{
    // --- Материалы (кэшируются в Greybox, здесь только удобные обёртки) ------

    /// Кэш материалов. Раньше на каждый объект создавался свой материал — при
    /// сотнях коробок это сотни материалов и полное отсутствие батчировки.
    /// Теперь материал один на оттенок, и он помечен как инстансируемый.
    private static readonly System.Collections.Generic.Dictionary<string, Material> _cache =
        new System.Collections.Generic.Dictionary<string, Material>();

    private static Material Surface(Color c, float gloss, float metallic)
    {
        var key = c.r.ToString("F2") + c.g.ToString("F2") + c.b.ToString("F2")
                  + gloss.ToString("F2") + metallic.ToString("F2");
        Material m;
        if (_cache.TryGetValue(key, out m) && m != null) return m;

        m = new Material(Greybox.StdShader());
        m.color = c;
        m.SetFloat("_Glossiness", gloss);
        m.SetFloat("_Metallic", metallic);
        m.enableInstancing = true;
        _cache[key] = m;
        return m;
    }

    private static Material Card(Color c) { return Greybox.Mat(c); }

    /// Мягкое пятно с альфой вместо непрозрачной плашки.
    ///
    /// Непрозрачный тёмный бокс читается как чёрный прямоугольник: у него
    /// нет ни градиента, ни размытого края. Настоящее пятно — это
    /// полупрозрачная текстура с затуханием к краям.
    private static Material Blob(Color c, float alpha, float gloss)
    {
        var key = "blob:" + c.r.ToString("F2") + c.g.ToString("F2") + c.b.ToString("F2")
                  + alpha.ToString("F2") + gloss.ToString("F2");
        Material m;
        if (_cache.TryGetValue(key, out m) && m != null) return m;

        m = new Material(Greybox.StdShader());
        m.color = new Color(c.r, c.g, c.b, alpha);
        m.mainTexture = BlobTexture();
        m.SetFloat("_Glossiness", gloss);
        m.SetFloat("_Metallic", 0f);

        // Стандартный шейдер по умолчанию непрозрачный: без этих строк альфа
        // из текстуры игнорируется и пятно снова становится чёрным прямоугольником.
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_Mode", 3f);          // Transparent: на этом же признаке
                                            // BakeStatic решает, что объект не
                                            // надо сливать в общий меш.
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.enableInstancing = true;

        _cache[key] = m;
        return m;
    }

    /// Процедурная текстура пятна: мягкий круг с неровным краем и лёгкой
    /// «грязной» неоднородностью, чтобы не выглядел отпечатком штампа.
    private static Texture2D BlobTexture()
    {
        if (_blobTex != null) return _blobTex;

        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.HideAndDontSave;

        var px = new Color32[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = (x + 0.5f) / size * 2f - 1f;
            var dy = (y + 0.5f) / size * 2f - 1f;
            var d = Mathf.Sqrt(dx * dx + dy * dy);

            // Неровный край: небольшая неточность формы по углу.
            var a0 = Mathf.Atan2(dy, dx);
            d *= 0.85f + 0.15f * Mathf.Sin(a0 * 3f + 1.7f) + 0.08f * Mathf.Sin(a0 * 7f);

            var a = Mathf.Clamp01(1f - d);
            a = a * a;                                   // быстрое затухание к краю
            a *= 0.75f + 0.25f * Frac(dx * 12.9898f + dy * 78.233f); // неоднородность
            px[y * size + x] = new Color(1f, 1f, 1f, a);
        }

        tex.SetPixels32(px);
        tex.Apply();
        _blobTex = tex;
        return tex;
    }

    private static Texture2D _blobTex;

    /// Коробка из гофрокартона: тёплый бежевый верх, тёмные стенки.
    private static void Crate(Transform parent, Vector3 pos, float size, float yaw)
    {
        var root = new GameObject("Crate").transform;
        root.SetParent(parent, false);
        root.position = pos;
        root.rotation = Quaternion.Euler(0f, yaw, 0f);

        var h = size * 1.05f;
        var body = Greybox.Box(root, "Box", Vector3.zero, new Vector3(size, h, size),
            new Color(0.52f, 0.40f, 0.27f));
        EdgeDarken(body);

        // Скотч по верху — сразу читается как картонная коробка.
        var tape = Greybox.Box(root, "Tape",
            new Vector3(0f, h * 0.5f + 0.008f, 0f),
            new Vector3(size * 0.22f, 0.016f, size * 1.02f),
            new Color(0.72f, 0.68f, 0.55f), false);
        EdgeDarken(tape);
    }

    /// Внутренняя перегородка: глухая стена, делящая зал на комнаты. Материал
    /// задаётся снаружи (например, обои бэкрумса). Есть коллайдер — сквозь неё
    /// пройти нельзя.
    public static void InteriorWall(Transform parent, Vector3 pos, float length, float height,
        float thickness, bool alongZ, Material mat, bool backrooms = false)
    {
        var root = new GameObject("InteriorWall").transform;
        root.SetParent(parent, false);
        root.position = pos;
        var size = alongZ
            ? new Vector3(thickness, height, length)
            : new Vector3(length, height, thickness);
        // Материал НЕ трогаем: EdgeDarken подменял его на плоскую заливку без
        // текстуры, и перегородки лабиринта выглядели «без материала».
        var body = Greybox.BoxMat(root, "Wall", new Vector3(0f, height * 0.5f, 0f), size,
            mat != null ? mat : Greybox.Mat(new Color(0.55f, 0.53f, 0.50f)));
        // Развёртка в метрах — как у стен комнаты (1.6 м на повтор). Без этого
        // текстура растягивалась на всю длину перегородки.
        Greybox.ApplyBoxUV(body, 1.6f);

        // Плинтус по обеим сторонам перегородки — иначе низ стены «висит».
        var bh = backrooms ? 0.10f : 0.13f;
        var bw = backrooms ? 0.045f : 0.028f;
        var bx = alongZ ? thickness * 0.5f + bw * 0.5f - 0.008f
                        : 0f;
        var bz = alongZ ? 0f
                        : thickness * 0.5f + bw * 0.5f - 0.008f;
        var bsize = alongZ
            ? new Vector3(bw, bh, length)
            : new Vector3(length, bh, bw);
        var bcol = backrooms ? new Color(0.70f, 0.60f, 0.23f) : new Color(0.36f, 0.35f, 0.33f);
        Greybox.BoxMat(root, "SkirtA", new Vector3(bx, bh * 0.5f, bz), bsize, Greybox.Mat(bcol));
        Greybox.BoxMat(root, "SkirtB", new Vector3(-bx, bh * 0.5f, -bz), bsize, Greybox.Mat(bcol));
    }

    /// Квадратная колонна с базой и капителью. В огромных залах задаёт
    /// масштаб и даёт свету контактные тени у пола.
    ///
    /// Если передан материал (стены комнаты), колонна красится им, а не
    /// плоским цветом: в бэкрумсе — жёлтые обои, в реальной комнате —
    /// штукатурка. EdgeDarken в этом случае НЕ применяем: он заменяет
    /// материал на однотонный и стёр бы текстуру.
    private static void Pillar(Transform parent, Vector3 pos, float height, float side, Material mat = null)
    {
        var root = new GameObject("Pillar").transform;
        root.SetParent(parent, false);
        root.position = pos;

        var body = new Color(0.42f, 0.40f, 0.36f);

        if (mat != null)
        {
            // Тело, капитель и база — тем же материалом, что стены.
            // UV пересчитываем в метры, иначе текстура растянута по граням.
            var shaft = Greybox.BoxMat(root, "Shaft",
                new Vector3(0f, height * 0.5f, 0f), new Vector3(side, height, side), mat);
            Greybox.ApplyBoxUV(shaft, 1.6f);

            var capSizeT = new Vector3(side * 1.25f, side * 0.22f, side * 1.25f);
            var capT = Greybox.BoxMat(root, "Cap",
                new Vector3(0f, height + side * 0.1f, 0f), capSizeT, mat);
            Greybox.ApplyBoxUV(capT, 1.6f);

            var baseT = Greybox.BoxMat(root, "Base",
                new Vector3(0f, side * 0.11f, 0f), capSizeT, mat);
            Greybox.ApplyBoxUV(baseT, 1.6f);
            return;
        }

        var mid = Greybox.Box(root, "Shaft",
            new Vector3(0f, height * 0.5f, 0f), new Vector3(side, height, side), body);
        EdgeDarken(mid);

        var capSize = new Vector3(side * 1.25f, side * 0.22f, side * 1.25f);
        var cap = Greybox.Box(root, "Cap", new Vector3(0f, height + side * 0.1f, 0f), capSize, body);
        EdgeDarken(cap);

        var bs = Greybox.Box(root, "Base", new Vector3(0f, side * 0.11f, 0f), capSize, body);
        EdgeDarken(bs);
    }

    /// Офисный стол: столешница, ножки, тумба-ящик.
    private static void Desk(Transform parent, Vector3 pos, float yaw)
    {
        var root = new GameObject("Desk").transform;
        root.SetParent(parent, false);
        root.position = pos;
        root.rotation = Quaternion.Euler(0f, yaw, 0f);

        var w = 1.7f;
        var d = 0.85f;
        var topY = 0.75f;
        var top = new Color(0.46f, 0.36f, 0.24f);
        var metal = new Color(0.30f, 0.30f, 0.32f);

        var sheet = Greybox.Box(root, "Top", new Vector3(0f, topY, 0f), new Vector3(w, 0.06f, d), top);
        EdgeDarken(sheet);

        // Ножки по углам.
        var lx = w * 0.5f - 0.08f;
        var lz = d * 0.5f - 0.08f;
        var legs = new[]
        {
            new Vector3(-lx, 0f, -lz), new Vector3(lx, 0f, -lz),
            new Vector3(-lx, 0f, lz), new Vector3(lx, 0f, lz)
        };
        for (var i = 0; i < legs.Length; i++)
            Greybox.Box(root, "Leg" + i, legs[i] + new Vector3(0f, topY * 0.5f, 0f),
                new Vector3(0.06f, topY, 0.06f), metal);

        // Тумба с ящиками с одной стороны.
        Greybox.Box(root, "Drawers", new Vector3(w * 0.5f - 0.28f, 0.34f, 0f),
            new Vector3(0.42f, 0.62f, d * 0.82f), new Color(0.38f, 0.30f, 0.21f));
        var handle = Greybox.Box(root, "Handle", new Vector3(w * 0.5f - 0.28f, 0.5f, d * 0.42f),
            new Vector3(0.24f, 0.03f, 0.03f), metal, false);
        EdgeDarken(handle);
    }

    /// Офисный стул: сиденье, спинка, ножки.
    private static void Chair(Transform parent, Vector3 pos, float yaw)
    {
        var root = new GameObject("Chair").transform;
        root.SetParent(parent, false);
        root.position = pos;
        root.rotation = Quaternion.Euler(0f, yaw, 0f);

        var fabric = new Color(0.26f, 0.27f, 0.30f);
        var metal = new Color(0.30f, 0.30f, 0.32f);
        var seatY = 0.46f;

        var seat = Greybox.Box(root, "Seat", new Vector3(0f, seatY, 0f),
            new Vector3(0.46f, 0.07f, 0.46f), fabric);
        EdgeDarken(seat);

        Greybox.Box(root, "Back", new Vector3(0f, seatY + 0.30f, -0.20f),
            new Vector3(0.44f, 0.52f, 0.06f), fabric);

        var lx = 0.18f;
        var lz = 0.18f;
        var legs = new[]
        {
            new Vector3(-lx, 0f, -lz), new Vector3(lx, 0f, -lz),
            new Vector3(-lx, 0f, lz), new Vector3(lx, 0f, lz)
        };
        for (var i = 0; i < legs.Length; i++)
            Greybox.Box(root, "Leg" + i, legs[i] + new Vector3(0f, seatY * 0.5f, 0f),
                new Vector3(0.04f, seatY, 0.04f), metal);
    }

    /// Стеллаж у стены: боковины и полки.
    private static void Shelf(Transform parent, Vector3 pos, float yaw, float width, float height)
    {
        var root = new GameObject("Shelf").transform;
        root.SetParent(parent, false);
        root.position = pos;
        root.rotation = Quaternion.Euler(0f, yaw, 0f);

        var wood = new Color(0.40f, 0.31f, 0.21f);
        var depth = 0.42f;

        Greybox.Box(root, "SideL", new Vector3(-width * 0.5f, height * 0.5f, 0f),
            new Vector3(0.05f, height, depth), wood);
        Greybox.Box(root, "SideR", new Vector3(width * 0.5f, height * 0.5f, 0f),
            new Vector3(0.05f, height, depth), wood);

        var boards = 4;
        for (var i = 0; i < boards; i++)
        {
            var y = height * (i / (float)(boards - 1));
            Greybox.Box(root, "Board" + i, new Vector3(0f, y, 0f),
                new Vector3(width, 0.04f, depth), wood);
        }
    }

    /// Труба под потолком вдоль оси Z с креплениями.
    private static void Pipe(Transform parent, float x, float y, float zFrom, float zTo, float radius)
    {
        var root = new GameObject("Pipe").transform;
        root.SetParent(parent, false);

        var len = Mathf.Abs(zTo - zFrom);
        var mid = (zFrom + zTo) * 0.5f;

        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "PipeBody";
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(x, y, mid);
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // цилиндр вдоль Z
        go.transform.localScale = new Vector3(radius * 2f, len * 0.5f, radius * 2f);
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
        var r = go.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = Card(new Color(0.34f, 0.30f, 0.26f));

        // Крепления.
        var brackets = Mathf.Max(2, Mathf.FloorToInt(len / 4f) + 1);
        for (var i = 0; i < brackets; i++)
        {
            var z = Mathf.Lerp(zFrom, zTo, i / (float)(brackets - 1));
            var b = Greybox.Box(root, "Bracket" + i, new Vector3(x, y + radius + 0.03f, z),
                new Vector3(radius * 2.4f, 0.06f, 0.05f), new Color(0.28f, 0.26f, 0.24f), false);
            EdgeDarken(b);
        }
    }

    /// Вентиляционная решётка на стене. facing — нормаль стены (в какую сторону).
    private static void Vent(Transform parent, Vector3 pos, Vector2 size, Vector3 facing)
    {
        var root = new GameObject("Vent").transform;
        root.SetParent(parent, false);
        root.position = pos;
        root.rotation = Quaternion.LookRotation(facing, Vector3.up);

        var frame = Greybox.Box(root, "Frame", Vector3.zero,
            new Vector3(size.x, size.y, 0.06f), new Color(0.24f, 0.24f, 0.25f), false);
        EdgeDarken(frame);

        // Ламели.
        var slats = 5;
        for (var i = 0; i < slats; i++)
        {
            var t = (i + 0.5f) / slats - 0.5f;
            Greybox.Box(root, "Slat" + i, new Vector3(0f, t * size.y * 0.9f, 0.035f),
                new Vector3(size.x * 0.88f, size.y * 0.07f, 0.02f),
                new Color(0.12f, 0.12f, 0.13f), false);
        }
    }

    /// Лужа на полу: тонкая плитка чуть выше пола. Блестящая — отражает
    /// лампы, из-за чего бэкрумс выглядит сырым.
    ///
    /// Делаем именно тонкий бокс, а не Quad: у примитива Quad нормаль может
    /// смотреть «вниз», и тогда плоскость просто не видно сверху. Бокс виден
    /// с любой стороны и не требует угадывать поворот.
    private static void Puddle(Transform parent, float x, float z, float size, float yaw)
    {
        var go = Greybox.BoxMat(parent, "Puddle", new Vector3(x, 0.012f, z),
            new Vector3(size, 0.024f, size * Random01(yaw)),
            Blob(new Color(0.10f, 0.10f, 0.12f), 0.62f, 0.92f), false);

        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// Разводы и подтёки на стене. facing — нормаль стены.
    private static void Stain(Transform parent, Vector3 pos, Vector2 size, Vector3 facing, float seed)
    {
        // Плитка прижата к стене: толщина по нормали минимальна.
        var flat = new Vector3(size.x, size.y, 0.03f);

        // Оттенок квантуем по четырём ступеням: разница на глаз незаметна,
        // зато материалов остаётся четыре вместо десятков.
        var step = Mathf.Round(0.26f + 0.09f * Frac(seed * 7.13f) * 4f) / 4f;

        // Пятно — смесь тёмного и светлого оттенка: берём тот, что ближе к
        // цвету стены, иначе на тёмной стене снова получится чёрная плашка.
        var go = Greybox.BoxMat(parent, "Stain", pos, flat,
            Blob(new Color(step, step * 0.94f, step * 0.86f), 0.42f, 0.1f), false);
        go.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
    }

    /// Мусор: тонкие бумажки на полу.
    private static void Debris(Transform parent, float x, float z, float seed)
    {
        var papers = 3 + Mathf.FloorToInt(Frac(seed * 3.7f) * 3f);
        for (var i = 0; i < papers; i++)
        {
            var a = Frac(seed * 1.7f + i * 0.61f) * Mathf.PI * 2f;
            var rad = 0.2f + Frac(seed * 2.3f + i * 0.37f) * 1.1f;
            var sx = 0.16f + Frac(seed * 5.1f + i) * 0.14f;

            // Бумага почти белая, но с четырьмя ступенями оттенка — тоже ради
            // кэша материалов.
            var v = Mathf.Round((0.62f + 0.12f * Frac(seed * 9.3f + i)) * 4f) / 4f;

            var go = Greybox.BoxMat(parent, "Paper",
                new Vector3(x + Mathf.Cos(a) * rad, 0.02f, z + Mathf.Sin(a) * rad),
                new Vector3(sx, 0.015f, sx * 1.3f),
                Surface(new Color(v, v * 0.98f, v * 0.9f), 0.1f, 0f), false);
            go.transform.rotation = Quaternion.Euler(0f, Frac(seed + i) * 360f, 0f);
        }
    }

    /// Плинтусы по периметру комнаты, сквозные — включая проём выхода.
    ///
    /// В обычной комнате — обычный офисный плинтус: профиль с фаской и
    /// тонкой тёмной полкой сверху. В бэкрумсе его нет: там стена просто
    /// уходит в пол, поэтому делаем низкий цоколь в цвет стены с тёмной
    /// полкой у самого пола — иначе жёлтая стена «всплывает».
    ///
    /// Через проём выхода плинтус идёт по полу: проём начинается выше пола
    /// (порог на высоте exitBottom), поэтому профиль под ним не мешает, а
    /// стена по периметру читается цельной.
    ///
    /// Профиль слегка утоплен в стену и в пол: иначе он «висит» над полом и
    /// на стыке с полом и стеной начинает мигать (z-fighting на
    /// копланарных гранях).
    public static void Baseboards(Transform parent, float hx, float hz, bool backrooms)
    {
        var h = backrooms ? 0.10f : 0.13f;
        var d = backrooms ? 0.045f : 0.028f;
        const float bite = 0.01f;    // насколько профиль уходит в стену

        var body = backrooms
            ? new Color(0.70f, 0.60f, 0.23f)      // цоколь в тон стены бэкрумса
            : new Color(0.36f, 0.35f, 0.33f);     // тёплый серый офисного плинтуса
        var cap = backrooms
            ? new Color(0.40f, 0.34f, 0.13f)      // тень у пола
            : new Color(0.22f, 0.22f, 0.23f);

        // Четыре стены, каждая сквозная: длина по Z лежит именно в z, иначе
        // плинтус вырождается в 3 см.
        var dz = d + bite;
        Run(parent, "N", new Vector3(0f, 0f, hz - d * 0.5f + bite * 0.5f),
            new Vector3(hx * 2f, 0f, dz), body, cap, h, true, backrooms);
        Run(parent, "S", new Vector3(0f, 0f, -hz + d * 0.5f - bite * 0.5f),
            new Vector3(hx * 2f, 0f, dz), body, cap, h, true, backrooms);
        Run(parent, "E", new Vector3(hx - d * 0.5f + bite * 0.5f, 0f, 0f),
            new Vector3(dz, 0f, hz * 2f), body, cap, h, false, backrooms);
        Run(parent, "W", new Vector3(-hx + d * 0.5f - bite * 0.5f, 0f, 0f),
            new Vector3(dz, 0f, hz * 2f), body, cap, h, false, backrooms);
    }

    /// Один отрезок плинтуса: двухступенчатый профиль (тело + выступающая
    /// полка сверху + тень у пола). Ступени дают фаску — плоская планка
    /// читалась как наклейка на стене.
    private static void Run(Transform parent, string tag, Vector3 center, Vector3 size,
        Color body, Color cap, float h, bool alongX, bool backrooms)
    {
        var len = alongX ? size.x : size.z;
        if (len <= 0.05f) return;

        var thickness = alongX ? size.z : size.x;
        var capDepth = thickness * 1.35f;      // полка выступает из стены

        // Тело: от пола до полки.
        var bodyH = h - 0.02f;
        Greybox.Box(parent, "Baseboard" + tag,
            new Vector3(center.x, bodyH * 0.5f, center.z),
            new Vector3(alongX ? len : thickness, bodyH, alongX ? thickness : len), body, false);

        // Верхняя полка — чуть выступает и темнее: читается как фаска.
        Greybox.Box(parent, "BaseboardCap" + tag,
            new Vector3(center.x, h - 0.01f, center.z),
            new Vector3(alongX ? len : capDepth, 0.02f, alongX ? capDepth : len), cap, false);

        if (!backrooms)
        {
            // Узкая тень у самого пола: отбивает профиль от плиты.
            Greybox.Box(parent, "BaseboardFoot" + tag,
                new Vector3(center.x, 0.012f, center.z),
                new Vector3(alongX ? len : thickness * 1.15f, 0.024f,
                    alongX ? thickness * 1.15f : len),
                new Color(0.16f, 0.16f, 0.17f), false);
        }
    }

    /// Указатель выхода над проёмом: модель из Resources/Models/ExitSign
    /// (присланный .obj с PBR-текстурами). east=true — над восточной стеной.
    /// Если модели нет, остаётся старая процедурная вывеска — игра не ломается.
    private static GameObject _exitSignPrefab;
    private static Material _exitSignMaterial;

    private static Material ExitSignMaterial()
    {
        if (_exitSignMaterial != null) return _exitSignMaterial;
        var m = new Material(Greybox.StdShader());
        if (m.HasProperty("_ColorSteps")) m.SetFloat("_ColorSteps", 8f);
        if (m.HasProperty("_FlatNormals")) m.SetFloat("_FlatNormals", 1f);
        if (m.HasProperty("_DitherStrength")) m.SetFloat("_DitherStrength", 0.15f);
        if (m.HasProperty("_Specular")) m.SetFloat("_Specular", 0.05f);
        m.color = Color.white;

        var albedo = Resources.Load<Texture2D>("Models/ExitSign/texture_pbr_20260108");
        if (albedo != null) m.SetTexture("_MainTex", albedo);
        var normal = Resources.Load<Texture2D>("Models/ExitSign/texture_pbr_20260108_normal");
        if (normal != null && m.HasProperty("_BumpMap"))
        {
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 0.5f);
            m.EnableKeyword("_NORMALMAP");
        }
        // Текст на вывеске зелёный — добавляем слабое свечение, чтобы он
        // читался в темноте, но не заливал проём, как старый Glow 2.4.
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(0.10f, 0.42f, 0.14f));
        }
        _exitSignMaterial = m;
        return m;
    }

    public static void ExitSign(Transform parent, float hx, float exitTop, bool east)
    {
        if (_exitSignPrefab == null)
            _exitSignPrefab = Resources.Load<GameObject>("Models/ExitSign/ff0e13474a0741d7a49a993e6a86942f");

        if (_exitSignPrefab != null)
        {
            var go = Object.Instantiate(_exitSignPrefab, parent, false);
            go.name = "ExitSignModel";
            // Модель: ширина по локальной X, высота по Y (начало координат
            // у нижней кромки), «лицо» смотрит по локальной +Z. Поворачиваем
            // её так, чтобы ширина легла вдоль стены, а лицо — в комнату.
            var s0 = east ? 1f : -1f;
            go.transform.localPosition = new Vector3(s0 * (hx - 0.14f), exitTop + 0.04f, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, east ? -90f : 90f, 0f);
            go.transform.localScale = Vector3.one * 0.85f;
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            var mat = ExitSignMaterial();
            for (var i = 0; i < renderers.Length; i++) renderers[i].sharedMaterial = mat;
            return;
        }

        // Запасной вариант на случай, если модель не попала в сборку.
        var s = east ? 1f : -1f;
        var pos = new Vector3(s * (hx - 0.06f), exitTop + 0.32f, 0f);
        Greybox.Glow(parent, "ExitSign", pos, new Vector3(0.06f, 0.22f, 0.9f),
            new Color(0.35f, 1f, 0.45f), 2.4f);
        Greybox.Box(parent, "ExitSignArm", new Vector3(s * (hx - 0.2f), exitTop + 0.32f, 0f),
            new Vector3(0.3f, 0.05f, 0.05f), new Color(0.25f, 0.25f, 0.26f), false);
    }

    /// В запечённых в сцене комнатах (6–10) вывеска уже есть старым
    /// процедурным объектом. Гасим её и ставим модель — чтобы везде была
    /// одинаковая вывеска, а не две наложенные друг на друга.
    public static void ReplaceExitSigns(Transform room, float hx, float exitTop, bool east)
    {
        if (room == null) return;
        var all = room.GetComponentsInChildren<Transform>(true);
        var hasModel = false;
        for (var i = 0; i < all.Length; i++)
        {
            var n = all[i].name;
            if (n == "ExitSignModel") { hasModel = true; continue; }
            if (n == "ExitSign" || n == "ExitSignArm") all[i].gameObject.SetActive(false);
        }
        if (!hasModel) ExitSign(room, hx, exitTop, east);
    }

    /// Потолочный светильник в корпусе: белая панель в сером лотке.
    private static void LampHousing(Transform parent, Vector3 pos, float size)
    {
        var root = new GameObject("LampHousing").transform;
        root.SetParent(parent, false);
        root.position = pos;

        var body = Greybox.Box(root, "Housing", Vector3.zero,
            new Vector3(size, 0.08f, size * 0.42f), new Color(0.34f, 0.34f, 0.35f), false);
        EdgeDarken(body);
    }

    /// Тонирование: примитив, который чуть темнее основного материала, читается
    /// как грань и не даёт объекту выглядеть плоским пятном.
    private static void EdgeDarken(GameObject go)
    {
        var r = go.GetComponent<Renderer>();
        if (r == null || r.sharedMaterial == null) return;
        if (!r.sharedMaterial.HasProperty("_Color")) return;

        var c = r.sharedMaterial.color;
        // Берём материал из кэша, а не клонируем: клон на каждый объект ломает
        // батчировку и плодит сотни материалов.
        r.sharedMaterial = Card(new Color(c.r * 0.86f, c.g * 0.86f, c.b * 0.86f, c.a));
    }

    // --- Детерминированный «случайный» --------------------------------------
    // Один и тот же номер комнаты всегда даёт одну и ту же раскладку —
    // иначе при перезапуске объекты прыгали бы по местам.

    private static float Frac(float v) { return v - Mathf.Floor(v); }

    private static float Random01(float seed) { return 0.75f + 0.5f * Frac(seed * 12.9898f); }

    /// Простой ГПСЧ: линейный конгруэнтный, зерно задаёт номер комнаты.
    public struct Rand
    {
        private uint _s;

        public Rand(int seed) { _s = (uint)(seed * 2654435761u + 1013904223u); }

        public float Next()
        {
            _s = _s * 1664525u + 1013904223u;
            return (_s >> 8) / 16777216f;
        }

        public float Range(float a, float b) { return a + Next() * (b - a); }

        public int RangeInt(int a, int b) { return a + Mathf.FloorToInt(Next() * (b - a + 1)); }
    }

    /// Неоновая трещина в стене: светящаяся разветвлённая щель с ярким ядром,
    /// тёмной подложкой и свечением. Через неё игрок «проваливается» в бэкрумс
    /// (по [E] вблизи). Позиция — на стене, yaw разворачивает трещину вдоль неё.
    public static void AddNeonCrack(Transform p, Vector3 pos, float yaw)
    {
        var root = new GameObject("NeonCrack").transform;
        root.SetParent(p, false);
        root.localPosition = pos;
        root.localRotation = Quaternion.Euler(0f, yaw, 0f);

        var core = new Color(0.75f, 1f, 1f);          // почти белое ядро
        var glow = new Color(0.20f, 0.95f, 1f);       // бирюзовое свечение
        var bed = new Color(0.02f, 0.03f, 0.04f);     // тёмная щель под неоном

        var rnd = new Rand(48271);

        // Ствол трещины: узкий зигзаг от пола вверх, с уклоном в сторону.
        // Ширина задаётся на каждой точке, поэтому лента сужается к концам —
        // так трещина читается как разрыв, а не как приложенная палка.
        var pts = new System.Collections.Generic.List<Vector2>();
        var widths = new System.Collections.Generic.List<float>();
        var y = 0.05f;
        var x = 0f;
        while (y < 2.75f)
        {
            pts.Add(new Vector2(x, y));
            widths.Add(Mathf.Lerp(0.075f, 0.02f, y / 3f));
            y += rnd.Range(0.22f, 0.38f);
            x += rnd.Range(-0.12f, 0.12f);
        }
        pts.Add(new Vector2(x, 2.9f));
        widths.Add(0.012f);

        // Подложка: та же лента, но шире и почти чёрная — она даёт «разлом»
        // на стене, ядро читается как раскалённая щель внутри него.
        MakeRibbon(root, pts, widths, 4.2f, bed, 0.02f, false);
        // Свечение: чуть уже подложки, с эмиссией.
        MakeRibbon(root, pts, widths, 1.9f, glow, 0.03f, true, 1.2f);
        // Ядро: самая узкая и яркая полоса.
        MakeRibbon(root, pts, widths, 0.75f, core, 0.04f, true, 4.5f);

        // Ветки: короткие отростки от точек ствола, сужаются к концу.
        for (var b = 0; b < 4; b++)
        {
            var i0 = rnd.RangeInt(2, Mathf.Max(2, pts.Count - 2));
            var from = pts[i0];
            var dir = rnd.Next() < 0.5f ? -1f : 1f;
            var len = rnd.Range(0.35f, 0.85f);
            var branch = new System.Collections.Generic.List<Vector2> { from };
            var bw = new System.Collections.Generic.List<float> { widths[i0] * 0.55f };
            var bx = from.x;
            var by = from.y;
            var steps = 3;
            for (var k = 0; k < steps; k++)
            {
                bx += dir * len / steps * rnd.Range(0.7f, 1.2f);
                by += rnd.Range(-0.12f, 0.22f);
                branch.Add(new Vector2(bx, by));
                bw.Add(widths[i0] * 0.55f * (1f - (k + 1f) / steps));
            }
            MakeRibbon(root, branch, bw, 1.6f, glow, 0.03f, true, 1.2f);
            MakeRibbon(root, branch, bw, 0.6f, core, 0.04f, true, 3.6f);
        }
    }

    /// Лента по списку точек (локальная плоскость XY, стена перпендикулярна Z).
    /// Ширина берётся по каждой точке, поэтому лента плавно сужается и не
    /// распадается на отдельные кубы, как прежняя «лесенка» из сегментов.
    private static void MakeRibbon(Transform parent,
        System.Collections.Generic.List<Vector2> pts,
        System.Collections.Generic.List<float> widths,
        float widthMul, Color c, float z, bool emissive, float intensity = 0f)
    {
        if (pts.Count < 2) return;

        var verts = new Vector3[pts.Count * 2];
        var tris = new int[(pts.Count - 1) * 6];
        for (var i = 0; i < pts.Count; i++)
        {
            // Нормаль ленты — перпендикуляр к направлению ствола.
            var prev = pts[Mathf.Max(0, i - 1)];
            var next = pts[Mathf.Min(pts.Count - 1, i + 1)];
            var dir = (next - prev).normalized;
            var nrm = new Vector2(-dir.y, dir.x);
            var hw = widths[i] * widthMul * 0.5f;
            var a = pts[i] + nrm * hw;
            var b = pts[i] - nrm * hw;
            verts[i * 2] = new Vector3(a.x, a.y, z);
            verts[i * 2 + 1] = new Vector3(b.x, b.y, z);
        }
        for (var i = 0; i < pts.Count - 1; i++)
        {
            var v = i * 6;
            var a = i * 2;
            tris[v + 0] = a;
            tris[v + 1] = a + 1;
            tris[v + 2] = a + 2;
            tris[v + 3] = a + 1;
            tris[v + 4] = a + 3;
            tris[v + 5] = a + 2;
        }

        var mesh = new Mesh { name = "CrackRibbon" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        // Простые UV вдоль ленты: без текстуры, но без них Unity ругается.
        var uvs = new Vector2[verts.Length];
        for (var i = 0; i < pts.Count; i++)
        {
            uvs[i * 2] = new Vector2(0f, i);
            uvs[i * 2 + 1] = new Vector2(1f, i);
        }
        mesh.uv = uvs;
        mesh.RecalculateNormals();

        var go = new GameObject("CrackRibbon");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = emissive ? Greybox.Emissive(c, intensity) : Greybox.Mat(c);
        // Тень от плоской ленты на стене не нужна и даёт артефакты.
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// Материал шкафа из извлечённых текстур PBR (albedo/normal/roughness/
    /// metallic). У FBX-модели материал пришёл без карт, поэтому собираем свой
    /// Standard: альбедо + нормаль + карта металличности/гладкости (в альфе —
    /// 1−roughness). Кэшируется.
    private static Material _wardrobeMat;

    private static Material WardrobeMaterial()
    {
        if (_wardrobeMat != null) return _wardrobeMat;

        var shader = Greybox.StdShader();
        var m = new Material(shader);

        var albedo = Resources.Load<Texture2D>("Models/wardrobe_albedo");
        if (albedo != null)
        {
            Greybox.Smooth(albedo);
            m.SetTexture("_MainTex", albedo);
            m.color = Color.white;
        }
        else m.color = new Color(0.4f, 0.3f, 0.2f);

        var normal = Resources.Load<Texture2D>("Models/wardrobe_normal");
        if (normal != null)
        {
            Greybox.Smooth(normal);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }

        var rough = Resources.Load<Texture2D>("Models/wardrobe_roughness");
        var metal = Resources.Load<Texture2D>("Models/wardrobe_metallic");
        var mg = MetalGloss(metal, rough);
        if (mg != null)
        {
            m.SetTexture("_MetallicGlossMap", mg);
            m.EnableKeyword("_METALLICGLOSSMAP");
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
        }
        else
        {
            m.SetFloat("_Metallic", 0.1f);
            m.SetFloat("_Glossiness", 0.35f);
        }

        m.enableInstancing = true;
        _wardrobeMat = m;
        return m;
    }

    /// Собирает карту металличности/гладкости: R = металличность,
    /// A = 1 − шероховатость (гладкость). Шейдер Standard ждёт её в альфе.
    private static Texture2D MetalGloss(Texture2D metal, Texture2D rough)
    {
        if (metal == null && rough == null) return null;
        var w = metal != null ? metal.width : rough.width;
        var h = metal != null ? metal.height : rough.height;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Repeat;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var mv = metal != null ? metal.GetPixelBilinear(x / (float)w, y / (float)h).r : 0f;
                var sm = rough != null ? 1f - rough.GetPixelBilinear(x / (float)w, y / (float)h).r : 0.6f;
                t.SetPixel(x, y, new Color(mv, mv, mv, sm));
            }
        t.Apply();
        return t;
    }

    /// Шкаф из импортированной модели Resources/Models/wardrobe. Модель
    /// нормализуется по самой большой оси к заданной высоте и ставится низом
    /// на пол, центром по X/Z в pos. Материал заменяется на свой (с текстурами
    /// PBR), коллайдеры модели убираем и ставим один BoxCollider по габариту —
    /// сквозь шкаф пройти нельзя.
    public static void Wardrobe(Transform p, Vector3 pos, float yaw, float height)
    {
        var prefab = Resources.Load<GameObject>("Models/wardrobe");
        if (prefab == null) return;

        var inst = Object.Instantiate(prefab, p);
        inst.name = "Wardrobe";
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        // Коллайдеры модели убираем — поставим один аккуратный BoxCollider.
        var cols = inst.GetComponentsInChildren<Collider>(true);
        for (var i = 0; i < cols.Length; i++) Object.Destroy(cols[i]);

        var rends = inst.GetComponentsInChildren<Renderer>(true);
        if (rends.Length == 0) return;

        // Свой материал с текстурами вместо пустого стандартного.
        var mat = WardrobeMaterial();
        for (var i = 0; i < rends.Length; i++)
        {
            var mr = rends[i] as MeshRenderer;
            if (mr != null) mr.sharedMaterial = mat;
        }

        var b = rends[0].bounds;
        for (var i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

        var maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        var k = maxDim > 0.0001f ? height / maxDim : 1f;
        inst.transform.localScale = Vector3.one * k;

        // Габарит ПОСЛЕ масштаба (мировые метры).
        b = rends[0].bounds;
        for (var i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

        inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        // Ставим низ модели на уровень pos.y, центр по X/Z — в pos.
        var shift = new Vector3(pos.x - b.center.x, pos.y - b.min.y, pos.z - b.center.z);
        inst.transform.position += shift;
        b.center += shift;

        // Коллайдер по габариту. ВАЖНО: size и center коллайдера задаются в
        // ЛОКАЛЬНЫХ единицах объекта и потом умножаются на localScale (≈220 у
        // модели в см). Поэтому мировой размер делим на масштаб — иначе
        // коллайдер выходил ~480 м и «не работал».
        var box = inst.AddComponent<BoxCollider>();
        box.center = inst.transform.InverseTransformPoint(b.center);
        box.size = b.size / k;
    }

    // --- Публичные обёртки для раскладки ------------------------------------

    public static void AddWardrobe(Transform p, Vector3 pos, float yaw, float height) { Wardrobe(p, pos, yaw, height); }
    public static void AddCrate(Transform p, Vector3 pos, float size, float yaw) { Crate(p, pos, size, yaw); }
    public static void AddPillar(Transform p, Vector3 pos, float h, float side) { Pillar(p, pos, h, side); }

    /// Колонна с материалом стен комнаты (текстура вместо плоского цвета).
    public static void AddPillar(Transform p, Vector3 pos, float h, float side, Material mat)
    {
        Pillar(p, pos, h, side, mat);
    }
    public static void AddDesk(Transform p, Vector3 pos, float yaw) { Desk(p, pos, yaw); }
    public static void AddChair(Transform p, Vector3 pos, float yaw) { Chair(p, pos, yaw); }
    public static void AddShelf(Transform p, Vector3 pos, float yaw, float w, float h) { Shelf(p, pos, yaw, w, h); }
    public static void AddPipe(Transform p, float x, float y, float z0, float z1, float r) { Pipe(p, x, y, z0, z1, r); }
    public static void AddVent(Transform p, Vector3 pos, Vector2 size, Vector3 facing) { Vent(p, pos, size, facing); }
    public static void AddPuddle(Transform p, float x, float z, float size, float yaw) { Puddle(p, x, z, size, yaw); }
    public static void AddStain(Transform p, Vector3 pos, Vector2 size, Vector3 facing, float seed) { Stain(p, pos, size, facing, seed); }
    public static void AddDebris(Transform p, float x, float z, float seed) { Debris(p, x, z, seed); }
    public static void AddLampHousing(Transform p, Vector3 pos, float size) { LampHousing(p, pos, size); }
}
