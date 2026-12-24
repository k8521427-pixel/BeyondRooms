using UnityEngine;

/// Виртуальное управление для телефона (Android) и тестовый режим на ПК.
///
/// Раскладка:
///  - слева внизу — джойстик движения: видимая база (круг) + палочка.
///    Тянешь палочку влево/вправо — движение боком, назад — от игрока,
///    вперёд — вперёд. Отпустил — она возвращается в центр.
///  - рядом с джойстиком, сбоку — большая кнопка «ВЗЯТЬ» (E).
///  - справа внизу — прыжок, бросок; над прыжком — присед.
///  - правая половина экрана (свободная от кнопок) — свайп для обзора.
///
/// На ПК мобильный слой включается клавишей Y (мышь работает как палец).
public class MobileInput : MonoBehaviour
{
    // Сигналы для остальных систем.
    public float MoveX;
    public float MoveZ;
    public bool Jump;
    public float LookDX;             // виртуальные «пиксели мыши» по X за кадр
    public float LookDY;             // по Y
    public bool Interact;            // E
    public bool Throw;               // ЛКМ
    public bool Crouch;              // присед (на ПК — Ctrl)
    public bool Point;               // кнопка «ТОЧКА» в режиме постройки
    public bool DestroyHit;          // кнопка «РАЗБИТЬ» — удар молотком по доске
    public bool Sprint;              // кнопка бега (удержание)
    public bool FlashlightToggle;    // импульс кнопки фонарика

    /// Принудительно показать мобильный интерфейс на ПК для теста (клавиша Y).
    public bool ForceShow;

    private const float StickGrab = 2.0f;    // во сколько радиусов базы ловим палец
    private const float DeadZone = 0.12f;    // мёртвая зона

    // Радиусы джойстика считаются под экран в ComputeLayout: на телефоне
    // с маленьким экраном фиксированные 80 px оказывались великоваты.
    private float _stickRadius = 80f;
    private float _stickKnob = 34f;

    /// Ключ сохранения размера экранных кнопок.
    private const string KeyBtnSize = "hud_btn_size";

    /// Множитель размера кнопок и джойстика. 1 — размер под экран по
    /// умолчанию, меньше — компактнее, больше — крупнее. Базовый размер
    /// в ComputeLayout увеличен на 25%: прежний максимум ползунка (100%
    /// на подписи) оказался мелким, теперь он даёт комфортные ~125%.
    public static float ButtonScale
    {
        get
        {
            if (!PlayerPrefs.HasKey(KeyBtnSize)) PlayerPrefs.SetFloat(KeyBtnSize, 1f);
            return Mathf.Clamp(PlayerPrefs.GetFloat(KeyBtnSize, 1f), 0.7f, 1.6f);
        }
    }

    /// Применить новый размер кнопок (из SettingsUI).
    public static void SetButtonScale(float v)
    {
        PlayerPrefs.SetFloat(KeyBtnSize, Mathf.Clamp(v, 0.7f, 1.6f));
        PlayerPrefs.Save();
        _layoutDirty = true;
    }

    /// Раскладку нужно пересчитать: сменился размер кнопок в настройках.
    private static bool _layoutDirty;

    // Джойстик (позиция базы в пикселях, экранные координаты сверху вниз).
    private Vector2 _joyBase;
    private Vector2 _joyKnob;
    private int _joyFinger = -1;
    private bool _joyMouse;

    // Обзор (свайп правой половиной).
    private int _lookFinger = -1;
    private bool _lookMouse;
    private Vector2 _lookLast;
    private Vector2 _lookAcc;

    // Кнопки: две составные + «ТОЧКА» в режиме постройки + «РАЗБИТЬ».
    private Rect _actionR, _jumpR, _pointR, _destroyR, _runR, _flashR;
    private int _runFinger = -1;
    private bool _flashPulse;

    // Кнопка «РАЗБИТЬ»: появляется, только когда в руках молоток и прицел
    // на доске. Каждое нажатие — один удар.
    private int _destroyFinger = -1;
    private bool _destroyPulse;

    /// Порог «тап против удержания», секунды. Меньше — легко случайно
    /// превратить тап в удержание, больше — кнопка кажется «тугой».
    private const float HoldThreshold = 0.22f;

    // Кнопка «ВЗЯТЬ / ПОСТАВИТЬ / КИНУТЬ» (одна на три действия).
    private int _actionFinger = -1;
    private float _actionDownAt;

    // Кнопка «ПРЫЖОК / ПРИСЕД» (одна на два действия).
    private int _jcFinger = -1;
    private float _jcDownAt;

    private bool _crouchHeld;       // присед активен, пока держим
    private bool _jumpPulse;        // прыжок — импульс на один кадр

    private bool _pickupDone, _throwDone, _pointDone;

    public bool Active
    {
        get { return Application.isMobilePlatform || ForceShow; }
    }

    /// Кнопки управления — только в самой игре: не в 3D-меню/лобби,
    /// не на паузе/в настройках/админке и не в редакторе карты.
    /// В прогулке по своей карте (MapEditor.IsPlaying) кнопки нужны.
    /// В меню ввод тоже не читаем, иначе невидимый слой перехватывает
    /// касания и кнопки меню не нажимаются.
    public bool GameplayVisible
    {
        get
        {
            return Active && !PauseMenuController.MenuOpen
                && !PauseMenuController.IsPaused
                && !(MapEditor.IsOpen && !MapEditor.IsPlaying);
        }
    }

    // Один экземпляр на игру: второй набор кнопок поверх первого —
    // двоение интерфейса на телефоне.
    private static MobileInput _instance;

    private void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(this); return; }
        _instance = this;
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void Start()
    {
        ComputeLayout();
        _joyKnob = _joyBase;
        _layoutW = Screen.width;
        _layoutH = Screen.height;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;
    }

    private int _layoutW;
    private int _layoutH;

    // --- Реальные прямоугольники кнопок (экранные координаты, начало сверху) ---
    //
    // Нужны другим системам, чтобы не угадывать раскладку магическими числами.
    // BuildTool раньше считал мёртвую зону сам, ошибался в размерах и молча
    // съедал тапы рядом с джойстиком — из-за этого доска строилась не там.
    public Rect ActionRect { get { return _actionR; } }
    public Rect JumpRect { get { return _jumpR; } }
    public Rect PointRect { get { return _pointR; } }
    public Rect DestroyRect { get { return _destroyR; } }
    public Vector2 JoyCenter { get { return _joyBase; } }
    public float JoyRadius { get { return _stickRadius; } }

    /// Сколько ударов осталось до поломки доски под прицелом (0 — показывать
    /// нечего). Нужно для подписи на кнопке «РАЗБИТЬ».
    private static int AimedBoardHealth(out bool aimed)
    {
        aimed = false;
        var b = GameBootstrap.I;
        if (b == null || b.Player == null || b.Player.Cam == null) return 0;
        if (BuildTool.I == null || !BuildTool.I.HammerInHand) return 0;

        var cam = b.Player.Cam.transform;
        RaycastHit hit;
        if (!Physics.Raycast(cam.position, cam.forward, out hit, 4.5f,
                ~0, QueryTriggerInteraction.Ignore)) return 0;
        var board = hit.collider.GetComponentInParent<Board>();
        if (board == null) return 0;
        aimed = true;
        return board.Health;
    }

    /// Доска под прицелом есть — значит, кнопку «РАЗБИТЬ» показываем.
    private static bool DestroyAvailable()
    {
        bool aimed;
        AimedBoardHealth(out aimed);
        return aimed;
    }

    // --- Счётчики срабатываний: только для автотеста (-selftest) ---
    public int TestInteractCount { get; private set; }
    public int TestThrowCount { get; private set; }
    public int TestJumpCount { get; private set; }
    public int TestCrouchFrames { get; private set; }

    public void TestResetCounters()
    {
        TestInteractCount = 0;
        TestThrowCount = 0;
        TestJumpCount = 0;
        TestCrouchFrames = 0;
    }

    /// Синтетическое нажатие/отпускание — чтобы автотест мог проверить
    /// логику «тап против удержания» без реального пальца.
    public void TestBegan(Vector2 guiPos) { OnPointer(999, guiPos, TouchPhase.Began, false); }
    public void TestEnded(Vector2 guiPos) { OnPointer(999, guiPos, TouchPhase.Ended, false); }

    /// Режим постройки включён — рисуем кнопку «ТОЧКА».
    private static bool BuildingNow
    {
        get { return BuildTool.I != null && BuildTool.I.Building; }
    }

    private void ComputeLayout()
    {
        float w = Screen.width, h = Screen.height;

        // Размер кнопки зависит и от экрана, и от ползунка в настройках.
        // За основу берём короткую сторону: в альбомной ориентации это высота,
        // и на приплюснутых экранах кнопка не вылезает за край.
        float side = Mathf.Min(w, h);
        var scale = ButtonScale;
        float btn = side * 0.15f * scale * 1.25f;
        float gap = btn * 0.22f;

        // Раскладка как на референсе пользователя: большой круглый
        // джойстик слева внизу, крупная «рука» справа внизу, бег над ней
        // по диагонали, прыжок/присед левее руки, фонарик над прыжком.
        // Центр экрана остаётся свободным, кнопки не накладываются.
        _stickRadius = btn * 0.78f;
        _stickKnob = btn * 0.34f;
        _joyBase = new Vector2(_stickRadius + gap, h - _stickRadius - gap);

        float action = btn * 1.22f;
        _actionR = new Rect(w - action - gap, h - action - gap, action, action);

        float small = btn * 0.80f;
        // Бег — над рукой и чуть левее, как бегущий человечек на скриншоте.
        _runR = new Rect(w - small - gap * 1.6f, _actionR.y - small - gap * 0.7f, small, small);
        // Прыжок/присед — слева от руки на той же высоте низа.
        _jumpR = new Rect(_actionR.x - small - gap, h - small - gap, small, small);
        // Фонарик — над прыжком, меньше остальных.
        float flash = btn * 0.62f;
        _flashR = new Rect(_jumpR.center.x - flash * 0.5f, _jumpR.y - flash - gap, flash, flash);
        // Точка/разбить — над бегом столбиком справа, не споря с паузой/ADM:
        // они справа сверху, а эти кнопки живут в нижней половине.
        _pointR = new Rect(w - small - gap, _runR.y - small - gap, small, small);
        _destroyR = BuildingNow
            ? new Rect(w - small - gap, _pointR.y - small - gap, small, small)
            : _pointR;
    }

    private void Update()
    {
        // На паузе мобильный ввод не читаем и не рисуем (иначе тачи будут
        // конфликтовать с кнопками uGUI-меню).
        if (PauseMenuController.MenuOpen || PauseMenuController.IsPaused
            || (MapEditor.IsOpen && !MapEditor.IsPlaying))
        {
            ClearAll();
            return;
        }

        // Y — включить/выключить тестовый мобильный интерфейс на ПК.
        if (Input.GetKeyDown(KeyCode.Y))
        {
            ForceShow = !ForceShow;
            Cursor.lockState = ForceShow ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = ForceShow;
            if (!ForceShow) ReleaseJoystick();
        }

        if (!Active)
        {
            ClearAll();
            return;
        }

        _lookAcc = Vector2.zero;

        // Экран мог повернуться/смениться — пересчитываем раскладку кнопок.
        // Флаг _layoutDirty поднимает ползунок «Размер кнопок»: без него
        // новый размер применялся только после поворота экрана.
        if (Screen.width != _layoutW || Screen.height != _layoutH || _layoutDirty)
        {
            _layoutDirty = false;
            ComputeLayout();
            _joyKnob = _joyBase;
            _layoutW = Screen.width;
            _layoutH = Screen.height;
        }

        // --- Тач ---
        // Input.GetTouch даёт координаты с началом внизу, а OnGUI и ComputeLayout
        // работают с началом сверху. Переводим, иначе джойстик «уезжает» вверх
        // и палец его не ловит.
        int count = Input.touchCount;
        for (var i = 0; i < count; i++)
        {
            Touch t = Input.GetTouch(i);
            Vector2 pos = t.position;
            pos.y = Screen.height - pos.y;
            OnPointer(t.fingerId, pos, t.phase, false);
        }

        // --- Мышь в тестовом режиме на ПК ---
        if (!Application.isMobilePlatform && ForceShow && Input.touchCount == 0)
        {
            Vector2 mp = Input.mousePosition;
            mp.y = Screen.height - mp.y;      // мышь снизу вверх -> экранные сверху вниз
            TouchPhase ph = Input.GetMouseButtonDown(0) ? TouchPhase.Began
                : Input.GetMouseButtonUp(0) ? TouchPhase.Ended
                : Input.GetMouseButton(0) ? TouchPhase.Moved
                : TouchPhase.Canceled;
            if (ph != TouchPhase.Canceled) OnPointer(0, mp, ph, true);
        }

        // --- Из жестов в сигналы ---
        // Экранный Y растёт вниз, а «вперёд» — это палец вверх, поэтому знак
        // по вертикали инвертируем: палец вверх = идём вперёд.
        Vector2 v = (_joyKnob - _joyBase) / _stickRadius;
        v.y = -v.y;
        if (v.magnitude < DeadZone) v = Vector2.zero;
        MoveX = v.x;
        MoveZ = v.y;
        LookDX = _lookAcc.x;
        LookDY = -_lookAcc.y;   // экранный Y вниз -> в пиксели мыши вверх

        // --- Удержание кнопок ---
        // Бросок НЕ срабатывает по таймеру: пока палец держит кнопку, предмет
        // остаётся в руках. Решение «тап или удержание» принимается в момент
        // ОТПУСКАНИЯ (см. OnPointer). Так игрок не теряет шкаф случайно,
        // задержав палец на кнопке.
        //
        // Присед — наоборот, нужен непрерывный: включается по таймеру.
        if (_jcFinger >= 0 && Time.unscaledTime - _jcDownAt >= HoldThreshold)
            _crouchHeld = true;

        Jump = _jumpPulse;          // импульс на один кадр
        Interact = _pickupDone;
        Throw = _throwDone;
        Crouch = _crouchHeld;
        Point = _pointDone;
        DestroyHit = _destroyPulse;
        Sprint = _runFinger >= 0;
        FlashlightToggle = _flashPulse;

        // Счётчики только для автотеста: по ним видно, что именно сработало.
        if (_pickupDone) TestInteractCount++;
        if (_throwDone) TestThrowCount++;
        if (_jumpPulse) TestJumpCount++;
        if (_crouchHeld) TestCrouchFrames++;

        _jumpPulse = false;
        _pickupDone = false;
        _throwDone = false;
        _pointDone = false;
        _destroyPulse = false;
        _flashPulse = false;
    }

    /// Общая обработка указателя: один код и для пальца, и для мыши.
    private void OnPointer(int id, Vector2 pos, TouchPhase phase, bool mouse)
    {
        if (phase == TouchPhase.Began)
        {
            // Кнопки.
            if (BuildingNow && _pointR.Contains(pos)) { _pointDone = true; return; }

            // «РАЗБИТЬ»: одно нажатие — один удар по доске под прицелом.
            // Кнопка видна только когда удар реально возможен, но проверяем
            // попадание в прямоугольник всегда: раскладка могла устареть.
            if (DestroyAvailable() && _destroyR.Contains(pos))
            {
                _destroyPulse = true;
                _destroyFinger = id;
                return;
            }

            if (_runR.Contains(pos)) { _runFinger = id; return; }
            if (_flashR.Contains(pos)) { _flashPulse = true; return; }

            // Действие: сразу НЕ срабатываем — надо понять, тап это или
            // удержание. Тап = взять/поставить, удержание = кинуть.
            if (_actionR.Contains(pos))
            {
                _actionFinger = id;
                _actionDownAt = Time.unscaledTime;
                        return;
            }

            // Прыжок/присед: тап = прыжок (по отпусканию), удержание = присед.
            if (_jumpR.Contains(pos))
            {
                _jcFinger = id;
                _jcDownAt = Time.unscaledTime;
                return;
            }

            // Джойстик: он стоит на месте, поэтому тянем только если палец лёг
            // рядом с его базой. Базу не двигаем — иначе она «улетает».
            if (_joyFinger < 0 && Vector2.Distance(pos, _joyBase) < _stickRadius * StickGrab)
            {
                _joyFinger = id;
                _joyMouse = mouse;
                _joyKnob = pos;
                return;
            }

            // Всё остальное — обзор: по пустому месту можно крутить камеру.
            if (_lookFinger < 0)
            {
                _lookFinger = id;
                _lookMouse = mouse;
                _lookLast = pos;
            }
        }
        else if (phase == TouchPhase.Moved || phase == TouchPhase.Stationary)
        {
            if (id == _joyFinger)
            {
                Vector2 d = Vector2.ClampMagnitude(pos - _joyBase, _stickRadius);
                _joyKnob = _joyBase + d;
            }
            else if (id == _lookFinger)
            {
                _lookAcc += pos - _lookLast;
                _lookLast = pos;
            }
        }
        else if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
        {
            if (id == _joyFinger) ReleaseJoystick();
            if (id == _lookFinger) _lookFinger = -1;
            if (id == _destroyFinger) _destroyFinger = -1;
            if (id == _runFinger) _runFinger = -1;

            if (id == _actionFinger)
            {
                // Решение принимается ЗДЕСЬ, по отпусканию:
                //   короткий тап  -> взять / поставить
                //   удержание     -> кинуть (предмет всё это время в руках)
                // Пока палец держит, ничего не выбрасывается — это и просили.
                var held = Time.unscaledTime - _actionDownAt >= HoldThreshold;
                if (held) _throwDone = true;
                else _pickupDone = true;
                _actionFinger = -1;
            }

            if (id == _jcFinger)
            {
                // Отпустили раньше порога — это был тап, значит прыжок.
                var held = Time.unscaledTime - _jcDownAt >= HoldThreshold;
                if (!held) _jumpPulse = true;
                _crouchHeld = false;
                _jcFinger = -1;
            }
        }
    }

    private void ReleaseJoystick()
    {
        _joyFinger = -1;
        _joyKnob = _joyBase;   // база стоит на месте, палочка возвращается в центр
    }

    private void OnDisable()
    {
        ReleaseJoystick();
        _actionFinger = -1;
        _jcFinger = -1;
        _destroyFinger = -1;
        _crouchHeld = false;
        _jumpPulse = false;
        _destroyPulse = false;
        _lookFinger = -1;
        ClearAll();
    }

    // --- Рисуем интерфейс ---
    private void OnGUI()
    {
        if (!GameplayVisible) return;

        DrawJoystick();
        DrawActionButton();
        DrawJumpCrouchButton();
        DrawRunButton();
        DrawFlashButton();
        if (BuildingNow) DrawPointButton(_pointR);
        if (DestroyAvailable()) DrawDestroyButton(_destroyR);
    }

    /// Джойстик: тёмная база, светлый центр и палочка. Тоже в стиле
    /// Hello Neighbor — приглушённые полупрозрачные круги без ярких заливок.
    /// Джойстик как на скриншоте Hello Neighbor: октагон с толстой
    /// обводкой и «палочка» внутри, но полупрозрачный — сквозь него
    /// видно комнату. Палочка плотнее базы, чтобы читалась.
    private void DrawJoystick()
    {
        // Круглое кольцо со стрелками и полупрозрачная палочка, как на
        // скриншоте пользователя.
        DrawTex(_joyBase, _stickRadius, UISprites.Circle(), new Color(0f,0f,0f,0.14f));
        DrawTex(_joyBase, _stickRadius, UISprites.Ring(), new Color(1f,1f,1f,0.55f));
        var sty = GuiStyles.Label(Mathf.RoundToInt(_stickRadius * 0.34f),
            TextAnchor.MiddleCenter, FontStyle.Bold);
        var prev = GUI.color; GUI.color = new Color(1f,1f,1f,0.75f);
        float a = _stickRadius * 0.80f, b = _stickRadius * 0.42f;
        GUI.Label(new Rect(_joyBase.x-b, _joyBase.y-a-b, b*2, b*2), "\u25B2", sty);
        GUI.Label(new Rect(_joyBase.x-b, _joyBase.y+a-b, b*2, b*2), "\u25BC", sty);
        GUI.Label(new Rect(_joyBase.x-a-b, _joyBase.y-b, b*2, b*2), "\u25C0", sty);
        GUI.Label(new Rect(_joyBase.x+a-b, _joyBase.y-b, b*2, b*2), "\u25B6", sty);
        GUI.color = prev;
        DrawTex(_joyKnob, _stickKnob, UISprites.Circle(), new Color(1f,1f,1f,0.22f));
        DrawTex(_joyKnob, _stickKnob, UISprites.Ring(), new Color(1f,1f,1f,0.65f));
    }

    private static void DrawTex(Vector2 center, float radius, Texture2D tex, Color color)
    {
        var prev = GUI.color; GUI.color = color;
        GUI.DrawTexture(new Rect(center.x-radius, center.y-radius, radius*2f, radius*2f), tex);
        GUI.color = prev;
    }

    private static Texture2D OctaTex()
    {
        return UISprites.Octagon();
    }

    private static void DrawOctagon(Vector2 center, float radius, Color color)
    {
        var prev = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(center.x - radius, center.y - radius,
            radius * 2f, radius * 2f), OctaTex());
        GUI.color = prev;
    }

    /// Кнопка: полупрозрачный тёмный октагон, полупрозрачная белая
    /// обводка, плотная белая иконка. При нажатии заливка плотнее и
    /// обводка толще — видно отклик, а комната сквозь кнопку видна.
    private static void DrawNeighborButton(Rect r, Texture2D icon, bool active, string fallback)
    {
        var c = new Vector2(r.center.x, r.center.y);
        var rad = r.height * 0.5f;

        // Круглая полупрозрачная кнопка с белой обводкой, как на референсе.
        DrawTex(c, rad, UISprites.Circle(), active
            ? new Color(0.16f, 0.16f, 0.16f, 0.38f)
            : new Color(0.05f, 0.05f, 0.05f, 0.20f));
        DrawTex(c, rad, UISprites.Ring(), new Color(1f, 1f, 1f, active ? 0.85f : 0.60f));

        if (icon != null)
        {
            var h = r.height * 0.46f;
            var w = h * (icon.width / (float)icon.height);
            var ir = new Rect(c.x - w * 0.5f, c.y - h * 0.5f, w, h);
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.95f);
            GUI.DrawTexture(ir, icon, ScaleMode.ScaleToFit, true);
            GUI.color = prev;
        }
        else if (!string.IsNullOrEmpty(fallback))
        {
            var sty = GuiStyles.Label(Mathf.RoundToInt(rad * 0.34f),
                TextAnchor.MiddleCenter, FontStyle.Bold);
            var prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.95f);
            GUI.Label(r, fallback, sty);
            GUI.color = prev;
        }
    }
    /// Кнопка «ВЗЯТЬ / ПОСТАВИТЬ / КИНУТЬ» — одна на три действия.
    private void DrawActionButton()
    {
        var held = _actionFinger >= 0;
        DrawNeighborButton(_actionR, TakeTex(), held, "ВЗЯТЬ");
    }

    /// Кнопка «ПРЫЖОК / ПРИСЕД» — одна на два действия.
    private void DrawJumpCrouchButton()
    {
        DrawNeighborButton(_jumpR, JumpTex(), _crouchHeld, "A");
    }

    private void DrawRunButton()
    {
        DrawNeighborButton(_runR, RunTex(), _runFinger >= 0, "БЕГ");
    }

    private void DrawFlashButton()
    {
        DrawNeighborButton(_flashR, null, Flashlight.IsOn, "\u2600");
    }

    /// Кнопка «РАЗБИТЬ»: появляется, когда в руках молоток и прицел на доске.
    /// Подпись показывает, сколько ударов осталось, — видно, что нажатие
    /// засчитано, и понятно, что доска не бесконечно прочная.
    private void DrawDestroyButton(Rect r)
    {
        bool aimed;
        var left = AimedBoardHealth(out aimed);
        if (!aimed) return;

        DrawNeighborButton(r, null, _destroyFinger >= 0, "РАЗБИТЬ x" + Mathf.Max(0, left));
    }

    /// Кнопка постановки точки доски: тот же полупрозрачный октагон, что
    /// и остальные, но с белым ромбом внутри — видно, что это «точка».
    private static void DrawPointButton(Rect r)
    {
        var c = new Vector2(r.center.x, r.center.y);
        var rad = r.height * 0.5f;

        DrawOctagon(c, rad, new Color(1f, 1f, 1f, 0.55f));
        DrawOctagon(c, rad * 0.90f, new Color(0.05f, 0.05f, 0.05f, 0.24f));

        // Ромб: повёрнутый на 45° квадрат.
        var s = rad * 0.34f;
        var prevMatrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, c);
        var prev = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, 0.92f);
        GUI.DrawTexture(new Rect(c.x - s * 0.5f, c.y - s * 0.5f, s, s), Texture2D.whiteTexture);
        GUI.color = prev;
        GUI.matrix = prevMatrix;
    }
    private static Texture2D _takeTex;

    private static Texture2D TakeTex()
    {
        if (_takeTex == null) _takeTex = Resources.Load<Texture2D>("UI/hand");
        return _takeTex;
    }

    private static Texture2D _jumpTex;

    private static Texture2D JumpTex()
    {
        if (_jumpTex == null) _jumpTex = Resources.Load<Texture2D>("UI/jump");
        return _jumpTex;
    }

    private static Texture2D _runTex;
    private static Texture2D RunTex()
    {
        if (_runTex == null) _runTex = Resources.Load<Texture2D>("UI/run");
        return _runTex;
    }

    private static Texture2D _crouchTex;

    private static Texture2D CrouchTex()
    {
        if (_crouchTex == null) _crouchTex = Resources.Load<Texture2D>("UI/crouch");
        return _crouchTex;
    }

    private void ClearAll()
    {
        MoveX = 0f; MoveZ = 0f; Jump = false;
        LookDX = 0f; LookDY = 0f;
        Interact = false; Throw = false; Crouch = false;
        DestroyHit = false; Sprint = false; FlashlightToggle = false;
    }
}
