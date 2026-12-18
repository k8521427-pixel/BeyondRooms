using UnityEngine;

/// Сюжетный Гул. Он не атакует и не блокирует игрока.
///
/// Появляется в бэкрумсе и смотрит на игрока. Раньше он просто пропадал —
/// резко, на глазах, и от этого ломалось ощущение, что это живое существо.
/// Теперь он УХОДИТ: разворачивается и идёт к стене, проходит сквозь неё
/// (коллайдеров у него нет) и только снаружи, уже невидимый за стеной,
/// убирается из сцены.
public class Gul : MonoBehaviour
{
    /// Сколько секунд Гул стоит и смотрит, прежде чем уйти сам.
    public float VisibleSeconds = 12f;

    /// С какого расстояния игрок его спугивает. Меньше прежних 4.5 м намеренно:
    /// Гул стоит в углу комнаты, и при большой дистанции он уходил бы раньше,
    /// чем игрок успевал его разглядеть.
    public float AlertDistance = 3f;

    /// Скорость хода. Медленнее игрока, чтобы уход выглядел спокойным.
    public float WalkSpeed = 1.7f;

    public float LookSpeed = 3f;

    /// Рост модели в метрах. Модель нормируется по этой высоте.
    public float Height = 2.35f;

    /// Разворот модели вокруг вертикали. В файле модель лежит «Z вверх», а
    /// импортёр разворачивает её на -90° по X, поэтому лицом она встаёт уже
    /// вперёд (+Z), и доворачивать не нужно.
    public float ModelYaw = 0f;

    public bool FinalWaiting;

    private Transform _player;
    private float _left;
    private Animation _anim;
    private Animator _animator;
    private Vector3 _walkDir;
    private float _walkLeft;
    private bool _leaving;
    private bool _dissolving;
    private float _dissolveT;
    private Transform _visual;
    private Transform _smoke;
    private Material _fadeMat;
    private int _stageIndex;

    private static Material _modelMat;

    public static Gul Current { get; private set; }

    public static Gul Spawn(Transform room, PlayerController player, int stageIndex)
    {
        if (Current != null) Object.Destroy(Current.gameObject);
        if (room == null) return null;

        var root = new GameObject("Gul");
        root.transform.SetParent(room, false);
        var gul = root.AddComponent<Gul>();
        gul._player = player != null ? player.transform : null;
        gul._left = gul.VisibleSeconds;
        gul._stageIndex = stageIndex;
        gul.BuildBody(stageIndex);
        gul.Place(stageIndex);
        // Компонент Animation с legacy-клипом запускается сам. Пока Гул
        // стоит и смотрит, шагать на месте он не должен.
        gul.PlayWalk(false);
        Current = gul;
        return gul;
    }

    public static void Remove()
    {
        if (Current != null)
        {
            // Дым живёт отдельным объектом в комнате, а не внутри Гула:
            // он должен пережить модель. Убираем вместе с ней.
            if (Current._smoke != null) Object.Destroy(Current._smoke.gameObject);
            Object.Destroy(Current.gameObject);
        }
        Current = null;
    }

    public void SetFinalWaiting(bool value)
    {
        FinalWaiting = value;
        if (value) _left = float.PositiveInfinity;
    }

    private void Update()
    {
        if (_player == null) return;

        if (_dissolving) { TickDissolve(); return; }
        if (_leaving) StepAway();
        else Watch();

        if (!FinalWaiting && !_leaving)
        {
            _left -= Time.deltaTime;
            var flat = _player.position - transform.position;
            flat.y = 0f;
            if (_left <= 0f || flat.magnitude <= AlertDistance) StartLeaving();
        }
    }

    /// Стоит и смотрит на игрока. Стоит в первом кадре цикла ходьбы: пустая
    /// bind-поза выглядела бы как модель с раскинутыми руками.
    private void Watch()
    {
        var toPlayer = _player.position - transform.position;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude > 0.01f)
        {
            var target = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, Time.deltaTime * LookSpeed);
        }
    }

    /// Включает и выключает проигрывание клипа. Выключение — не Stop, а
    /// нулевая скорость: модель остаётся в первом кадре, а не в T-позе.
    private void PlayWalk(bool on)
    {
        if (_anim == null) return;
        if (on && !_anim.isPlaying) _anim.Play();
        foreach (AnimationState st in _anim) st.speed = on ? 1f : 0f;
        if (_animator != null) _animator.speed = on ? 1f : 0f;
    }

    /// Развернулся и пошёл к стене. Направление — от игрока, поэтому он уходит
    /// «спиной к игроку», а не проходит мимо него.
    private void StartLeaving()
    {
        _leaving = true;

        var away = transform.position - _player.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        away.Normalize();

        // По какой оси ближе выйти: комнаты вытянутые, и «в лоб» по короткой
        // стороне он дойдёт до стены быстрее и естественнее.
        var layout = RoomBuilder.LayoutFor(_stageIndex);
        var toEdgeX = away.x >= 0f ? layout.HalfX - transform.localPosition.x
                                   : layout.HalfX + transform.localPosition.x;
        var toEdgeZ = away.z >= 0f ? layout.HalfZ - transform.localPosition.z
                                   : layout.HalfZ + transform.localPosition.z;

        // toEdge — расстояние до внутренней поверхности стены. Прибавляем
        // EnterDepth, чтобы он не остановился у стены, а вошёл в неё.
        if (Mathf.Abs(away.x) >= Mathf.Abs(away.z))
        {
            _walkDir = new Vector3(Mathf.Sign(away.x), 0f, 0f);
            _walkLeft = Mathf.Max(0.5f, toEdgeX) + EnterDepth;
        }
        else
        {
            _walkDir = new Vector3(0f, 0f, Mathf.Sign(away.z));
            _walkLeft = Mathf.Max(0.5f, toEdgeZ) + EnterDepth;
        }

        transform.rotation = Quaternion.LookRotation(_walkDir, Vector3.up);
        PlayWalk(true);
    }

    /// Идёт сквозь стену: коллайдеров у него нет, поэтому стена не мешает.
    /// У края начинает входить в неё, а на половине шага внутрь растворяется.
    private void StepAway()
    {
        if (_dissolving) return;

        var step = WalkSpeed * Time.deltaTime;
        if (step > _walkLeft) step = _walkLeft;
        transform.position += _walkDir * step;
        _walkLeft -= step;

        // Дошёл до точки входа в стену: дальше он уже наполовину в ней,
        // поэтому дым и растворение начинаются здесь, а не у её поверхности.
        if (_walkLeft <= 0f) StartDissolve();
    }

    /// Насколько Гул входит В стену, прежде чем начать растворяться.
    private const float EnterDepth = 0.45f;

    /// Время растворения: за него модель втягивается в стену.
    private const float DissolveSeconds = 1.6f;

    /// Начинает уход: вспышка дыма у стены и втягивание модели в неё.
    private void StartDissolve()
    {
        if (_dissolving) return;
        _dissolving = true;
        _dissolveT = 0f;
        PlayWalk(false);

        // Дым ставим у САМОЙ поверхности стены, а не там, где стоит Гул:
        // к этому моменту он уже вошёл в неё на EnterDepth, и облако
        // оказалось бы за стеной, где его не видно.
        PuffSmoke(transform.position - _walkDir * EnterDepth);
    }

    /// Небольшой дым у стены: несколько мягких клубов, которые расходятся,
    /// поднимаются и тают. Отдельной системы частиц в проекте нет, поэтому
    /// клубы — это спрайты с процедурной текстурой пятна из Props.
    private void PuffSmoke(Vector3 at)
    {
        var root = new GameObject("GulSmoke");
        root.transform.SetParent(transform.parent, false);
        root.transform.position = at + Vector3.up * Height * 0.45f;
        _smoke = root.transform;

        const int puffs = 9;
        for (var i = 0; i < puffs; i++)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Puff" + i;
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(root.transform, false);

            // Клубы разлетаются ОТ стены, в комнату — так дым виден игроку,
            // а не остаётся за ней.
            var radial = Random.insideUnitCircle;
            var dir = (-_walkDir * Random.Range(0.35f, 0.9f)
                       + new Vector3(radial.x, Random.Range(0.1f, 0.5f), radial.y) * 0.8f);
            var puff = quad.AddComponent<GulPuff>();
            puff.Dir = dir.normalized;
            puff.Speed = Random.Range(0.6f, 1.6f);
            puff.Life = Random.Range(0.8f, 1.4f);
            puff.Delay = i * 0.03f;
            puff.StartSize = Random.Range(0.6f, 1.2f);
            puff.Grow = Random.Range(1.4f, 2.4f);

            var r = quad.GetComponent<Renderer>();
            r.sharedMaterial = SmokeMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            quad.transform.localScale = Vector3.one * puff.StartSize;

            if (i == 0)
            {
                var sm = SmokeMaterial();
                var tex = sm.GetTexture("_MainTex");
                Debug.Log("GUL SMOKE: src=" + sm.GetFloat("_SrcBlend") + " dst=" + sm.GetFloat("_DstBlend")
                    + " zw=" + sm.GetFloat("_ZWrite") + " mode=" + sm.GetFloat("_Mode")
                    + " queue=" + sm.renderQueue + " color=" + sm.color
                    + " tex=" + (tex != null ? tex.name + " " + tex.width + "x" + tex.height : "NULL")
                    + " shader=" + sm.shader.name + " hasSrc=" + sm.HasProperty("_SrcBlend"));
            }
        }

        // Камера нужна, чтобы клубы разворачивались к ней лицом.
        var cam = Camera.main;
        var billboard = root.AddComponent<GulBillboard>();
        billboard.Target = cam != null ? cam.transform : null;
    }

    private static Material _smokeMat;

    /// Полупрозрачный материал дыма.
    ///
    /// Шейдер — PS2Unlit, а не BeautySurface: у Beauty есть отдельный
    /// аддитивный проход для источников света, и на полупрозрачном кваде он
    /// рисует яркий прямоугольник поверх облака. У unlit-шейдера проход один,
    /// и смешивание задаётся только _SrcBlend/_DstBlend.
    private static Material SmokeMaterial()
    {
        if (_smokeMat != null) return _smokeMat;

        var shader = Shader.Find("Backrooms/PS2Unlit");
        var template = Resources.Load<Material>("PS2Unlit");
        if (template != null) shader = template.shader;
        if (shader == null) shader = Greybox.StdShader();

        var m = new Material(shader);
        m.color = new Color(0.22f, 0.20f, 0.17f, 0.5f);
        m.SetTexture("_MainTex", SoftCircle());
        if (m.HasProperty("_EmissionColor"))
            m.SetColor("_EmissionColor", new Color(0.05f, 0.05f, 0.04f, 1f));
        if (m.HasProperty("_VertexColorOn")) m.SetFloat("_VertexColorOn", 0f);
        if (m.HasProperty("_DitherStrength")) m.SetFloat("_DitherStrength", 0f);
        if (m.HasProperty("_AlphaCutoff")) m.SetFloat("_AlphaCutoff", 0f);

        // Шейдер по умолчанию непрозрачный: без этих строк альфа из текстуры
        // игнорируется и дым читается квадратами.
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_Mode", 3f);
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        _smokeMat = m;
        return m;
    }

    /// Мягкий круг с неровным краем — тот же приём, что у пятен в Props:
    /// ровный радиальный градиент выглядит как штамп.
    private static Texture2D SoftCircle()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        tex.hideFlags = HideFlags.DontSave;

        var px = new Color32[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = (x + 0.5f) / size * 2f - 1f;
            var dy = (y + 0.5f) / size * 2f - 1f;
            var d = Mathf.Sqrt(dx * dx + dy * dy);

            // Край «рваный»: несколько синусов дают неровность без шума.
            var wobble = 0.06f * Mathf.Sin(Mathf.Atan2(dy, dx) * 5f)
                       + 0.04f * Mathf.Sin(Mathf.Atan2(dy, dx) * 9f + 1.7f);
            var a = Mathf.Clamp01(1f - (d - wobble) / 0.95f);
            a = a * a * (3f - 2f * a) * 0.9f;

            px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    /// Растворение: модель уходит в стену и сжимается, дым ещё секунду
    /// догорает, потом всё убирается.
    private void TickDissolve()
    {
        _dissolveT += Time.deltaTime;
        var k = Mathf.Clamp01(_dissolveT / DissolveSeconds);

        // Сжимаем, а не гасим прозрачностью: прозрачный скиннинг с вложенными
        // мешами сортируется неправильно и модель распадается на куски.
        // Уменьшение читается как «втянуло в стену» и сортировки не требует.
        if (_visual != null)
        {
            // Модель втягивается в стену и оседает: к концу от неё остаётся
            // еле заметная тень, а не мгновенно пустое место.
            _visual.localScale = Vector3.one * Mathf.Lerp(1f, 0.05f, k * k);
            _visual.localPosition = new Vector3(0f, -0.15f * k, 0f);
        }

        // Вдавливается в стену медленнее, чем шёл: дым должен остаться
        // позади, у самой поверхности, а не тащиться за ним.
        transform.position += _walkDir * (0.55f * Time.deltaTime);

        if (_dissolveT > DissolveSeconds + 0.6f) Remove();
    }

    /// Меняет прозрачность материалов модели. Копия материала своя, поэтому
    /// остальные объекты сцены не затрагиваются.
    private void SetAlpha(float a)
    {
        if (_fadeMat == null) return;
        var c = _fadeMat.color;
        c.a = Mathf.Clamp01(a);
        _fadeMat.color = c;
    }

    /// Тело Гула: импортированная модель со скелетом и анимацией ходьбы.
    /// Если модель не найдена, собирается прежнее тело из примитивов —
    /// игра не должна остаться без монстра из-за одного файла.
    private void BuildBody(int stageIndex)
    {
        var prefab = Resources.Load<GameObject>("Models/gul");
        if (prefab != null && BuildModel(prefab)) return;

        var skin = NewMaterial(new Color(0.08f, 0.07f, 0.06f));
        var cloth = NewMaterial(new Color(0.16f, 0.13f, 0.11f));

        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(transform, false);
        body.transform.localPosition = new Vector3(0f, 1.05f, 0f);
        body.transform.localScale = new Vector3(0.48f, 1.05f, 0.32f);
        SetVisual(body, cloth);

        var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(transform, false);
        head.transform.localPosition = new Vector3(0f, 2.25f, 0f);
        head.transform.localScale = Vector3.one * 0.42f;
        SetVisual(head, skin);

        var armL = CreateLimb("Arm_L", new Vector3(-0.48f, 1.18f, 0f), new Vector3(0.14f, 0.75f, 0.14f), cloth);
        var armR = CreateLimb("Arm_R", new Vector3(0.48f, 1.18f, 0f), new Vector3(0.14f, 0.75f, 0.14f), cloth);
        armL.transform.localRotation = Quaternion.Euler(0f, 0f, -10f);
        armR.transform.localRotation = Quaternion.Euler(0f, 0f, 10f);
    }

    /// Ставит импортированную модель: убирает её коллайдеры, подменяет
    /// материал (в FBX он без карт) и нормирует по высоте с опорой на пол.
    private bool BuildModel(GameObject prefab)
    {
        var inst = Instantiate(prefab, transform);
        inst.name = "Visual";
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.Euler(0f, ModelYaw, 0f);
        inst.transform.localScale = Vector3.one;

        var cols = inst.GetComponentsInChildren<Collider>(true);
        for (var i = 0; i < cols.Length; i++) Destroy(cols[i]);

        var renderers = inst.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) { Destroy(inst); return false; }

        var mat = ModelMaterial();
        // Своя копия материала: у Гула могут быть свои настройки блика,
        // а общий кэшированный трогать нельзя.
        _fadeMat = new Material(mat);
        _visual = inst.transform;
        for (var i = 0; i < renderers.Length; i++)
        {
            renderers[i].sharedMaterial = _fadeMat;
            renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // Габарит bind-позы: у SkinnedMeshRenderer bounds считается по мешу,
        // то есть по той позе, в которой модель лежит в файле.
        var bounds = WorldBounds(renderers);
        if (bounds.size.y > 0.0001f)
            inst.transform.localScale = Vector3.one * (Height / bounds.size.y);

        // Пивот модели может быть где угодно: ставим ступни ровно на пол и
        // центрируем по X/Z, иначе Гул висит в воздухе или уходит в пол.
        var after = WorldBounds(renderers);
        var floor = transform.position;
        inst.transform.position += new Vector3(floor.x - after.center.x, floor.y - after.min.y,
                                               floor.z - after.center.z);

        // Анимация: клип из FBX. При импорте в режиме Legacy Unity сама
        // кладёт его в Animation — ничего собирать в редакторе не нужно.
        _anim = inst.GetComponentInChildren<Animation>();
        if (_anim != null)
        {
            _anim.wrapMode = WrapMode.Loop;
            var clips = _anim.GetClipCount();
            var played = 0;
            foreach (AnimationState st in _anim)
            {
                st.wrapMode = WrapMode.Loop;
                st.speed = 1f;
                if (played == 0) _anim.clip = st.clip;
                played++;
            }
            if (clips == 0 || played == 0) _anim = null;
        }

        _animator = inst.GetComponentInChildren<Animator>();
        if (_anim == null && _animator != null) _animator.applyRootMotion = false;

        return true;
    }

    /// Общий габарит всех рендереров в МИРОВЫХ координатах.
    ///
    /// Считать по size из локальных bounds нельзя: модель в файле лежит
    /// «Z вверх», и её меш повёрнут внутри родителя. Тогда Y в локальных
    /// координатах — это глубина, а не рост, и масштаб получался в разы
    /// больше нужного. Поэтому пересчитываем восемь углов bounds через
    /// матрицу рендерера и берём их общий габарит.
    private static Bounds WorldBounds(Renderer[] renderers)
    {
        var result = new Bounds();
        var first = true;
        for (var i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;

            Bounds local;
            var skinned = r as SkinnedMeshRenderer;
            if (skinned != null && skinned.sharedMesh != null) local = skinned.sharedMesh.bounds;
            else { local = r.bounds; }

            var m = r.transform.localToWorldMatrix;
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (var c = 0; c < 8; c++)
            {
                var corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((c & 1) == 0 ? -1f : 1f,
                                (c & 2) == 0 ? -1f : 1f,
                                (c & 4) == 0 ? -1f : 1f));
                var world = m.MultiplyPoint3x4(corner);
                min = Vector3.Min(min, world);
                max = Vector3.Max(max, world);
            }

            var b = new Bounds((min + max) * 0.5f, max - min);
            if (first) { result = b; first = false; }
            else result.Encapsulate(b);
        }
        return result;
    }

    /// Материал модели из карт рядом с ней. В FBX материал без текстур,
    /// поэтому собираем свой — как у остальных импортированных предметов.
    private static Material ModelMaterial()
    {
        if (_modelMat != null) return _modelMat;

        var m = new Material(Greybox.StdShader());
        var albedo = Resources.Load<Texture2D>("Models/gul_albedo");
        if (albedo != null) m.SetTexture("_MainTex", albedo);
        m.color = Color.white;

        var normal = Resources.Load<Texture2D>("Models/gul_normal");
        if (normal != null)
        {
            m.SetTexture("_BumpMap", normal);
            m.EnableKeyword("_NORMALMAP");
        }

        var gloss = Resources.Load<Texture2D>("Models/gul_metallic_gloss");
        if (gloss != null)
        {
            m.SetTexture("_MetallicGlossMap", gloss);
            m.EnableKeyword("_METALLICGLOSSMAP");
        }

        m.SetFloat("_Glossiness", 0.6f);
        m.SetFloat("_SpecularStrength", 0.45f);
        m.SetFloat("_RimStrength", 0.3f);
        m.enableInstancing = true;
        _modelMat = m;
        return m;
    }

    private GameObject CreateLimb(string name, Vector3 position, Vector3 scale, Material material)
    {
        var limb = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        limb.name = name;
        limb.transform.SetParent(transform, false);
        limb.transform.localPosition = position;
        limb.transform.localScale = scale;
        SetVisual(limb, material);
        return limb;
    }

    private void Place(int stageIndex)
    {
        var layout = RoomBuilder.LayoutFor(stageIndex);
        var sign = ((stageIndex * 17) % 4);
        if (layout.Corridor)
        {
            transform.localPosition = new Vector3(sign % 2 == 0 ? -0.7f : 0.7f,
                0f, sign < 2 ? layout.HalfZ - 3f : -layout.HalfZ + 3f);
        }
        else
        {
            var x = sign % 2 == 0 ? -layout.HalfX + 1.5f : layout.HalfX - 1.5f;
            var z = sign < 2 ? -layout.HalfZ + 1.5f : layout.HalfZ - 1.5f;
            transform.localPosition = new Vector3(x, 0f, z);
        }
    }

    private static Material NewMaterial(Color color)
    {
        var shader = Greybox.StdShader();
        var material = new Material(shader);
        material.color = color;
        material.SetFloat("_Glossiness", 0.05f);
        return material;
    }

    private static void SetVisual(GameObject go, Material material)
    {
        var renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;
        var collider = go.GetComponent<Collider>();
        if (collider != null) Object.Destroy(collider);
    }
}

/// Один клуб дыма: расходится от стены, растёт и тает.
public class GulPuff : MonoBehaviour
{
    public Vector3 Dir;
    public float Speed;
    public float Life;
    public float Delay;
    public float StartSize;
    public float Grow;

    private float _t;
    private Renderer _r;
    private Material _mat;
    private float _baseAlpha;

    private void Start()
    {
        _r = GetComponent<Renderer>();
        if (_r != null)
        {
            // Свой экземпляр материала: у каждого клуба своя прозрачность.
            _mat = _r.material;
            _baseAlpha = _mat != null ? _mat.color.a : 0.5f;
        }
        // До своего момента клуб невидим, но остаётся активным — иначе
        // Update у выключенного объекта не вызовется и он не появится.
        SetAlpha(0f);
        transform.localScale = Vector3.one * StartSize;
    }

    private void Update()
    {
        _t += Time.deltaTime;
        if (_t < Delay) return;

        var age = _t - Delay;
        if (age >= Life) { Destroy(gameObject); return; }

        var k = age / Life;
        // Сначала быстро, потом медленнее: облако разлетается и тормозит.
        transform.position += Dir * (Speed * Mathf.Lerp(1f, 0.15f, k) * Time.deltaTime);
        transform.localScale = Vector3.one * Mathf.Lerp(StartSize, StartSize * Grow, k);

        // Прозрачность: набирает плотность в начале и гаснет к концу.
        SetAlpha(_baseAlpha * Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI));
    }

    private void SetAlpha(float a)
    {
        if (_mat == null) return;
        var c = _mat.color;
        c.a = Mathf.Clamp01(a);
        _mat.color = c;
    }

    private void OnDestroy()
    {
        if (_mat != null) Destroy(_mat);
    }
}

/// Разворачивает клубы дыма к камере: плоские квады иначе видны ребром.
public class GulBillboard : MonoBehaviour
{
    public Transform Target;

    private void LateUpdate()
    {
        if (Target == null) return;
        for (var i = 0; i < transform.childCount; i++)
        {
            var c = transform.GetChild(i);
            if (c == null) continue;
            c.rotation = Quaternion.LookRotation(c.position - Target.position, Vector3.up);
        }
    }
}
