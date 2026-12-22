using UnityEngine;

/// Инвентарь на 4 слота и постройка доски молотком.
///
/// Управление:
///  - слоты 1..4 выбираются цифрами на ПК и тапом по слоту на телефоне;
///  - в слоте 1 лежит молоток: подошёл, нажал [E] (или «ВЗЯТЬ») — молоток
///    ушёл в инвентарь и больше не таскается перед собой;
///  - выбрал слот с молотком — включился режим постройки (повторный тап по
///    этому же слоту или клавиша B выключает его);
///  - тап по миру ставит ТОЧКУ 1, повторный — ТОЧКУ 2, и между ними появляется
///    доска, по которой можно ходить.
///
/// Слоты 2..4 пока пустые — заготовка под остальные инструменты.
public class BuildTool : MonoBehaviour
{
    public static BuildTool I;

    public const int Slots = 4;

    /// Имя предмета в слоте (null — пусто). Слот 1 — молоток.
    private readonly string[] _items = new string[Slots];

    private int _selected = -1;        // выбранный слот, -1 — ничего не выбрано
    private bool _building;            // включён ли режим постройки
    private bool _pointA;              // ждём первую точку (true) или вторую
    private Vector3 _a;
    private Collider _aCol;            // поверхность, по которой ставили точку 1
    private float _hintUntil;

    /// Модель молотка «в руке» — висит справа перед камерой, пока выбран
    /// слот с молотком. Сам молоток в это время убран из мира (лежит в инвентаре).
    private GameObject _view;

    /// Запас досок. Каждая построенная доска тратит одну; пополняется в
    /// админ-меню (Tab). Нужен, чтобы постройка была ресурсом, а не
    /// бесконечным рисованием.
    private static int _planks = 10;

    public static int Planks { get { return _planks; } }

    public static void AddPlanks(int n)
    {
        _planks = Mathf.Max(0, _planks + n);
    }

    /// Кэш подписи «ДОСОК: N»: строка собирается только при изменении запаса,
    /// а не каждый кадр в OnGUI.
    private static string _planksText;
    private static int _planksShown = -1;

    private static string PlanksText()
    {
        if (_planks != _planksShown || _planksText == null)
        {
            _planksShown = _planks;
            _planksText = "ДОСОК: " + _planks;
        }
        return _planksText;
    }

    private static Texture2D _slotTex;

    private static Texture2D SlotTex()
    {
        if (_slotTex == null) _slotTex = Texture2D.whiteTexture;
        return _slotTex;
    }

    /// Белый прямоугольник со скруглёнными углами (альфа-маска).
    ///
    /// IMGUI не умеет 9-slice, поэтому используем одну текстуру и тянем её:
    /// радиус скругляется пропорционально размеру, для слотов это выглядит
    /// ровно. Цвет задаётся через GUI.color — сама текстура белая.
    private static Texture2D _roundTex;

    private static Texture2D RoundedTex()
    {
        if (_roundTex != null) return _roundTex;

        const int n = 64;
        const float rad = 15f;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp;
        t.filterMode = FilterMode.Bilinear;

        for (var y = 0; y < n; y++)
        for (var x = 0; x < n; x++)
        {
            // Расстояние до ближайшего углового центра.
            var dx = Mathf.Max(rad - (x + 0.5f), (x + 0.5f) - (n - rad), 0f);
            var dy = Mathf.Max(rad - (y + 0.5f), (y + 0.5f) - (n - rad), 0f);
            var d = Mathf.Sqrt(dx * dx + dy * dy);
            var a = Mathf.Clamp01(rad - d + 0.5f);
            t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }

        t.Apply();
        _roundTex = t;
        return _roundTex;
    }

    /// Плашка слота: скруглённая, БЕЗ цвета — только оттенки серого.
    /// Жёлтый акцент убран, цифры убраны.
    private static void DrawSlotPanel(Rect r, bool selected, bool filled)
    {
        // Выбранный — чуть светлее и плотнее; пустой — темнее и прозрачнее.
        var body = selected
            ? new Color(0.16f, 0.16f, 0.17f, 0.80f)
            : new Color(0.08f, 0.08f, 0.09f, filled ? 0.58f : 0.34f);

        var border = selected
            ? new Color(0.92f, 0.92f, 0.94f, 0.55f)
            : new Color(0.85f, 0.85f, 0.88f, 0.16f);

        DrawPlate(r, body, border);
    }

    /// Скруглённая плашка с обводкой. Обводка — вторая плашка чуть больше,
    /// поэтому углы тоже скруглены (четыре полосы давали прямые углы).
    private static void DrawPlate(Rect r, Color body, Color border)
    {
        var prev = GUI.color;

        GUI.color = border;
        GUI.DrawTexture(r, RoundedTex());

        var t = Mathf.Max(1f, r.height * 0.022f);
        GUI.color = body;
        GUI.DrawTexture(new Rect(r.x + t, r.y + t,
            Mathf.Max(1f, r.width - t * 2f), Mathf.Max(1f, r.height - t * 2f)), RoundedTex());

        GUI.color = prev;
    }
    private void Awake()
    {
        I = this;
    }

    // --- Раскладка слотов (экранные координаты, начало сверху) ---

    /// Слоты — ряд по центру снизу, как в Hello Neighbor.
    ///
    /// Слева внизу джойстик, справа кнопки — центр снизу свободен, и ряд
    /// не перекрывает ни то, ни другое.
    private static Rect SlotRect(int i)
    {
        float s = Mathf.Clamp(Screen.height * 0.085f * GuiStyles.UiScale(), 52f, 110f * GuiStyles.UiScale());
        float gap = s * 0.16f;
        float rowW = Slots * s + (Slots - 1) * gap;
        float x0 = (Screen.width - rowW) * 0.5f;
        float y = Screen.height - s - Mathf.Clamp(Screen.height * 0.035f, 10f, 40f);
        return new Rect(x0 + i * (s + gap), y, s, s);
    }

    /// Границы всего ряда слотов. Нужны HUD: сердца рисуются под инвентарём,
    /// а не в своём углу, чтобы не спорить с ним за место.
    public static Rect SlotsBounds()
    {
        var first = SlotRect(0);
        var last = SlotRect(Slots - 1);
        return new Rect(first.x, first.y, last.xMax - first.x, first.height);
    }

    public int Selected { get { return _selected; } }

    /// Включён ли режим постройки (нужен мобильной кнопке «ТОЧКА»).
    public bool Building { get { return _building; } }

    /// true — ждём первую точку, false — вторую.
    public bool AwaitingFirst { get { return _pointA; } }

    /// Поставить точку по прицелу. Вызывается мобильной кнопкой «ТОЧКА»,
    /// чтобы не тапать по экрану и не крутить камеру случайно.
    public void PlacePointFromButton()
    {
        var b = GameBootstrap.I;
        if (!_building || b == null || b.Player == null || b.Player.Cam == null) return;
        PlacePoint(b);
    }

    // --- Взятие предмета ---

    /// Вызывается из PlayerInteractor, когда игрок подбирает инструмент.
    public void TakeHammer(Cabinet hammer)
    {
        _items[0] = "hammer";
        if (hammer != null) hammer.gameObject.SetActive(false);
        // Сразу берём молоток в руку: модель появляется справа, а слот 1
        // становится активным. Режим постройки при этом включается — так
        // работать удобнее, чем отдельно нажимать на слот.
        SelectSlot(GameBootstrap.I, 0);
        ShowHint(_planks > 0
            ? "Молоток в руке (слот 1). Досок: " + _planks + ". " + PointAction + "."
            : "Молоток в руке (слот 1), но досок нет: выдай их в админ-меню (Tab).", 6f);
    }

    private bool HasHammer { get { return _items[0] != null; } }

    /// Молоток в руках (выбран слот 1 и предмет есть). По этому признаку
    /// мобильный HUD решает, показывать ли кнопку «РАЗБИТЬ».
    public bool HammerInHand { get { return Selected == 0 && HasHammer; } }

    /// Только для автотеста: видна ли модель предмета в руке.
    public bool ViewVisible { get { return _view != null; } }

    /// Только для автотеста: выбрать слот по индексу (0..3).
    public void SelectSlotForTest(int index)
    {
        var b = GameBootstrap.I;
        if (b != null) SelectSlot(b, index);
    }

    /// Выдать молоток из админ-панели.
    ///
    /// В отличие от `TakeHammer`, мировой предмет не нужен: молоток просто
    /// появляется в слоте 1 и сразу берётся в руку. Нужно, когда игрок потерял
    /// молоток в комнате или начинает с середины.
    public void GrantHammer()
    {
        _items[0] = "hammer";
        var b = GameBootstrap.I;
        if (b != null) SelectSlot(b, 0);
        ShowHint("Молоток выдан. Досок: " + _planks, 4f);
    }

    /// Как поставить точку: на телефоне — кнопкой «ТОЧКА», на ПК — ЛКМ.
    private static string PointAction
    {
        get { return Application.isMobilePlatform ? "нажми «ТОЧКА»" : "тапни по миру"; }
    }

    private void ShowHint(string msg, float dur)
    {
        if (GameBootstrap.I != null) GameBootstrap.I.Toast(msg, dur);
        else Debug.Log(msg);
        _hintUntil = Time.time + dur;
    }

    // --- Ввод ---

    private void Update()
    {
        var b = GameBootstrap.I;
        if (b == null || b.State != GameBootstrap.Phase.Play || PauseMenuController.IsPaused)
        {
            if (_building) CancelBuild();
            return;
        }

        bool slotTap = false;
        int tapped = -1;

        // Цифры 1..4 — выбор слота на ПК.
        if (!Application.isMobilePlatform)
        {
            for (var k = 0; k < Slots; k++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + k)) SelectSlot(b, k);

            // B — выключить режим постройки.
            if (Input.GetKeyDown(KeyCode.B) && _building) CancelBuild();
        }

        // Тап/клик по слоту (общий код для мыши и пальца).
        if (HasHammer)
        {
            Vector2 pt;
            bool down;
            if (!Application.isMobilePlatform)
            {
                down = Input.GetMouseButtonDown(0);
                var mp = Input.mousePosition;
                pt = new Vector2(mp.x, Screen.height - mp.y);
            }
            else
            {
                down = false;
                pt = Vector2.zero;
                for (var i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.phase != TouchPhase.Began) continue;
                    pt = new Vector2(t.position.x, Screen.height - t.position.y);
                    down = true;
                    break;
                }
            }

            if (down)
            {
                for (var k = 0; k < Slots; k++)
                {
                    if (!SlotRect(k).Contains(pt)) continue;
                    tapped = k;
                    slotTap = true;
                    break;
                }
            }
        }

        if (tapped >= 0) SelectSlot(b, tapped);

        // --- Удар молотком по доске: ПКМ на ПК, кнопка «РАЗБИТЬ» на телефоне ---
        if (HasHammer)
        {
            bool hitPress;
            if (!Application.isMobilePlatform)
            {
                hitPress = Input.GetMouseButtonDown(1);
            }
            else
            {
                // На телефоне удар делает отдельная кнопка «РАЗБИТЬ». Она
                // появляется только когда прицел на доске, поэтому промах
                // по экрану больше не считается ударом.
                var mi = b.Player != null ? b.Player.GetComponent<MobileInput>() : null;
                hitPress = mi != null && mi.Active && mi.DestroyHit;
            }

            if (hitPress) HitAimedBoard(b);
        }

        // --- Точки доски (только в режиме постройки) ---
        if (_building)
        {
            bool click = false;

            if (Application.isMobilePlatform)
            {
                // На телефоне точку ставит ОТДЕЛЬНАЯ кнопка «ТОЧКА», а не тап
                // по экрану: иначе любой свайп обзора или промах по кнопке
                // строил доску не там.
                var mi = b.Player != null ? b.Player.GetComponent<MobileInput>() : null;
                click = mi != null && mi.Active && mi.Point;
            }
            else if (!slotTap)
            {
                click = Input.GetMouseButtonDown(0);
            }

            if (click && b.Player != null && b.Player.Cam != null) PlacePoint(b);
        }
    }

    /// Удар по доске, на которую смотрит игрок. Три удара — доска ломается,
    /// и всё, что на ней стояло, падает.
    private static void HitAimedBoard(GameBootstrap b)
    {
        if (b == null || b.Player == null || b.Player.Cam == null) return;
        var cam = b.Player.Cam;

        RaycastHit hit;
        if (!Physics.Raycast(cam.transform.position, cam.transform.forward, out hit, 4.5f,
                ~0, QueryTriggerInteraction.Ignore))
            return;

        var board = hit.collider.GetComponentInParent<Board>();
        if (board == null)
        {
            if (Sfx.I != null) Sfx.I.Deny();
            return;
        }

        var broke = board.Hit(hit.point);
        if (GameBootstrap.I == null) return;
        GameBootstrap.I.Toast(broke
            ? "Доска сломана."
            : "Удар. Осталось: " + board.Health, 1.8f);
    }

    /// Выбор слота: тот же слот — переключает режим постройки, другой — просто
    /// выбирается (и включает постройку, если предмет есть).
    private void SelectSlot(GameBootstrap b, int index)
    {
        if (index < 0 || index >= Slots) return;
        var item = _items[index];
        if (item == null)
        {
            _selected = index;
            if (_building) CancelBuild();
            // Обязательно: предмет в руке должен ИСЧЕЗНУТЬ при переходе на
            // пустой слот. Раньше здесь стоял early-return без RefreshView,
            // и молоток продолжал висеть перед камерой.
            RefreshView();

            return;
        }

        if (_selected == index && _building)
        {
            CancelBuild();
            RefreshView();
            ShowHint("Постройка выключена.", 2.5f);
            return;
        }

        _selected = index;
        _pointA = true;
        RefreshView();

        if (item == "hammer")
        {
            _building = true;
            ShowHint("Строю доску: " + PointAction + ".", 5f);
        }
    }

    /// Показывает/прячет модель молотка в руке справа. Видна только когда
    /// выбран слот с молотком.
    private void RefreshView()
    {
        var b = GameBootstrap.I;
        var want = _items[_selected] == "hammer" && b != null && b.Player != null && b.Player.Cam != null;

        if (want && _view == null)
        {
            var cam = b.Player.Cam.transform;
            _view = Cabinet.CreateViewModel(cam, "hammer", 0.32f);
            // Правый нижний угол экрана. Длинная ось уже легла вдоль X,
            // поэтому остаётся только лёгкий наклон «в руке».
            _view.transform.localPosition = new Vector3(0.34f, -0.24f, 0.62f);
            // +90° по Y: молоток развёрнут головкой вперёд, а не боком.
            // Прежние -14° оставляли его поперёк экрана.
            _view.transform.localRotation = Quaternion.Euler(0f, 76f, 14f);
        }
        else if (!want && _view != null)
        {
            Destroy(_view);
            _view = null;
        }
    }

    private void CancelBuild()
    {
        _building = false;
        _pointA = true;
        ClearMarker();
    }

    // --- Точки и доска ---

    /// Ставит точку доски ПО ПРИЦЕЛУ.
    ///
    /// Раньше точка бралась из координаты тапа (`ScreenPointToRay(t.position)`),
    /// и доска уезжала в сторону. Причина: тап рядом с джойстиком или кнопкой
    /// проглатывался, вторая точка связывалась со старой первой, и доска
    /// строилась от чужого места. Прицел уже нарисован в центре экрана —
    /// целиться им точнее, и результат больше не зависит от того, куда именно
    /// попал палец. Тап остаётся только подтверждением.
    private void PlacePoint(GameBootstrap b)
    {
        if (_planks <= 0)
        {
            CancelBuild();
            ShowHint("Досок нет — пополни в админ-меню (Tab).", 3f);
            return;
        }

        var cam = b.Player.Cam;
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        Vector3 p;
        Collider pCol = null;
        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 40f, ~0, QueryTriggerInteraction.Ignore))
            p = ray.origin + ray.direction * 6f;
        else
        {
            p = hit.point;
            pCol = hit.collider;
        }

        if (_pointA)
        {
            _a = p;
            _aCol = pCol;
            _pointA = false;
            ShowMarker(p);
            ShowHint("Точка 1 поставлена. Наведись и " + PointAction + ".", 4f);
        }
        else
        {
            var bPos = p;

            // Доска сквозь стену не ставится: точка 1 сохраняется, игрок
            // просто выбирает другую вторую точку, доска не тратится.
            if (!SpawnBoard(b, _a, _aCol, bPos, pCol)) return;

            _pointA = true;
            ClearMarker();

            if (_planks <= 0)
            {
                CancelBuild();
                ShowHint("Досок не осталось — пополни в админ-меню (Tab).", 4f);
            }

        }
    }

    /// Маркер первой точки: маленький яркий куб. Без него не видно, где именно
    /// закреплена точка 1, и любая ошибка выглядит как «доска не там».
    private GameObject _marker;

    private void ShowMarker(Vector3 p)
    {
        ClearMarker();
        _marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _marker.name = "BuildPointMarker";
        _marker.transform.position = p;
        _marker.transform.localScale = Vector3.one * 0.14f;

        var col = _marker.GetComponent<Collider>();
        if (col != null) Destroy(col);

        var r = _marker.GetComponent<MeshRenderer>();
        if (r != null)
        {
            r.sharedMaterial = Greybox.Emissive(new Color(1f, 0.85f, 0.25f), 1.6f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    private void ClearMarker()
    {
        if (_marker != null) Destroy(_marker);
        _marker = null;
    }

    /// Доска строится между двумя точками под ЛЮБЫМ углом: ориентация задаётся
    /// самой линией от точки 1 к точке 2. Ограничение «только плашмя или
    /// только вертикально» было неудобно — доску нужно было ставить так,
    /// как удобно игроку, а не подгонять под два положения.
    private static readonly Collider[] _boardHits = new Collider[16];

    /// Насколько торец доски утапливается в поверхность (м).
    private const float BoardEmbed = 0.06f;

    /// Поворот доски: длина идёт вдоль линии между точками, а широкая сторона
    /// («лицо») разворачивается к игроку. Лежащую на полу доску не крутим —
    /// она должна оставаться плашмя; к игроку разворачиваются только наклонные
    /// и вертикальные доски.
    private static Quaternion BoardRotation(Vector3 axis, Vector3 pos, GameBootstrap b)
    {
        axis = axis.normalized;

        // 0 — ось горизонтальна (доска плашмя), 1 — ось вертикальна (доска стоит).
        var verticality = Mathf.Clamp01((Mathf.Abs(axis.y) - 0.35f) / 0.35f);

        var targetUp = Vector3.up;
        var cam = b != null && b.Player != null ? b.Player.Cam : null;
        if (cam != null && verticality > 0.001f)
        {
            var toPlayer = cam.transform.position - pos;
            if (toPlayer.sqrMagnitude > 0.0001f)
                targetUp = Vector3.Slerp(Vector3.up, toPlayer.normalized, verticality).normalized;
        }

        // Ось толщины (локальный Y) должна смотреть на игрока, но оставаться
        // перпендикулярной длине доски.
        var yDir = targetUp - axis * Vector3.Dot(targetUp, axis);
        if (yDir.sqrMagnitude < 1e-4f) yDir = Vector3.up - axis * axis.y;
        if (yDir.sqrMagnitude < 1e-4f) yDir = Vector3.forward - axis * axis.z;
        yDir.Normalize();

        // Z = X × Y, поэтому локальный X совпадает с осью доски.
        return Quaternion.LookRotation(Vector3.Cross(axis, yDir), yDir);
    }

    private static bool SpawnBoard(GameBootstrap b, Vector3 a, Collider aCol,
        Vector3 bPos, Collider bCol)
    {
        var delta = bPos - a;
        var len = delta.magnitude;
        if (len < 0.4f || len > 14f)
        {
            if (GameBootstrap.I != null) GameBootstrap.I.Toast("Слишком близко или далеко.", 2f);
            return false;
        }

        Transform parent = null;
        var cur = b.Cur;
        if (cur != null) parent = b.InBackrooms ? cur.Back : cur.Real;
        if (parent == null && b.Player != null) parent = b.Player.transform;
        if (parent == null) return false;

        // Длина доски совпадает с линией между точками, поэтому наклон ровно
        // такой, как игрок провёл пальцем.
        var pos = (a + bPos) * 0.5f;
        var rot = BoardRotation(delta.normalized, pos, b);

        // Доска не должна проходить сквозь стены и мебель. Точки ставятся по
        // поверхностям, поэтому торцы законно упираются в стену/пол, а вот
        // середина доски внутри стены — баг (раньше так строили сквозь
        // перегородки). Проверяем саму доску до создания; при отказе доска
        // не тратится и точка 1 остаётся (см. PlacePoint).
        if (BoardPassesThroughWall(a, aCol, bPos, bCol, rot))
        {
            if (GameBootstrap.I != null)
                GameBootstrap.I.Toast("Доска проходит сквозь стену — выбери другую точку.", 2.5f);
            if (Sfx.I != null) Sfx.I.Deny();
            return false;
        }

        // Точки ставятся по поверхности, и торец доски оказывался ровно в
        // плоскости пола/стены — оставалась видимая щель, а опора не
        // засчитывалась. Удлиняем доску на 12 см (по 6 см в каждую сторону),
        // чтобы торцы вошли в поверхность.
        len += BoardEmbed * 2f;

        // Доски не должны сливаться друг с другом. Если новая попадает на уже
        // построенную, она поднимается ровно настолько, чтобы перестать
        // пересекаться, и ложится СВЕРХУ той доски, под которой строишь.
        // Пересечения, которые дешевле развести в сторону, вообще не
        // учитываем: доска не должна взлетать из-за соседней, стоящей рядом.
        var half = new Vector3(len * 0.5f, 0.06f, 0.3f);
        var probe = new GameObject("BoardProbe");
        probe.transform.position = pos;
        probe.transform.rotation = rot;
        var pbc = probe.AddComponent<BoxCollider>();
        pbc.size = new Vector3(len, 0.12f, 0.6f);

        for (var iter = 0; iter < 8; iter++)
        {
            var n = Physics.OverlapBoxNonAlloc(pos, half, _boardHits, rot, ~0, QueryTriggerInteraction.Ignore);
            var lift = 0f;
            for (var i = 0; i < n; i++)
            {
                var o = _boardHits[i];
                if (o == null || o.gameObject.name != "Board") continue;

                Vector3 pdir;
                float depth;
                if (!Physics.ComputePenetration(pbc, pos, rot, o,
                        o.transform.position, o.transform.rotation, out pdir, out depth)) continue;

                // Разводить вверх имеет смысл, только когда это самый дешёвый
                // выход: значит доска стоит НАД пересекаемой, а не сбоку.
                if (pdir.y < 0.5f) continue;
                if (depth > lift) lift = depth;
            }

            if (lift <= 0.0001f) break;
            pos += Vector3.up * (lift + 0.01f);
            probe.transform.position = pos;
        }
        Destroy(probe);

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Board";
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.transform.rotation = rot;
        go.transform.localScale = new Vector3(len, 0.12f, 0.6f);

        var r = go.GetComponent<MeshRenderer>();
        if (r != null)
        {
            // Деревянная доска с процедурной текстурой. Тайлинг считаем по длине
            // доски, поэтому волокна не растягиваются на длинных пролётах.
            r.sharedMaterial = BoardMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        // Растянутая текстура по кубу — приводим UV к метрам, иначе рисунок
        // растягивается пропорционально длине доски.
        Greybox.ApplyBoxUV(go, 0.5f);

        // Доска падает, если под ней нет опоры, и ломается от трёх ударов.
        if (go.GetComponent<Board>() == null) go.AddComponent<Board>();
        // Новая доска, поставленная вплотную к движущейся или несомой
        // конструкции, становится её частью (одно тело).
        var boardComp = go.GetComponent<Board>();
        if (boardComp != null) boardComp.TryJoinNeighbourStructure();

        _planks = Mathf.Max(0, _planks - 1);

        if (Sfx.I != null) Sfx.I.Place();
        return true;
    }

    private static readonly Collider[] _wallProbe = new Collider[16];

    /// Проходит ли будущая доска a→bPos сквозь стену/мебель серединой.
    ///
    /// Идём вдоль оси доски тремя линиями (центр и края по ширине), чуть
    /// приподнявшись над её «лицом» (локальный Y): лежащая на полу доска
    /// тогда не цепляет пол, а доска сквозь стену всё равно оказывается
    /// внутри стены. Участки у торцов не проверяем — там доска законно
    /// упирается в поверхность, по которой ставили точку. Другие доски,
    /// тумбы и игрок препятствием не считаются: на них доска может лежать.
    private static bool BoardPassesThroughWall(Vector3 a, Collider aCol,
        Vector3 bPos, Collider bCol, Quaternion rot)
    {
        var delta = bPos - a;
        var len = delta.magnitude;
        if (len < 0.01f) return false;
        var axis = delta / len;
        var face = rot * Vector3.up;        // нормаль широкой стороны
        var side = rot * Vector3.forward;   // поперёк ширины доски

        // Торцы: доска утапливается в поверхность на BoardEmbed, плюс запас
        // на толщину стены, в которую целились точкой.
        var skip = Mathf.Min(0.3f, len * 0.3f);
        var from = skip;
        var to = len - skip;
        if (to <= from) return false;

        for (var d = from; d <= to; d += 0.08f)
        {
            var center = a + axis * d + face * 0.07f;
            for (var s = -1; s <= 1; s++)
            {
                var p = center + side * (s * 0.22f);
                var n = Physics.OverlapSphereNonAlloc(p, 0.045f, _wallProbe,
                    ~0, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < n; i++)
                {
                    var other = _wallProbe[i];
                    if (other == null || other.isTrigger) continue;
                    // Поверхности самих точек не в счёт: доска законно
                    // упирается в них торцами и может лежать вдоль стены,
                    // по которой ставили обе точки.
                    if (other == aCol || other == bCol) continue;
                    if (other.GetComponentInParent<Board>() != null) continue;
                    if (other.GetComponentInParent<Cabinet>() != null) continue;
                    if (other.GetComponentInParent<PlayerController>() != null) continue;
                    if (other.gameObject.name == "BuildPointMarker") continue;
                    return true;
                }
            }
        }
        return false;
    }

    /// Материал доски. Текстуры wood_* (пользовательские, из wood_table_4k)
    /// лежат в Resources/Textures, доска всегда одинаковая — одного материала
    /// на все хватит.
    private static Material _boardMat;

    private static Material BoardMaterial()
    {
        if (_boardMat != null) return _boardMat;
        _boardMat = Greybox.Textured("wood", 1f, Color.white);
        return _boardMat;
    }

    // --- Рисуем слоты ---

    private void OnGUI()
    {
        if (!HasHammer) return;
        if (GameBootstrap.I == null || GameBootstrap.I.State != GameBootstrap.Phase.Play) return;
        if (PauseMenuController.IsPaused) return;


        for (var i = 0; i < Slots; i++)
        {
            var r = SlotRect(i);
            var sel = _selected == i;
            var filled = _items[i] != null;

            DrawSlotPanel(r, sel, filled);


            if (filled)
            {
                // Иконка-заглушка молотка: головка + рукоять.
                var pad = r.width * 0.26f;
                var headW = r.width * 0.44f;
                var headH = r.height * 0.17f;
                var handleW = r.width * 0.12f;
                var handleH = r.height * 0.40f;

                var prev = GUI.color;
                GUI.color = sel ? new Color(0.98f, 0.93f, 0.80f, 0.98f)
                                : new Color(0.86f, 0.88f, 0.92f, 0.80f);
                GUI.DrawTexture(new Rect(r.x + (r.width - headW) * 0.5f, r.y + pad,
                    headW, headH), SlotTex());
                GUI.DrawTexture(new Rect(r.x + (r.width - handleW) * 0.5f,
                    r.y + pad + headH * 0.55f, handleW, handleH), SlotTex());
                GUI.color = prev;
            }


        }

        // Запас досок — отдельной плиткой справа от ряда слотов.
        var last = SlotRect(Slots - 1);
        var pr = new Rect(last.xMax + last.width * 0.22f, last.y,
            last.width * 1.35f, last.height * 0.46f);
        DrawPlate(pr, new Color(0.08f, 0.08f, 0.09f, 0.45f),
            new Color(0.85f, 0.85f, 0.88f, 0.14f));

        var planksStyle = GuiStyles.Label(
            Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.019f, 12f, 22f)),
            TextAnchor.MiddleCenter, FontStyle.Bold);
        planksStyle.normal.textColor = _planks > 0
            ? new Color(0.90f, 0.90f, 0.92f, 0.95f)
            : new Color(0.72f, 0.72f, 0.74f, 0.95f);
        GUI.Label(pr, PlanksText(), planksStyle);
        // Подсказка по режиму постройки.
        if (_building && Time.time < _hintUntil + 1.5f)
        {
            var hs = GuiStyles.Label(Mathf.RoundToInt(Mathf.Clamp(Screen.height * 0.022f, 14f, 26f)), TextAnchor.MiddleCenter);
            hs.normal.textColor = new Color(1f, 1f, 1f, 0.92f);
            GUI.Label(new Rect(0f, Screen.height * 0.60f, Screen.width, Screen.height * 0.05f),
                _pointA ? "ПЕРВАЯ точка: " + PointAction : "ВТОРАЯ точка: " + PointAction, hs);
        }
    }
}