using UnityEngine;

/// Блок. Перенос — как в Hello Neighbor: предмет не «прибит» к руке, а висит
/// перед камерой на физической пружине. Rigidbody остаётся динамическим, поэтому
/// блок реально упирается в стены и другие предметы и не проходит сквозь них.
/// [E] — взять / бросить (положить), ЛКМ — швырнуть вперёд.
///
/// Головоломка не ломается: копия в бэкрумсе повторяет реальную позицию блока,
/// куда бы он ни улетел после броска.
[RequireComponent(typeof(Rigidbody))]
public class Cabinet : MonoBehaviour
{
    public const float Width = 0.7f;
    public const float Height = 0.9f;
    public const float Depth = 0.7f;

    public static readonly Color Wood = Hex("5C3A1E");

    /// true, пока блок висит в руках (на пружине перед камерой).
    public bool Carried { get; private set; }

    /// Все переносимые предметы сцены (блоки головоломки и предметы вроде
    /// молотка). Нужен PlayerInteractor, чтобы подбирать любой из них, а не
    /// только блоки текущей стадии.
    public static readonly System.Collections.Generic.List<Cabinet> All =
        new System.Collections.Generic.List<Cabinet>();

    /// true после первого броска/падения: до этого копии в бэкрумсе нет.
    public bool HasBeenPlaced { get; private set; }

    public float PickupRange = 3.2f;

    /// Дальность луча, которым проверяется точное наведение при подъёме.
    public const float PickupRayDistance = 3.2f;

    /// Минимальное расстояние до камеры, к которому блок может подтянуться,
    /// если между камерой и ним стоит стена.
    private const float MinHoldDistance = 1.3f;

    /// Радиус «щупа» при переноске: им ищем стены между камерой и блоком.
    /// Шире половины ширины блока (0.7), иначе блок цепляет углы проёмов.
    private const float HoldProbeRadius = 0.36f;

    public float HoldDistance = 1.8f;     // на сколько вынести блок вперёд
    public float HoldFollow = 9f;         // скорость, с которой блок догоняет «руку»
    public float HoldTurn = 10f;          // скорость доворота блока за камерой
    public float ThrowSpeed = 9f;         // сила броска ЛКМ
    public float ThrowUp = 2f;            // небольшой подброс вверх

    private Rigidbody _rb;
    private Collider[] _cols;
    private Vector3 _holdPos;              // сглаженная цель по позиции
    private Quaternion _holdRot;           // сглаженная цель по повороту
    private bool _holdInit;                // «рука» ещё не инициализирована
    private CharacterController _playerCc;
    private Transform _hold;
    private Transform _visual;
    private float _grabAt;                // время взятия: гасим «эхо» того же клика

    /// Задержка между взятием предметов (с). При обычной игре незаметна,
    /// но ломает связку «выбросил — тут же снова взял», на которой игрок
    /// улетал на тумбе: повторный подъём возможен только спустя это время
    /// после отпускания/броска (и после взятия инструмента/доски).
    public const float PickupCooldown = 0.45f;

    /// Момент (Time.time), раньше которого брать предметы нельзя.
    public static float PickupCooldownUntil;

    public static bool PickupOnCooldown
    {
        get { return Time.time < PickupCooldownUntil; }
    }

    /// Отметить взятие предмета: следующее взятие — через PickupCooldown.
    public static void NotePickup()
    {
        PickupCooldownUntil = Time.time + PickupCooldown;
    }

    private static Color Hex(string hex)
    {
        Color c;
        return ColorUtility.TryParseHtmlString("#" + hex, out c) ? c : Color.magenta;
    }

    public static Cabinet Create(Transform parent, Vector3 pos)
    {
        return Create(parent, pos, "cabinet", new Vector3(Width, Height, Depth), 0.9f, 8f);
    }

    /// Универсальное создание переносимого предмета.
    ///   modelPrefix — префикс имени модели и её текстур в Resources/Models
    ///                 (например «cabinet» или «hammer»);
    ///   size        — габарит коллайдера (и корпуса);
    ///   modelHeight — целевая высота визуала в метрах (масштаб модели);
    ///   mass        — масса тела.
    public static Cabinet Create(Transform parent, Vector3 pos, string modelPrefix,
        Vector3 size, float modelHeight, float mass)
    {
        // Физическая оболочка: пустой объект с BoxCollider, а визуал — отдельный
        // ребёнок. Так физика (пружина, бросок) не зависит от того, куб там или
        // импортированная модель.
        var go = new GameObject("Item_" + modelPrefix);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;

        var bc = go.AddComponent<BoxCollider>();
        bc.center = Vector3.zero;
        bc.size = size;

        BuildVisual(go.transform, modelPrefix, size, modelHeight);

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = 1.5f;
        rb.angularDamping = 6f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var c = go.AddComponent<Cabinet>();
        c._size = size;
        return c;
    }

    /// Визуал блока: аккуратный деревянный ящик, собранный из примитивов.
    ///
    /// Раньше здесь использовалась импортированная модель (cabinet_model.fbx,
    /// 34 МБ). Она занимала почти весь вес сборки и вблизи выглядела плохо —
    /// именно её игрок видит по центру экрана, пока несёт блок. Теперь ящик
    /// собран из кубов в том же стиле, что и обстановка комнат (Props.Crate),
    /// поэтому сцена выглядит цельно, а сборка — на десятки мегабайт легче.
    ///
    /// Части ставятся в ЛОКАЛЬНЫХ координатах: визуал — ребёнок оболочки,
    /// которую игрок носит по миру, и мировая позиция тут не годится.
    /// Материал модели. FBX приходит с материалом без текстур (mainTexture
    /// = NULL), поэтому собираем свой: те же карты из Resources, но Standard
    /// с ними читается одинаково в комнате и в копии в бэкрумсе.
    /// Габарит коллайдера этого предмета (для выталкивания из геометрии).
    private Vector3 _size = new Vector3(Width, Height, Depth);

    /// Материал для модели: albedo/normal/roughness(=metallic_gloss) из
    /// Resources по префиксу. Кэшируется по префиксу.
    private static readonly System.Collections.Generic.Dictionary<string, Material> _modelMats =
        new System.Collections.Generic.Dictionary<string, Material>();

    private static Material ModelMaterial(string prefix)
    {
        Material cached;
        if (_modelMats.TryGetValue(prefix, out cached) && cached != null) return cached;

        var albedo = Resources.Load<Texture2D>("Models/" + prefix + "_albedo");
        var shader = Greybox.StdShader();

        var m = new Material(shader);
        if (albedo != null)
        {
            m.SetTexture("_MainTex", albedo);
            m.color = Color.white;
        }
        else
        {
            m.color = Wood;
        }

        var normal = Resources.Load<Texture2D>("Models/" + prefix + "_normal");
        if (normal != null)
        {
            m.SetTexture("_BumpMap", normal);
            m.EnableKeyword("_NORMALMAP");
        }

        var gloss = Resources.Load<Texture2D>("Models/" + prefix + "_metallic_gloss");
        if (gloss == null) gloss = Resources.Load<Texture2D>("Models/" + prefix + "_metallic");
        if (gloss != null)
        {
            m.SetTexture("_MetallicGlossMap", gloss);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        m.enableInstancing = true;
        _modelMats[prefix] = m;
        return m;
    }

    private static void BuildVisual(Transform parent, string modelPrefix, Vector3 size, float modelHeight)
    {
        var root = new GameObject("Visual").transform;
        root.SetParent(parent, false);

        var prefab = Resources.Load<GameObject>("Models/" + modelPrefix);
        if (prefab != null)
        {
            var inst = Object.Instantiate(prefab, root);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            var cols = inst.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < cols.Length; i++) Object.Destroy(cols[i]);
            var mats = inst.GetComponentsInChildren<MeshRenderer>(true);
            for (var i = 0; i < mats.Length; i++)
            {
                // Материал из FBX заменяем своим: в нём нет карт, из-за чего
                // копия в бэкрумсе выглядела как серый пластик.
                mats[i].sharedMaterial = ModelMaterial(modelPrefix);
                // Тень бросает только центральная лампа комнаты, поэтому у
                // блока ровно одна тень — «тройные» тени убраны на уровне света.
                mats[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            // FBX бывает в сантиметрах/миллиметрах: нормируем модель по самой
            // большой оси к заданной высоте, затем центрируем по коллайдеру.
            if (mats.Length > 0)
            {
                var b = mats[0].bounds;
                for (var i = 1; i < mats.Length; i++) b.Encapsulate(mats[i].bounds);
                if (b.size.x > 0.0001f && b.size.y > 0.0001f && b.size.z > 0.0001f)
                {
                    var maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                    inst.transform.localScale = Vector3.one * (modelHeight / maxDim);
                }

                // Пивот FBX может быть в основании, а не в центре. Тогда модель
                // висит над коллайдером — «левитирует». Центруем по коллайдеру.
                var cb = mats[0].bounds;
                for (var i = 1; i < mats.Length; i++) cb.Encapsulate(mats[i].bounds);
                inst.transform.position += root.position - cb.center;
            }
            return;
        }

        // Модели нет — процедурный ящик (страховка).
        var body = new Color(0.50f, 0.38f, 0.25f);      // дерево
        var dark = new Color(0.34f, 0.25f, 0.17f);      // рёбра и обод
        var w = size.x;
        var h = size.y;
        var d = size.z;

        Part(root, "Body", Vector3.zero, new Vector3(w, h, d), body);

        var px = w * 0.5f - 0.045f;
        var pz = d * 0.5f - 0.045f;
        var posts = new[]
        {
            new Vector2(-px, -pz), new Vector2(px, -pz),
            new Vector2(-px, pz), new Vector2(px, pz)
        };
        for (var i = 0; i < posts.Length; i++)
            Part(root, "Post" + i, new Vector3(posts[i].x, 0f, posts[i].y),
                new Vector3(0.09f, h, 0.09f), dark);

        Part(root, "RimTop", new Vector3(0f, h * 0.5f - 0.04f, 0f),
            new Vector3(w, 0.08f, d), dark);
        Part(root, "RimBottom", new Vector3(0f, -h * 0.5f + 0.04f, 0f),
            new Vector3(w, 0.08f, d), dark);
    }

    /// Кусок визуала: куб с локальной позицией, без коллайдера (у блока есть
    /// собственный BoxCollider на корне) и с общим кэшированным материалом.
    private static GameObject Part(Transform parent, string name, Vector3 localPos, Vector3 size, Color c)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;

        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);

        var r = go.GetComponent<MeshRenderer>();
        if (r != null)
        {
            r.sharedMaterial = Greybox.Mat(c);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        return go;
    }

    /// true, если это инструмент (молоток), а не блок головоломки. Инструмент
    /// не таскается перед собой — по [E] он уходит в инвентарь (BuildTool), откуда
    /// его можно применять (строить доску по двум точкам).
    public bool IsTool;

    /// Молоток — инструмент из импортированной модели. Не участвует в головоломке.
    public static Cabinet CreateHammer(Transform parent, Vector3 pos)
    {
        // Коллайдер — грубо по габариту молотка (длинный, невысокий).
        var c = Create(parent, pos, "hammer", new Vector3(0.75f, 0.3f, 0.3f), 0.75f, 5f);
        c.IsTool = true;
        return c;
    }

    /// Модель предмета «в руке»: та же визуальная часть, но без физики и без
    /// коллайдера, подвешена под камерой. Нужна, чтобы инструмент было видно
    /// справа, когда он выбран в инвентаре.
    public static GameObject CreateViewModel(Transform parent, string modelPrefix, float height)
    {
        var root = new GameObject("ViewModel_" + modelPrefix);
        root.transform.SetParent(parent, false);
        BuildVisual(root.transform, modelPrefix, new Vector3(height, height, height), height);
        var visual = root.transform.Find("Visual");

        // Длинная ось модели кладётся вдоль X. У FBX ось может быть любой, и без
        // этого предмет в руке торчит под случайным углом. Вращаем вокруг
        // центра модели (BuildVisual уже отцентровал его по габариту).
        var rs = visual != null
            ? visual.GetComponentsInChildren<Renderer>(true)
            : new Renderer[0];
        if (rs.Length > 0)
        {
            var wb = rs[0].bounds;
            for (var i = 1; i < rs.Length; i++) wb.Encapsulate(rs[i].bounds);

            var lb = new Bounds(root.transform.InverseTransformPoint(wb.center), Vector3.zero);
            for (var xi = 0; xi < 2; xi++)
                for (var yi = 0; yi < 2; yi++)
                    for (var zi = 0; zi < 2; zi++)
                    {
                        var c = new Vector3(
                            xi == 0 ? wb.min.x : wb.max.x,
                            yi == 0 ? wb.min.y : wb.max.y,
                            zi == 0 ? wb.min.z : wb.max.z);
                        lb.Encapsulate(root.transform.InverseTransformPoint(c));
                    }

            var sz = lb.size;
            var best = sz.x;
            var axis = 0;
            if (sz.y > best) { best = sz.y; axis = 1; }
            if (sz.z > best) { best = sz.z; axis = 2; }

            if (axis == 1) visual.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            else if (axis == 2) visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }

        return root;
    }

    /// Копия-визуал для бэкрумса: такой же ящик, но без физики — только
    /// BoxCollider, чтобы на неё можно было встать. Положение и поворот берутся
    /// у исходного блока, чтобы копия стояла ровно так же, как оригинал.
    public static GameObject CreateCopy(Transform parent, Transform src)
    {
        var go = new GameObject("Copy");
        go.transform.SetParent(parent, false);
        if (src != null)
        {
            go.transform.position = src.position;
            go.transform.rotation = src.rotation;
        }

        var bc = go.AddComponent<BoxCollider>();
        bc.center = Vector3.zero;
        bc.size = new Vector3(Width, Height, Depth);

        BuildVisual(go.transform, "cabinet", new Vector3(Width, Height, Depth), 0.9f);

        // Повторяем разворот визуала на 180° (если блок уже поворачивали).
        var sv = src != null ? src.Find("Visual") : null;
        if (sv != null)
        {
            var cv = go.transform.Find("Visual");
            if (cv != null) cv.localRotation = sv.localRotation;
        }
        return go;
    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _cols = GetComponentsInChildren<Collider>(true);

        // Запечённые в сцене блоки держат ссылку на меш cabinet_model.fbx.
        // Файл убран из Assets в _removed_models, поэтому меш стал null и блок
        // был невидимым (коллайдер при этом работал). Пересобираем визуал
        // процедурным ящиком — так блок снова видно во всех комнатах.
        var v = transform.Find("Visual");
        if (v != null && !HasVisibleMesh(v))
        {
            v.gameObject.SetActive(false);
            v.SetParent(null, false);
            Destroy(v.gameObject);
            v = null;
        }
        if (v == null) BuildVisual(transform, "cabinet", new Vector3(Width, Height, Depth), Height);
        _visual = transform.Find("Visual");

        // Страховка от потери: если блок провалится за карту — вернём в центр
        // комнаты. Ставим и на блоки, созданные кодом, и на запечённые в сцене.
        if (GetComponent<FallGuard>() == null) gameObject.AddComponent<FallGuard>();

        if (!All.Contains(this)) All.Add(this);
    }

    /// Есть ли в ветке хоть один реально отрисованный меш. Нужно, чтобы отличить
    /// нормальный визуал от «битого»: после удаления FBX-модели ссылки в сцене
    /// становятся null, и объект рисуется пустым.
    private static bool HasVisibleMesh(Transform root)
    {
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (var i = 0; i < filters.Length; i++)
        {
            var m = filters[i].sharedMesh;
            if (m != null && m.vertexCount > 0) return true;
        }
        return false;
    }

    private void OnDestroy()
    {
        All.Remove(this);
    }

    /// Разворачивает визуал блока на 180°, когда он в руках: так лицевая
    /// сторона смотрит на игрока. Поворот НЕ откатывается при отпускании —
    /// блок должен остаться ровно в том виде, в каком его поставили.
    private void SetHeldLook(bool held)
    {
        if (!held || _visual == null) return;
        _visual.localRotation = Quaternion.Euler(0f, 180f, 0f);
    }

    /// Переносит на внешний объект положение, поворот оболочки и разворот
    /// визуала, чтобы копия в бэкрумсе стояла ровно так же, как блок в
    /// реальной комнате (в т. ч. при штабелировании друг на друга).
    public void CopyLookTo(Transform target)
    {
        if (target == null) return;
        target.position = transform.position;
        target.rotation = transform.rotation;
        var tv = target.Find("Visual");
        if (tv != null) tv.localRotation = _visual != null ? _visual.localRotation : Quaternion.identity;
    }

    /// Можно ли взять блок: он должен быть в пределах досягаемости. Точность
    /// наведения теперь обеспечивает луч из камеры в PlayerInteractor — здесь
    /// оставляем только проверку дистанции, иначе пришлось бы дублировать
    /// критерий «смотрю именно на него» в двух местах.
    public bool CanPickup(PlayerController player)
    {
        if (Carried) return false;
        if (PickupOnCooldown) return false;
        var cam = player != null ? player.Cam : null;
        if (cam == null) return false;

        var d = transform.position - cam.transform.position;
        if (d.magnitude > PickupRange) return false;
        return true;
    }

    /// Принадлежит ли этот коллайдер данному блоку (нужно для проверки
    /// попадания луча из камеры).
    ///
    /// Сравниваем ТОЛЬКО точные коллайдеры блока. Раньше здесь был запасной
    /// путь «корень тот же» — и он ломал выбор: блоки лежат под корнем
    /// комнаты, поэтому под это условие попадал любой объект комнаты (другой
    /// ящик, стена, обстановка). Из-за этого брался первый блок в массиве, а
    /// не тот, на который наведён прицел.
    public bool ContainsCollider(Collider c)
    {
        if (c == null || _cols == null) return false;
        for (var i = 0; i < _cols.Length; i++)
            if (_cols[i] == c) return true;
        return false;
    }

    /// Взять блок: он должен быть в пределах досягаемости и примерно в центре
    /// взгляда.
    public bool TryPickup(PlayerController player)
    {
        if (!CanPickup(player)) return false;

        // Стоя на тумбе, взять её нельзя: иначе она поднималась к камере
        // вместе с игроком и он «летал» на ней, просто глядя вверх.
        if (PlayerStandingOn(player))
        {
            if (GameBootstrap.I != null)
                GameBootstrap.I.Toast("Сойди с тумбы, чтобы взять её.", 2f);
            return false;
        }

        Carried = true;
        NotePickup();
        _grabAt = Time.time;
        _hold = player.Cam.transform;
        _playerCc = player.GetComponent<CharacterController>();
        _holdInit = false;                 // «рука» появится в точке блока
        SetHeldLook(true);
        if (Sfx.I != null) Sfx.I.Pickup();

        _rb.isKinematic = true;           // см. FixedUpdate: без этого дрожит
        _rb.detectCollisions = true;
        _rb.useGravity = false;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
        _rb.maxDepenetrationVelocity = 8f;

        // В руках блок не должен толкать/блокировать самого игрока, но со
        // стенами и прочими предметами сталкивается как обычно.
        SetPlayerCollision(false);

        // Пока блок в руках, его коллайдеры — триггеры. CharacterController
        // НЕ слушает Physics.IgnoreCollision, поэтому раньше на несомую
        // тумбу можно было запрыгнуть/встать, проверка земли лучом считала
        // её полом, и взгляд вверх поднимал тумбу вместе с игроком — полёт.
        // Триггер не держит игрока и не виден лучам (QueryTriggerInteraction
        // .Ignore), а от стен блок по-прежнему отталкивают AvoidObstacle и
        // Depenetrate — они считают геометрию сами.
        SetCarriedTrigger(true);
        return true;
    }

    /// Бросить блок вперёд. Пока он летит — он обычный физический объект.
    public void Throw(PlayerController player)
    {
        if (!Carried) return;
        var fwd = _hold != null ? _hold.forward : player.transform.forward;
        Release();
        _rb.linearVelocity = fwd * ThrowSpeed + Vector3.up * ThrowUp;
        _rb.angularVelocity = Random.insideUnitSphere * 4f;
        if (Sfx.I != null) Sfx.I.Throw();
    }

    /// Аккуратно положить блок на месте (E, когда он уже в руках).
    public void Drop(PlayerController player)
    {
        if (!Carried) return;
        var fwd = _hold != null ? _hold.forward : player.transform.forward;
        Release();
        _rb.linearVelocity = fwd * 1.2f;
        if (Sfx.I != null) Sfx.I.Place();
    }

    private void Release()
    {
        Carried = false;
        HasBeenPlaced = true;
        _holdInit = false;
        // Снова обычный твёрдый предмет — на него можно встать и поставить
        // другой блок, как раньше.
        SetCarriedTrigger(false);
        SetPlayerCollision(true);
        // Задержка перед следующим взятием: «выбросил — сразу взял» больше
        // не работает, при обычной игре пауза не чувствуется.
        NotePickup();
        // Возвращаем тело в физику: дальше оно падает, стоит и может быть
        // поставлено как обычный предмет.
        _rb.isKinematic = false;
        _rb.useGravity = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    private static readonly RaycastHit[] _carryHits = new RaycastHit[8];

    /// Держит блок перед камерой.
    ///
    /// Раньше здесь стояла П-регуляция по скорости (velocity = смещение * K) с
    /// жёстким ограничителем. Она без демпфирования всегда проскакивала мимо
    /// цели и раскачивалась, а тело оставалось динамическим, поэтому солвер
    /// каждую физическую итерацию дрался с задаваемой скоростью — отсюда
    /// дрожание при ходьбе.
    ///
    /// Теперь: тело на время переноски кинематическое (его не двигают контакты),
    /// цель сглаживается экспоненциальным фильтром, и перенос идёт через
    /// MovePosition. Получается плавное «ведение в руке» с лёгким
    /// запаздыванием, как в Hello Neighbor.
    private void FixedUpdate()
    {
        if (!Carried || _hold == null) return;

        var dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        // Настоящая цель: перед камерой и немного ниже её уровня.
        var target = _hold.position + _hold.forward * HoldDistance - _hold.up * 0.25f;

        // Кинематическое тело не останавливается стенами, поэтому сами
        // подтягиваем блок ближе, если между камерой и точкой есть препятствие.
        target = AvoidObstacle(_hold.position, target);

        // В момент подъёма «рука» появляется в точке блока — он не телепортируется,
        // а плавно поднимается из той позы, в которой его взяли.
        if (!_holdInit)
        {
            _holdPos = transform.position;
            _holdRot = transform.rotation;
            _holdInit = true;
        }

        // Экспоненциальное сглаживание: k = 1 - e^(-rate*dt) — не зависит от
        // частоты физики, поэтому нет рывков при просадке кадров.
        var kPos = 1f - Mathf.Exp(-HoldFollow * dt);
        _holdPos = Vector3.Lerp(_holdPos, target, kPos);

        var kRot = 1f - Mathf.Exp(-HoldTurn * dt);
        _holdRot = Quaternion.Slerp(_holdRot, Quaternion.LookRotation(_hold.forward, Vector3.up), kRot);

        // Кинематическое тело MovePosition ведёт сквозь стены: солвер его не
        // толкает. Поэтому цель сначала выталкиваем из геометрии, и только
        // потом переносим — иначе блок проходит сквозь стены и проём.
        _holdPos = Depenetrate(_holdPos, _holdRot);

        _rb.MovePosition(_holdPos);
        _rb.MoveRotation(_holdRot);
    }

    private static readonly Collider[] _overlaps = new Collider[16];

    /// Выталкивает коробку блока из стен и других статических объектов.
    ///
    /// Считаем по габариту самого блока (чуть меньше, чтобы он не «залипал»
    /// на стыках), и возвращаем уже исправленную позицию. Работаем с целевой
    /// точкой, а не с текущей, — тогда перенос сразу идёт в свободное место.
    private Vector3 Depenetrate(Vector3 pos, Quaternion rot)
    {
        var bc = GetComponent<BoxCollider>();
        if (bc == null) return pos;

        var half = _size * 0.5f * 0.94f;
        var playerRoot = _playerCc != null ? _playerCc.transform.root : null;

        for (var iter = 0; iter < 4; iter++)
        {
            var n = Physics.OverlapBoxNonAlloc(pos, half, _overlaps, rot,
                ~0, QueryTriggerInteraction.Ignore);
            var moved = false;

            for (var i = 0; i < n; i++)
            {
                var other = _overlaps[i];
                if (other == null) continue;
                if (IsOwnCollider(other)) continue;
                if (playerRoot != null && other.transform.root == playerRoot) continue;

                Vector3 push;
                float depth;
                if (Physics.ComputePenetration(bc, pos, rot,
                    other, other.transform.position, other.transform.rotation, out push, out depth))
                {
                    pos += push * depth;
                    moved = true;
                }
            }

            if (!moved) break;
        }

        return pos;
    }

    /// Если между камерой и целью есть стена, подтягивает цель ближе к камере,
    /// чтобы блок не уезжал в стену и не «нырял» в неё.
    private Vector3 AvoidObstacle(Vector3 from, Vector3 to)
    {
        var delta = to - from;
        var dist = delta.magnitude;
        if (dist < 0.01f) return to;

        var dir = delta / dist;
        // Стартуем чуть впереди камеры: сама камера внутри капсулы игрока.
        var origin = from + dir * 0.3f;
        var maxDist = dist - 0.3f;
        if (maxDist <= 0f) return to;

        var n = Physics.SphereCastNonAlloc(origin, HoldProbeRadius, dir, _carryHits, maxDist,
            ~0, QueryTriggerInteraction.Ignore);

        var nearest = maxDist;
        var playerRoot = _playerCc != null ? _playerCc.transform.root : null;
        for (var i = 0; i < n; i++)
        {
            var col = _carryHits[i].collider;
            if (col == null) continue;
            // Собственное тело игрока игнорируем — иначе блок прилипнет к камере.
            if (playerRoot != null && col.transform.root == playerRoot) continue;
            // И обязательно — сам переносимый блок: он всегда висит прямо перед
            // камерой, и без этой проверки он находил сам себя и подтягивал
            // цель к минимуму. Из-за этого HoldDistance не имел никакого
            // эффекта и блок всегда оказывался вплотную к экрану.
            if (IsOwnCollider(col)) continue;
            if (_carryHits[i].distance < nearest) nearest = _carryHits[i].distance;
        }

        if (nearest >= maxDist) return to;

        // Нижняя граница — не меньше MinHoldDistance, иначе блок вжимается в
        // камеру и закрывает весь экран.
        return from + dir * Mathf.Max(MinHoldDistance, nearest);
    }

    /// Принадлежит ли коллайдер самому блоку.
    private bool IsOwnCollider(Collider c)
    {
        if (c == null || _cols == null) return false;
        for (var i = 0; i < _cols.Length; i++)
            if (_cols[i] == c) return true;
        return false;
    }

    /// Включить/выключить триггерность коллайдеров на время переноски
    /// (см. TryPickup: иначе на несомой тумбе можно стоять и летать).
    private void SetCarriedTrigger(bool on)
    {
        if (_cols == null) return;
        for (var i = 0; i < _cols.Length; i++)
            if (_cols[i] != null) _cols[i].isTrigger = on;
    }

    /// Стоит ли игрок ногами на этом предмете (или вплотную над ним).
    private bool PlayerStandingOn(PlayerController player)
    {
        if (player == null) return false;
        var bc = GetComponent<BoxCollider>();
        if (bc == null) return false;
        var b = bc.bounds;
        var feet = player.transform.position;
        // Ноги на уровне верха тумбы (с запасом на шаг/прыжок вплотную)
        // и в её footprint, расширенном на радиус капсулы.
        if (feet.y < b.max.y - 0.35f || feet.y > b.max.y + 0.6f) return false;
        return feet.x > b.min.x - 0.3f && feet.x < b.max.x + 0.3f
            && feet.z > b.min.z - 0.3f && feet.z < b.max.z + 0.3f;
    }

    private void SetPlayerCollision(bool on)
    {
        if (_playerCc == null || _cols == null) return;
        for (var i = 0; i < _cols.Length; i++)
            if (_cols[i] != null) Physics.IgnoreCollision(_cols[i], _playerCc, !on);
    }

    /// true, если игрок только что взял блок — в этот же кадр бросать нельзя,
    /// иначе то же нажатие ЛКМ/E сразу его выпустит.
    public bool JustGrabbed
    {
        get { return Time.time - _grabAt < 0.15f; }
    }

    /// Только для автотеста: поставить блок в точку без взятия в руки.
    public void ForcePlace(Transform roomRoot, Vector3 pos)
    {
        Carried = false;
        HasBeenPlaced = true;
        SetCarriedTrigger(false);
        transform.SetParent(roomRoot, true);
        transform.position = new Vector3(pos.x, Height * 0.5f, pos.z);
        transform.rotation = Quaternion.identity;
        SetPlayerCollision(true);
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.detectCollisions = true;
        _rb.useGravity = true;
        _rb.isKinematic = false;
        _rb.linearVelocity = Vector3.zero;
        _rb.angularVelocity = Vector3.zero;
    }
}
