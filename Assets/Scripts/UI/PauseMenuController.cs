using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Меню паузы и титульный экран. Строит Canvas с сортировкой 100 и всю
/// иерархию кодом, поэтому работает в уже существующей сцене без ручной
/// сборки и конфликтов. По ESC ставит игру на паузу (Time.timeScale = 0) и
/// показывает меню. При запуске сначала показывается титульный экран.
///
/// Иерархия:
///   Canvas (Sort Order 100)
///    ├ TitlePanel          — экран при входе
///    │    ├ StartButton
///    │    ├ TitleSettingsButton
///    │    └ TitleQuitButton
///    ├ PauseMenuPanel
///       ├ ContinueButton
///       ├ SettingsButton
///       ├ QuitButton
///       └ SettingsPanel
///          ├ QualityChoice
///          ├ ResolutionChoice
///          ├ FullscreenToggle
///          ├ VSyncToggle
///          ├ ShadowsChoice
///          ├ AntiAliasingChoice
///          ├ DrawDistanceSlider
///          ├ ShowFpsToggle
///          └ BackButton
public class PauseMenuController : MonoBehaviour
{
    /// Другие скрипты (MobileInput, GameBootstrap) смотрят сюда, чтобы не
    /// рисовать свой UI и не читать ввод, пока игра на паузе.
    public static bool IsPaused;

    /// Текущий экран меню строкой — только для диагностики в логе.
    public string ScreenName { get { return _screen.ToString(); } }

    /// Активна ли панель титульного экрана (диагностика).
    public bool TitleVisible { get { return _titlePanel != null && _titlePanel.activeSelf; } }

    private Canvas _canvas;
    private GameObject _titlePanel;
    private GameObject _pausePanel;
    private GameObject _settingsPanel;
    private GameObject _adminPanel;

    /// Контейнер содержимого админ-панели. Масштабируется целиком под размер
    /// окна, поэтому панель не уезжает за края на маленьком окне.
    private RectTransform _adminContent;
    /// Контейнеры содержимого титульного экрана и паузы. Тоже масштабируются
    /// и сдвигаются под высоту канвы: на телефоне 20:9 канва ниже, чем 720
    /// идеальной вёрстки, и без подгонки заголовок «ПАУЗА» упирался в верхний
    /// край экрана.
    private RectTransform _titleContent;
    private RectTransform _pauseContent;
    /// Коробка настроек в «идеальных» единицах 820×780; под экран её целиком
    /// масштабирует FitSettingsBox().
    private RectTransform _settingsBox;
    /// Вкладки экрана настроек (ГРАФИКА / ЗВУК / ИГРА) и их страницы.
    private GameObject[] _settingsPages;
    private Button[] _settingsTabs;
    /// Размер канвы (в её единицах), под который экраны уже подогнаны.
    /// Сравниваем каждый кадр: так ловим и первую раскладку Canvas (в Awake
    /// rect ещё нулевой), и поворот/растягивание окна.
    private float _fitW;
    private float _fitH;
    private GameObject _mobilePauseButton;
    private GameObject _mobileAdminButton;
    private RectTransform _titleBg;          // фон титульника (кен-бёрнс)
    private float _kbPhase;                  // фаза анимации фона
    // Мобильный титульник-«электрощиток»: сама панель и кнопка «Начать игру»,
    // которая при нажатии сдвигается вправо, как переключатель активации.
    private RectTransform _titleShield;
    private RectTransform _startKnob;        // рычажок-тумблер на кнопке старта
    private Image _startGlow;
    private Image _crackGlow;
    private Button[] _titleButtons;
    private bool _titleAnimating;
    private SettingsUI _settings;
    /// Вывески выхода в мире скрыты, пока открыто меню: их зелёный текст
    /// просвечивал над панелью настроек и выглядел как «вылезающий» за экран.
    private readonly System.Collections.Generic.List<GameObject> _menuHiddenSigns =
        new System.Collections.Generic.List<GameObject>();
    private float _nextSignScan;
    private GraphicsSettingsManager _manager;

    // Строка и слайдер чувствительности мыши. Создаются при постройке меню
    // настроек, а на телефоне скрываются — мыши там нет.
    private Text sensLabel;
    private GameObject sens;

    // То же наоборот: размер экранных кнопок нужен только на телефоне.
    private Text btnLabel;
    private GameObject btnSize;

    // Подпись комнаты и текущий рекорд на паузе — обновляются при открытии.
    private Text _pauseRoom;
    private Text _pauseStats;

    /// Какой экран меню сейчас показан. None — игра идёт.
    private enum MenuScreen { None, Title, Pause, Settings, Admin }

    private MenuScreen _screen = MenuScreen.None;
    private MenuScreen _settingsFrom = MenuScreen.Pause;   // откуда открыли настройки

    /// Один раз пропустить титульный экран. Ставит экран финала при нажатии
    /// «Ещё раз»: игрок уже видел титул и хочет сразу в игру.
    public static bool SkipTitleOnce;

    private void Awake()
    {
        _manager = GetComponent<GraphicsSettingsManager>();
        if (_manager == null) _manager = gameObject.AddComponent<GraphicsSettingsManager>();
        _settings = GetComponent<SettingsUI>();
        if (_settings == null) _settings = gameObject.AddComponent<SettingsUI>();

        BuildCanvas();
        BuildTitlePanel();
        BuildPausePanel();
        BuildSettingsPanel();
        BuildAdminPanel();

        // Счётчик FPS живёт прямо в Canvas паузы, поэтому виден и в игре.
        FpsCounter.Create(_canvas.transform, UIFont());

        // Единый пиксельный шрифт для всего uGUI: Press Start 2P шире обычного,
        // поэтому размеры пропорционально уменьшаем — иначе подписи не влезают.
        ApplyPixelFont();

        // BackButton экрана настроек возвращает к тому экрану, откуда открыли.
        _settings.BackClicked = ShowMainButtons;
        _settings.Wire(_manager);
        _settings.Refresh();

        // Первичная подгонка под канву. В Awake её rect ещё нулевой, поэтому
        // окончательно экраны подгонятся в первом Update, когда размер канвы
        // станет известен.
        FitScreens();

        // Диагностические режимы (-selftest / -uicheck / -shot) стартуют сразу
        // в игре, иначе автопроверки не дойдут до игровых состояний.
        if (DiagnosticRun() || SkipTitleOnce)
        {
            SkipTitleOnce = false;
            SetScreen(MenuScreen.None);
        }
        else SetScreen(MenuScreen.Title);
    }

    /// Запущен ли exe в диагностическом режиме (без титульного экрана).
    private static bool DiagnosticRun()
    {
        var args = System.Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length; i++)
            if (args[i] == "-selftest" || args[i] == "-uicheck" || args[i] == "-shot") return true;
        return false;
    }

    private void Update()
    {
        // TAB — админ-меню выбора уровня (только во время игры).
        if (Input.GetKeyDown(KeyCode.Tab))
        {
            if (_screen == MenuScreen.Admin) SetScreen(MenuScreen.None);
            else if (_screen == MenuScreen.None) SetScreen(MenuScreen.Admin);
            return;
        }

        // ESC (на Android — системная кнопка «Назад») открывает/закрывает паузу.
        if (Input.GetKeyDown(KeyCode.Escape)) TogglePause();

        // Комнаты могут строиться уже при открытом титульном экране —
        // догоняем новые вывески раз в полсекунды.
        if (_screen != MenuScreen.None && Time.unscaledTime >= _nextSignScan)
        {
            _nextSignScan = Time.unscaledTime + 0.5f;
            HideWorldSigns(false);
        }

        // Подгонка экранов меню под текущий размер канвы: первая раскладка
        // Canvas (в Awake rect ещё нулевой), поворот телефона, растягивание
        // окна на ПК. Сравниваем размер именно канвы, а не Screen: так
        // пересчёт случится ровно тогда, когда он действительно нужен.
        var cw = CanvasWidth();
        var ch = CanvasHeight();
        if (Mathf.Abs(cw - _fitW) > 0.5f || Mathf.Abs(ch - _fitH) > 0.5f)
        {
            _fitW = cw;
            _fitH = ch;
            FitScreens();
        }

        // F11 и Alt+Enter — окно во весь экран / обратно (только ПК).
        if (!Application.isMobilePlatform)
        {
            var altEnter = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (Input.GetKeyDown(KeyCode.F11) || (altEnter && Input.GetKeyDown(KeyCode.Return)))
                ToggleFullscreen();
        }

        // Пока открыт любой экран меню, курсор обязан быть видимым и свободным:
        // иначе по кнопкам нельзя попасть («мышка не видно»).
        if (_screen != MenuScreen.None)
        {
            if (!Cursor.visible) Cursor.visible = true;
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        }

        // Мобильные кнопки (пауза, админ) видны, когда активен мобильный ввод:
        // на телефоне всегда, на ПК — пока включён мобильный интерфейс (Y).
        var mobileOn = MobileInputActive();
        if (_mobilePauseButton != null && _mobilePauseButton.activeSelf != (mobileOn && _screen == MenuScreen.None))
            _mobilePauseButton.SetActive(mobileOn && _screen == MenuScreen.None);
        if (_mobileAdminButton != null && _mobileAdminButton.activeSelf != (mobileOn && _screen == MenuScreen.None))
            _mobileAdminButton.SetActive(mobileOn && _screen == MenuScreen.None);

        // Медленный наезд камеры на фото и обратно — «живой» фон меню.
        // Время нескалированное: на паузе timeScale = 0.
        if (_titleBg != null && _screen == MenuScreen.Title)
        {
            _kbPhase += Time.unscaledDeltaTime * 0.045f;
            var k = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(_kbPhase, 1f));
            // База > 1: даже при покачивании края фото не оголяют фон.
            var s = Mathf.Lerp(1.06f, 1.18f, k);
            _titleBg.localScale = new Vector3(s, s, 1f);

            // Лёгкое «дыхание» вбок, чтобы движение читалось, а не было статикой.
            var dx = Mathf.Sin(_kbPhase * Mathf.PI * 2f) * 16f;
            _titleBg.anchoredPosition = new Vector2(dx, 0f);
        }
    }

    /// Активен ли мобильный ввод (телефон или включённый на ПК режим Y).
    private static bool MobileInputActive()
    {
        if (Application.isMobilePlatform) return true;
        var mi = Object.FindFirstObjectByType<MobileInput>();
        return mi != null && mi.Active;
    }

    /// Мобильная вёрстка меню: на телефоне всегда, на ПК — с ключом -mobile.
    /// Ключ уже включает мобильный слой (MobileInput.ForceShow), поэтому
    /// раскладку меню можно проверить на ПК тем же запуском, что и кнопки:
    ///   Connections.exe -shot 1 out.png -mobile -settings -resize 1600x720
    private static bool MobileLayout()
    {
        if (Application.isMobilePlatform) return true;
        var args = System.Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length; i++)
            if (args[i] == "-mobile") return true;
        return false;
    }

    /// Окно во весь экран / в окно. Разрешение запоминается в настройках
    /// графики, поэтому тумблер «Полноэкранный режим» остаётся в согласии
    /// с клавишей F11.
    public void ToggleFullscreen()
    {
        var full = Screen.fullScreenMode == FullScreenMode.FullScreenWindow
                   || Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen;
        if (_manager != null)
        {
            _manager.SetFullscreen(!full);
            _manager.Save();
            if (_settings != null) _settings.Refresh();
        }
        else
        {
            Screen.fullScreenMode = full ? FullScreenMode.Windowed
                                         : FullScreenMode.FullScreenWindow;
        }
    }

    private void OnDestroy()
    {
        // На случай выхода из сцены не оставляем игру «замороженной».
        Time.timeScale = 1f;
        IsPaused = false;
    }

    // --- Пауза -------------------------------------------------------------

    public void TogglePause()
    {
        var b = GameBootstrap.I;
        if (b != null && b.State == GameBootstrap.Phase.End) return; // после финала пауза не нужна

        // Из настроек ESC возвращает назад, а не закрывает игру.
        if (_screen == MenuScreen.Settings) { SetScreen(_settingsFrom); return; }

        // Из админ-меню ESC просто закрывает его.
        if (_screen == MenuScreen.Admin) { SetScreen(MenuScreen.None); return; }

        // Пока титульный экран не закрыт «Начать игру», пауза не открывается.
        if (_screen == MenuScreen.Title) return;

        SetScreen(_screen == MenuScreen.None ? MenuScreen.Pause : MenuScreen.None);
    }

    /// Совместимость с внешними вызовами: включить/выключить обычную паузу.
    public void SetPaused(bool paused)
    {
        SetScreen(paused ? MenuScreen.Pause : MenuScreen.None);
    }

    /// Открыть/закрыть админ-меню (кнопка на телефоне). В игре — открывает,
    /// в самом админ-меню — закрывает.
    public void ToggleAdmin()
    {
        if (_screen == MenuScreen.Admin) SetScreen(MenuScreen.None);
        else if (_screen == MenuScreen.None) SetScreen(MenuScreen.Admin);
    }

    private void HideWorldSigns(bool restoreFirst = true)
    {
        if (restoreFirst) RestoreWorldSigns();
        var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        for (var i = 0; i < all.Length; i++)
        {
            var go = all[i].gameObject;
            var n = go.name;
            if ((n == "ExitSignModel" || n == "ExitSign" || n == "ExitSignArm") &&
                go.activeSelf && !_menuHiddenSigns.Contains(go))
            {
                go.SetActive(false);
                _menuHiddenSigns.Add(go);
            }
        }
    }

    private void RestoreWorldSigns()
    {
        for (var i = 0; i < _menuHiddenSigns.Count; i++)
            if (_menuHiddenSigns[i] != null) _menuHiddenSigns[i].SetActive(true);
        _menuHiddenSigns.Clear();
    }

    /// Единая точка переключения экранов: панели, время, курсор и ввод.
    private void SetScreen(MenuScreen s)
    {
        _screen = s;

        if (_titlePanel != null) _titlePanel.SetActive(s == MenuScreen.Title);
        if (_pausePanel != null) _pausePanel.SetActive(s == MenuScreen.Pause);
        if (_settingsPanel != null) _settingsPanel.SetActive(s == MenuScreen.Settings);
        if (_adminPanel != null) _adminPanel.SetActive(s == MenuScreen.Admin);
        // Масштаб считаем при каждом открытии: окно могли растянуть.
        if (s == MenuScreen.Admin) FitAdminPanel();

        // Любой экран меню считаем паузой: время стоит, игрок не управляется.
        // На это же опираются MobileInput, PlayerInteractor и OnGUI.
        var menu = s != MenuScreen.None;
        IsPaused = menu;
        Time.timeScale = menu ? 0f : 1f;

        // Прячем вывески выхода на время меню: сквозь прозрачный фон они
        // висят над панелью и мешают. При закрытии меню возвращаем их.
        if (menu) HideWorldSigns(); else RestoreWorldSigns();

        if (s == MenuScreen.Pause) RefreshPauseInfo();

        var mob = !menu && MobileInputActive();
        if (_mobilePauseButton != null) _mobilePauseButton.SetActive(mob);
        if (_mobileAdminButton != null) _mobileAdminButton.SetActive(mob);

        // Счётчик FPS не показываем в меню — только в игре.
        if (FpsCounter.I != null) FpsCounter.I.SetMenuHidden(menu);

        var b = GameBootstrap.I;
        var player = b != null ? b.Player : null;

        if (menu)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            if (player != null) player.LookEnabled = false;
        }
        else if (player != null)
        {
            player.LookEnabled = true;
            player.Capture(true);
        }
    }

    // --- Кнопки ------------------------------------------------------------

    /// Показать титульный экран (диагностический снимок `-title`).
    public void ShowTitle()
    {
        SetScreen(MenuScreen.Title);
    }

    /// Показать админ-панель (диагностический снимок `-admin`).
    public void ShowAdmin()
    {
        SetScreen(MenuScreen.Admin);
    }

    /// Уйти с титульного экрана в игру.
    public void StartGame()
    {
        SetScreen(MenuScreen.None);
    }

    /// Полный выход из игры (кнопка «Выйти»). В редакторе просто останавливает
    /// проигрывание, в сборке — закрывает приложение.
    public void QuitGame()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// Вернуться из настроек туда, откуда их открыли.
    private void ShowMainButtons()
    {
        SetScreen(_settingsFrom);
    }

    /// Открыть экран настроек (доступно для кнопки в инспекторе).
    public void OpenSettings()
    {
        _settingsFrom = _screen == MenuScreen.Title ? MenuScreen.Title : MenuScreen.Pause;
        SetScreen(MenuScreen.Settings);
    }

    /// Вернуться со экрана настроек к кнопкам паузы.
    public void CloseSettings()
    {
        SetScreen(_settingsFrom);
    }

    public void BackToMenu()
    {
        Time.timeScale = 1f;
        IsPaused = false;
        // Отдельной сцены-меню нет: перезапускаем игровую сцену — снова
        // покажется титульный экран Beyond Rooms.
        SceneManager.LoadScene("Game");
    }

    // --- Построение UI -----------------------------------------------------

    private static DefaultControls.Resources Skin()
    {
        // Встроенные UI/Skin/*.psd в этой сборке не грузятся, поэтому берём
        // свои процедурные спрайты (UISprites). Иначе тумблеры были бы без
        // галочек, а слайдеры — без ручек.
        var r = new DefaultControls.Resources();
        r.standard = UISprites.Solid(new Color(0.82f, 0.82f, 0.82f));
        r.background = UISprites.Solid(new Color(0.80f, 0.80f, 0.80f));
        r.inputField = UISprites.Solid(new Color(0.95f, 0.95f, 0.95f));
        r.knob = UISprites.Knob(new Color(0.93f, 0.93f, 0.93f));
        r.checkmark = UISprites.Check(Color.white); // цвет — через Image.color
        r.dropdown = UISprites.Arrow(new Color(0.15f, 0.15f, 0.15f));
        r.mask = UISprites.Solid(Color.white);
        return r;
    }

    private static Font _font;

    private static Font UIFont()
    {
        if (_font != null) return _font;
        // Основной шрифт игры — пиксельный Press Start 2P из Resources/Fonts.
        _font = Resources.Load<Font>("Fonts/PressStart2P");
        if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (_font == null)
        {
            var names = new[] { "Arial", "Segoe UI", "Roboto", "Droid Sans", "Noto Sans" };
            for (var i = 0; i < names.Length && _font == null; i++)
                _font = Font.CreateDynamicFontFromOSFont(names[i], 24);
        }
        if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Arial", 24);
        return _font;
    }

    private void BuildCanvas()
    {
        if (Object.FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        var go = new GameObject("PauseCanvas");
        _canvas = go.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 100;                       // поверх игрового UI

        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        // На телефоне опорное разрешение меньше, поэтому та же вёрстка
        // занимает больше физического места на экране: меню и настройки
        // читаются с ладони, а не только вплотную к лицу.
        scaler.referenceResolution = MobileLayout()
            ? new Vector2(1280f, 720f)
            : new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        go.AddComponent<GraphicRaycaster>();
    }

    /// Переводит весь uGUI на пиксельный шрифт и подгоняет кегли.
    ///
    /// Press Start 2P — моноширинный пиксельный шрифт, каждый символ примерно
    /// в 1.6 раза шире обычного. Без уменьшения кегля «Продолжить» и подписи
    /// настроек вылезают за кнопки. Вызывается один раз после сборки панелей.
    private void ApplyPixelFont()
    {
        const float scale = 0.72f;
        var font = UIFont();
        var texts = GetComponentsInChildren<Text>(true);
        for (var i = 0; i < texts.Length; i++)
        {
            var t = texts[i];
            if (t == null) continue;
            t.font = font;
            t.fontSize = Mathf.Max(9, Mathf.RoundToInt(t.fontSize * scale));
            // Пиксельный шрифт не сглаживается: Best Fit ломает сетку пикселей.
            t.resizeTextForBestFit = false;
        }
    }

    /// Полупрозрачная затемняющая подложка на весь экран.
    private GameObject Dim(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.72f);
        img.raycastTarget = true;
        return go;
    }

    private static RectTransform Place(GameObject go, Transform parent, Vector2 pos, Vector2 size)
    {
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    /// Прижимает элемент к левому краю, по вертикали — к центру: x и y задают
    /// смещение от левого-среднего угла экрана.
    private static RectTransform PlaceLeft(GameObject go, Transform parent, Vector2 pos, Vector2 size)
    {
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    /// Контейнер содержимого, прижатый к левому краю панели по центру высоты.
    /// Его дети (LabelLeft/LeftButton/PlaceLeft) позиционируются в координатах
    /// «от левого края экрана, от середины по вертикали». FitLeftContent()
    /// потом масштабирует и сдвигает контейнер целиком под размер канвы.
    private static RectTransform LeftContent(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    /// Подгоняет левосторонний экран (титул, пауза) под размер канвы.
    ///
    /// Сначала пробует только сдвинуть содержимое по вертикали (на телефоне
    /// 20:9 канва ниже 720 единиц, и меню паузы просто опускается на пару
    /// десятков единиц, не меняя размер). Если по высоте/ширине не влезает
    /// даже со сдвигом — ужимает контейнер целиком и центрирует по вертикали.
    private float FitLeftContent(RectTransform content, float leftPad, float pad)
    {
        if (content == null) return 1f;

        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minY = float.MaxValue;
        var maxY = float.MinValue;
        var any = false;

        for (var i = 0; i < content.childCount; i++)
        {
            var ch = content.GetChild(i) as RectTransform;
            if (ch == null || !ch.gameObject.activeSelf) continue;
            // Дети прижаты к левому краю: pivot (0; 0.5), anchoredPosition —
            // левый центр элемента относительно левого-среднего угла канвы.
            var c = ch.anchoredPosition;
            var sz = ch.sizeDelta;
            var x0 = c.x;
            var x1 = c.x + sz.x;
            var y0 = c.y - sz.y * 0.5f;
            var y1 = c.y + sz.y * 0.5f;
            if (x0 < minX) minX = x0;
            if (x1 > maxX) maxX = x1;
            if (y0 < minY) minY = y0;
            if (y1 > maxY) maxY = y1;
            any = true;
        }
        if (!any) return 1f;

        var w = Mathf.Max(1f, maxX - minX);
        var h = Mathf.Max(1f, maxY - minY);
        var cw = CanvasWidth();
        var chh = CanvasHeight();

        var s = Mathf.Min(1f, Mathf.Min((cw - leftPad - pad) / w, (chh - pad * 2f) / h));
        s = Mathf.Max(0.25f, s);
        content.localScale = new Vector3(s, s, 1f);

        var top = chh * 0.5f - pad;
        var bottom = -chh * 0.5f + pad;
        float shift;
        if (h * s > top - bottom)
        {
            // Даже в масштабе не влезает — центрируем по вертикали.
            shift = -((minY + maxY) * 0.5f) * s;
        }
        else
        {
            // Влезает как есть — не двигаем; иначе сдвигаем минимально.
            shift = 0f;
            if (maxY * s > top) shift = top - maxY * s;
            else if (minY * s < bottom) shift = bottom - minY * s;
        }

        content.anchoredPosition = new Vector2(leftPad - minX * s, shift);
        return s;
    }

    /// Масштаб коробки настроек под канву: коробка свёрстана в идеальных
    /// 820×780, а на телефоне (канва ~1431×644) целиком ужимается, чтобы
    /// заголовок и «Назад» оставались в пределах экрана с отступами.
    private void FitSettingsBox()
    {
        if (_settingsBox == null) return;
        const float boxW = 820f;
        const float boxH = 780f;
        const float pad = 28f;
        var cw = CanvasWidth();
        var ch = CanvasHeight();
        var s = Mathf.Min(1f, Mathf.Min((cw - pad * 2f) / boxW, (ch - pad * 2f) / boxH));
        s = Mathf.Max(0.2f, s);
        _settingsBox.localScale = new Vector3(s, s, 1f);
    }

    /// Подгоняет все экраны меню под текущий размер канвы.
    private void FitScreens()
    {
        FitLeftContent(_titleContent, 48f, 28f);
        // Щиток мобильного титульника ужимаем на узкой канве, чтобы открытая
        // дверца не наезжала на трещину по центру.
        if (_titleShield != null)
        {
            var ss = Mathf.Clamp(CanvasWidth() / 1431f, 0.76f, 1f);
            ss = Mathf.Min(ss, Mathf.Clamp(CanvasHeight() / 660f, 0.76f, 1f));
            _titleShield.localScale = new Vector3(ss, ss, 1f);
        }
        FitLeftContent(_pauseContent, 48f, 28f);
        FitSettingsBox();
        FitAdminPanel();
    }

    /// Текст, прижатый к левому краю (по вертикали — от центра экрана).
    /// Нужен меню паузы: оно стоит слева, а не карточкой по центру.
    private Text LabelLeft(Transform parent, string text, Vector2 pos, Vector2 size, int fontSize)
    {
        var go = DefaultControls.CreateText(Skin());
        go.name = "Label_" + text;
        PlaceLeft(go, parent, pos, size);
        var t = go.GetComponent<Text>();
        t.text = text;
        t.font = UIFont();
        t.fontSize = fontSize;
        t.alignment = TextAnchor.MiddleLeft;
        t.color = Color.white;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    /// Кнопка, прижатая к левому краю экрана.
    private Button LeftButton(Transform parent, string name, string caption, float y, Vector2 size)
    {
        var b = MakeButton(parent, name, caption, Vector2.zero, size);
        PlaceLeft(b.gameObject, parent, new Vector2(48f, y), size);
        return b;
    }

    private Text Label(Transform parent, string text, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
    {
        var go = DefaultControls.CreateText(Skin());
        go.name = "Label_" + text;
        Place(go, parent, pos, size);
        var t = go.GetComponent<Text>();
        t.text = text;
        t.font = UIFont();
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = Color.white;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    private Button MakeButton(Transform parent, string name, string caption, Vector2 pos, Vector2 size)
    {
        var go = DefaultControls.CreateButton(Skin());
        go.name = name;
        Place(go, parent, pos, size);
        var label = go.GetComponentInChildren<Text>();
        if (label != null) { label.text = caption; label.font = UIFont(); label.fontSize = 26; }
        return go.GetComponent<Button>();
    }

    /// Собирает ряд выбора значения: тёмная плашка, белый жирный текст по
    /// центру (с чёрным контуром, чтобы читался на любом фоне) и две кнопки
    /// со стрелками по краям.
    private ChoiceRow MakeChoice(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        var font = UIFont();

        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = Place(go, parent, pos, size);
        var bg = go.GetComponent<Image>();
        bg.color = new Color(0.055f, 0.065f, 0.075f, 1f);
        // Тонкая рамка плашки значения.
        var edge = new Color(0.33f, 0.35f, 0.36f, 0.95f);
        Decor(rt, "EdgeT", new Vector2(0f, size.y * 0.5f - 1f), new Vector2(size.x, 2f), edge);
        Decor(rt, "EdgeB", new Vector2(0f, -size.y * 0.5f + 1f), new Vector2(size.x, 2f), edge);
        Decor(rt, "EdgeL", new Vector2(-size.x * 0.5f + 1f, 0f), new Vector2(2f, size.y), edge);
        Decor(rt, "EdgeR", new Vector2(size.x * 0.5f - 1f, 0f), new Vector2(2f, size.y), edge);

        // Подпись значения. Ширина — всё, что остаётся между стрелками;
        // кегль 24 (после ApplyPixelFont ~17): «Только жёсткие» и
        // «1920 x 1080» целиком влезают в эту ширину на любой коробке.
        var value = DefaultControls.CreateText(Skin());
        value.name = "Value";
        Place(value, rt, Vector2.zero, new Vector2(size.x - 2f * (size.y - 8f) - 34f, size.y));
        var vt = value.GetComponent<Text>();
        vt.text = "";
        vt.font = font;
        vt.fontSize = 22;
        vt.fontStyle = FontStyle.Bold;
        vt.alignment = TextAnchor.MiddleCenter;
        vt.color = Color.white;
        vt.horizontalOverflow = HorizontalWrapMode.Overflow;
        vt.verticalOverflow = VerticalWrapMode.Overflow;
        vt.raycastTarget = false;
        var outline = value.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1.6f, -1.6f);

        // Квадратные кнопки со стрелками по краям плашки, как на референсе.
        var arrowW = size.y - 8f;
        var prev = MakeButton(rt, "Prev", "<", new Vector2(-size.x * 0.5f + arrowW * 0.5f + 5f, 0f),
            new Vector2(arrowW, arrowW));
        var next = MakeButton(rt, "Next", ">", new Vector2(size.x * 0.5f - arrowW * 0.5f - 5f, 0f),
            new Vector2(arrowW, arrowW));

        StyleButtonColor(prev, new Color(0.12f, 0.13f, 0.15f, 1f), font);
        StyleButtonColor(next, new Color(0.12f, 0.13f, 0.15f, 1f), font);
        var bts = new[] { prev, next };
        for (var bi = 0; bi < bts.Length; bi++)
        {
            var bimg = bts[bi].GetComponent<Image>();
            if (bimg != null) { bimg.sprite = null; bimg.type = Image.Type.Simple; }
            var brt2 = bts[bi].GetComponent<RectTransform>();
            var bw = brt2.sizeDelta.x;
            var bt = bts[bi].GetComponentInChildren<Text>();
            if (bt != null) bt.text = "";
            // Шеврон рисуем двумя планками: пиксельный шрифт почти не
            // показывает «<»/«>» на таком размере.
            var dir = bi == 0 ? -1f : 1f;
            var ch1 = Decor(brt2, "ChevA", new Vector2(dir * 2f, 5f), new Vector2(12f, 4f),
                new Color(0.92f, 0.92f, 0.89f, 1f));
            ch1.rectTransform.localRotation = Quaternion.Euler(0f, 0f, dir * -45f);
            var ch2 = Decor(brt2, "ChevB", new Vector2(dir * 2f, -5f), new Vector2(12f, 4f),
                new Color(0.92f, 0.92f, 0.89f, 1f));
            ch2.rectTransform.localRotation = Quaternion.Euler(0f, 0f, dir * 45f);
            var be = new Color(0.42f, 0.44f, 0.45f, 0.95f);
            Decor(brt2, "BtnEdgeT", new Vector2(0f, bw * 0.5f - 1f), new Vector2(bw, 2f), be);
            Decor(brt2, "BtnEdgeB", new Vector2(0f, -bw * 0.5f + 1f), new Vector2(bw, 2f), be);
            Decor(brt2, "BtnEdgeL", new Vector2(-bw * 0.5f + 1f, 0f), new Vector2(2f, bw), be);
            Decor(brt2, "BtnEdgeR", new Vector2(bw * 0.5f - 1f, 0f), new Vector2(2f, bw), be);
        }

        var row = go.AddComponent<ChoiceRow>();
        row.Assign(vt, prev, next);
        return row;
    }

    /// Тёмная карточка с тонкой рамкой. Кнопки и подписи лежат на ней, а не
    /// висят на голом затемнении экрана — так меню выглядит собранным.
    /// Возвращает внутренний.body, куда и кладём содержимое.
    private GameObject Card(Transform parent, string name, Vector2 size)
    {
        var outer = new GameObject(name, typeof(RectTransform), typeof(Image));
        outer.transform.SetParent(parent, false);
        var ort = outer.GetComponent<RectTransform>();
        ort.anchorMin = ort.anchorMax = new Vector2(0.5f, 0.5f);
        ort.pivot = new Vector2(0.5f, 0.5f);
        ort.sizeDelta = size;
        var oimg = outer.GetComponent<Image>();
        oimg.color = new Color(0.55f, 0.52f, 0.34f, 1f);       // рамка
        oimg.raycastTarget = true;

        var body = new GameObject("Body", typeof(RectTransform), typeof(Image));
        body.transform.SetParent(outer.transform, false);
        var brt = body.GetComponent<RectTransform>();
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = new Vector2(3f, 3f);
        brt.offsetMax = new Vector2(-3f, -3f);
        var bimg = body.GetComponent<Image>();
        bimg.color = new Color(0.09f, 0.09f, 0.11f, 0.99f);
        bimg.raycastTarget = true;

        return body;
    }

    /// Тёмная кнопка с белым жирным текстом.
    private static void StyleButton(Button b, float tone, Font font)
    {
        StyleButtonColor(b, new Color(tone, tone, tone + 0.03f, 1f), font);
    }

    /// Кнопка с произвольным цветом фона и белым жирным текстом.
    private static void StyleButtonColor(Button b, Color bg, Font font)
    {
        if (b == null) return;
        // ColorTint, а не None: иначе кнопка не подсвечивается под курсором
        // и кажется, что мышь не работает. Цвета умножаются на bg.
        TintStates(b, 1f, 1.35f, 0.8f, 0.5f);
        var img = b.GetComponent<Image>();
        if (img != null)
        {
            // Скруглённые углы: белый 9-slice-спрайт + цвет через Image.color.
            img.sprite = UISprites.Rounded();
            img.type = Image.Type.Sliced;
            img.color = bg;
        }
        var t = b.GetComponentInChildren<Text>(true);
        if (t != null)
        {
            t.color = Color.white;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            if (t.font == null) t.font = font;
        }
    }



/// Фон экранов меню. На титульном экране — картинка Resources/UI/menu.png
    /// (растянута без искажений, с «кен-бёрнсом»). На остальных экранах
    /// (пауза, настройки, админ-меню) картинка не нужна: там игрок видит
    /// затемнённую игру, поэтому фон — просто плотное затемнение.
    /// Возвращает RectTransform фона (для анимации «кен-бёрнс»).
    private RectTransform AddMenuBackground(Transform parent)
    {
        return AddBackground(parent, true);
    }

    /// Фон без картинки — только затемнение игрового кадра.
    private RectTransform AddDimBackground(Transform parent)
    {
        return AddBackground(parent, false);
    }

    private RectTransform AddBackground(Transform parent, bool usePicture)
    {
        var bg = new GameObject("MenuBackground", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(parent, false);
        var rt = bg.GetComponent<RectTransform>();
        // Растяжка на весь экран: фон всегда покрывает экран без расчёта
        // размеров вручную (на Awake размер Canvas ещё не посчитан).
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var img = bg.GetComponent<Image>();
        img.raycastTarget = false;
        img.preserveAspect = false;

        var tex = usePicture ? Resources.Load<Texture2D>("UI/menu") : null;
        if (tex != null)
        {
            img.sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f));
            img.color = Color.white;
        }
        else
        {
            // Затемнение игрового кадра: видно комнату, но элементы меню
            // читаются поверх неё.
            img.color = new Color(0f, 0f, 0f, 0.78f);
        }
return rt;
    }

    /// Титульный экран при входе в игру: название, «Начать игру», «Настройки»
    /// и «Выйти». Тот же стиль, что у паузы: прозрачный фон, текст и кнопки
    /// слева, кнопки полупрозрачные.
    private void BuildTitlePanel()
    {
        // На телефоне титульник — «электрощиток» по референсу пользователя:
        // панель с кнопками слева, заголовок сверху, трещина по центру.
        // ПК-версия меню не меняется.
        if (MobileLayout()) { BuildTitlePanelMobile(); return; }

        _titlePanel = Dim(_canvas.transform, "TitlePanel");

        // Прозрачно, как в паузе: за титулом видно комнату. Раньше здесь
        // висела непрозрачная картинка Resources/UI/menu.png (тёмная, средняя
        // яркость ~43), из-за чего экран был почти чёрным и не сочетался
        // с паузой. Картинка больше не нужна — фон даёт сама сцена.
        var dimImg = _titlePanel.GetComponent<Image>();
        if (dimImg != null) dimImg.color = new Color(0f, 0f, 0f, 0.18f);
        _titleBg = null;

        var font = UIFont();

        // Тот же левый отступ, что у меню паузы — экраны не «прыгают».
        const float left = 48f;

        // Содержимое — в отдельном контейнере: FitLeftContent() масштабирует
        // и сдвигает его целиком, чтобы на низкой канве телефона ничего не
        // уезжало за край.
        _titleContent = LeftContent(_titlePanel.transform, "TitleContent");

        var title = LabelLeft(_titleContent, "BEYOND ROOMS",
            new Vector2(left, 150f), new Vector2(760f, 110f), 64);
        title.fontStyle = FontStyle.Bold;
        title.color = new Color(0.98f, 0.93f, 0.62f, 0.95f);

        var start = LeftButton(_titleContent, "StartButton", "Начать игру", 0f, new Vector2(380f, 78f));
        var set = LeftButton(_titleContent, "TitleSettingsButton", "Настройки", -92f, new Vector2(380f, 62f));
        var quit = LeftButton(_titleContent, "TitleQuitButton", "Выйти", -166f, new Vector2(380f, 62f));

        // Главное действие светлее остальных — на нём взгляд останавливается.
        StyleButtonColor(start, new Color(0.34f, 0.32f, 0.19f, 0.55f), font);
        var sl = start.GetComponentInChildren<Text>();
        if (sl != null) sl.fontSize = 30;
        StyleButtonColor(set, new Color(0.20f, 0.21f, 0.24f, 0.5f), font);
        StyleButtonColor(quit, new Color(0.30f, 0.17f, 0.17f, 0.5f), font);

        start.onClick.AddListener(StartGame);
        set.onClick.AddListener(OpenSettings);
        quit.onClick.AddListener(QuitGame);

        _titlePanel.SetActive(false);
    }

    /// Элемент с произвольной привязкой (anchor/pivot) — для мобильного
    /// титульника, где щиток слева, заголовок сверху, трещина по центру.
    private static RectTransform AnchorPlace(GameObject go, Transform parent,
        Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    private static Image DecorA(Transform parent, string name, Vector2 anchor,
        Vector2 pivot, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = AnchorPlace(go, parent, anchor, pivot, pos, size);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// Рамка из четырёх планок вокруг прямоугольника (центр + размер).
    private static void Frame(Transform parent, string name, Vector2 center,
        Vector2 size, float thick, Color color)
    {
        Decor(parent, name + "T", new Vector2(center.x, center.y + size.y * 0.5f - thick * 0.5f),
            new Vector2(size.x, thick), color);
        Decor(parent, name + "B", new Vector2(center.x, center.y - size.y * 0.5f + thick * 0.5f),
            new Vector2(size.x, thick), color);
        Decor(parent, name + "L", new Vector2(center.x - size.x * 0.5f + thick * 0.5f, center.y),
            new Vector2(thick, size.y), color);
        Decor(parent, name + "R", new Vector2(center.x + size.x * 0.5f - thick * 0.5f, center.y),
            new Vector2(thick, size.y), color);
    }

    /// Мобильный титульный экран по референсу: электрощиток слева с крупными
    /// кнопками «Начать игру» / «Настройки» / «Выйти», заголовок BEYOND ROOMS
    /// сверху, светящаяся трещина в колонне по центру, комната бэкрумса фоном.
    /// На кнопке старта — рычажок-тумблер: при нажатии пимпочка сдвигается
    /// вправо по дорожке, как активация, и только потом начинается игра.
    private void BuildTitlePanelMobile()
    {
        _titlePanel = Dim(_canvas.transform, "TitlePanel");
        var dimImg = _titlePanel.GetComponent<Image>();
        if (dimImg != null) dimImg.color = new Color(0.13f, 0.11f, 0.08f, 1f);
        _titleBg = null;
        var font = UIFont();
        var root = _titlePanel.transform;
        var mid = new Vector2(0.5f, 0.5f);

        // --- Комната фоном: потолок, пол, стена с обоями справа, проём ---
        DecorA(root, "Ceiling", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(4000f, 96f), new Color(0.24f, 0.22f, 0.18f, 1f));
        DecorA(root, "Floor", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            Vector2.zero, new Vector2(4000f, 150f), new Color(0.21f, 0.16f, 0.10f, 1f));
        DecorA(root, "FloorLine", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 150f), new Vector2(4000f, 4f), new Color(0.38f, 0.32f, 0.20f, 0.8f));
        // Люминесцентная лампа справа сверху.
        DecorA(root, "LampGlow", new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-110f, -16f), new Vector2(380f, 70f), new Color(0.95f, 0.97f, 0.90f, 0.16f));
        DecorA(root, "Lamp", new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-150f, -30f), new Vector2(300f, 34f), new Color(0.94f, 0.96f, 0.90f, 1f));
        // Правая стена с обоями и вертикальными полосками.
        DecorA(root, "RightWall", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            Vector2.zero, new Vector2(310f, 4000f), new Color(0.44f, 0.40f, 0.25f, 0.65f));
        for (var i = 0; i < 5; i++)
            DecorA(root, "WallStripe" + i, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-40f - i * 62f, 0f), new Vector2(10f, 4000f),
                new Color(0.36f, 0.32f, 0.19f, 0.55f));
        // Тёмный проём в коридор и силуэт Гула вдали.
        DecorA(root, "Doorway", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-345f, -30f), new Vector2(150f, 400f), new Color(0.06f, 0.055f, 0.045f, 1f));
        DecorA(root, "DoorFrameT", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-345f, 172f), new Vector2(166f, 8f), new Color(0.55f, 0.50f, 0.36f, 0.9f));
        DecorA(root, "GulSilhouette", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
            new Vector2(-375f, -70f), new Vector2(34f, 190f), new Color(0.02f, 0.02f, 0.02f, 0.92f));

        // --- Колонна с трещиной по центру ---
        var pillar = new GameObject("CrackPillar", typeof(RectTransform));
        AnchorPlace(pillar, root, mid, mid, new Vector2(70f, 0f), new Vector2(110f, 4000f));
        Decor(pillar.transform, "PillarBody", Vector2.zero, new Vector2(110f, 4000f),
            new Color(0.50f, 0.44f, 0.28f, 1f));
        Decor(pillar.transform, "PillarShadeL", new Vector2(-48f, 0f), new Vector2(14f, 4000f),
            new Color(0.36f, 0.31f, 0.19f, 1f));
        Decor(pillar.transform, "PillarShadeR", new Vector2(48f, 0f), new Vector2(14f, 4000f),
            new Color(0.40f, 0.35f, 0.21f, 1f));
        // Свечение и сама трещина: ломаная из наклонных сегментов.
        _crackGlow = Decor(pillar.transform, "CrackGlow", Vector2.zero, new Vector2(72f, 360f),
            new Color(0.20f, 0.55f, 1f, 0.30f));
        var segY = new[] { 150f, 95f, 40f, -15f, -70f, -125f };
        var segX = new[] { -6f, 7f, -4f, 8f, -7f, 4f };
        var segR = new[] { 14f, -18f, 10f, -14f, 16f, -10f };
        for (var i = 0; i < segY.Length; i++)
        {
            var seg = Decor(pillar.transform, "CrackSeg" + i,
                new Vector2(segX[i], segY[i]), new Vector2(20f, 66f),
                new Color(0.35f, 0.70f, 1f, 0.95f));
            seg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, segR[i]);
            var core = Decor(pillar.transform, "CrackCore" + i,
                new Vector2(segX[i], segY[i]), new Vector2(8f, 62f),
                new Color(0.82f, 0.95f, 1f, 1f));
            core.rectTransform.localRotation = Quaternion.Euler(0f, 0f, segR[i]);
        }
        // Сколы обоев над и под трещиной.
        Decor(pillar.transform, "ChipTop", new Vector2(0f, 205f), new Vector2(56f, 40f),
            new Color(0.62f, 0.56f, 0.40f, 1f));
        Decor(pillar.transform, "ChipBottom", new Vector2(0f, -205f), new Vector2(56f, 40f),
            new Color(0.62f, 0.56f, 0.40f, 1f));

        // --- Заголовок сверху (тень + светящийся текст) ---
        var shadow = Label(root, "BEYOND ROOMS", Vector2.zero, new Vector2(1150f, 96f), 74,
            TextAnchor.MiddleCenter);
        AnchorPlace(shadow.gameObject, root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(84f, -92f), new Vector2(1150f, 96f));
        shadow.fontStyle = FontStyle.Bold;
        shadow.color = new Color(0.45f, 0.32f, 0.05f, 0.85f);
        shadow.raycastTarget = false;
        var title = Label(root, "BEYOND ROOMS", Vector2.zero, new Vector2(1150f, 96f), 74,
            TextAnchor.MiddleCenter);
        AnchorPlace(title.gameObject, root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(80f, -88f), new Vector2(1150f, 96f));
        title.fontStyle = FontStyle.Bold;
        title.color = new Color(1f, 0.95f, 0.64f, 1f);
        title.raycastTarget = false;

        // --- Электрощиток слева ---
        var shield = new GameObject("Shield", typeof(RectTransform));
        _titleShield = AnchorPlace(shield, root, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
            new Vector2(28f, -8f), new Vector2(570f, 550f));
        var sh = shield.transform;

        // Трубы/кабели сверху и снизу щитка.
        Decor(sh, "PipeTop1", new Vector2(-238f, 320f), new Vector2(20f, 180f),
            new Color(0.22f, 0.22f, 0.23f, 1f));
        Decor(sh, "PipeTop2", new Vector2(-208f, 320f), new Vector2(14f, 180f),
            new Color(0.30f, 0.30f, 0.31f, 1f));
        Decor(sh, "PipeBottom1", new Vector2(-238f, -320f), new Vector2(20f, 180f),
            new Color(0.22f, 0.22f, 0.23f, 1f));
        Decor(sh, "PipeBottom2", new Vector2(-208f, -320f), new Vector2(14f, 180f),
            new Color(0.30f, 0.30f, 0.31f, 1f));

        // Корпус щитка и тёмная полость внутри.
        Decor(sh, "ShieldBody", new Vector2(-78f, 0f), new Vector2(404f, 508f),
            new Color(0.47f, 0.46f, 0.42f, 1f));
        Frame(sh, "ShieldEdge", new Vector2(-78f, 0f), new Vector2(404f, 508f), 6f,
            new Color(0.30f, 0.30f, 0.28f, 1f));
        Decor(sh, "ShieldCavity", new Vector2(-78f, 0f), new Vector2(358f, 458f),
            new Color(0.07f, 0.065f, 0.06f, 1f));

        // Открытая дверца справа от корпуса, с ручкой и петлями.
        Decor(sh, "ShieldDoor", new Vector2(218f, 0f), new Vector2(178f, 478f),
            new Color(0.60f, 0.58f, 0.52f, 1f));
        Frame(sh, "DoorEdge", new Vector2(218f, 0f), new Vector2(178f, 478f), 5f,
            new Color(0.38f, 0.37f, 0.34f, 1f));
        Decor(sh, "DoorInner", new Vector2(218f, 0f), new Vector2(140f, 430f),
            new Color(0.54f, 0.52f, 0.47f, 1f));
        Decor(sh, "DoorHandle", new Vector2(282f, 0f), new Vector2(16f, 64f),
            new Color(0.25f, 0.25f, 0.26f, 1f));
        Decor(sh, "HingeTop", new Vector2(126f, 170f), new Vector2(14f, 54f),
            new Color(0.28f, 0.28f, 0.29f, 1f));
        Decor(sh, "HingeBottom", new Vector2(126f, -170f), new Vector2(14f, 54f),
            new Color(0.28f, 0.28f, 0.29f, 1f));

        // Знак «молния» жёлтым ромбом в углу корпуса.
        var warn = Decor(sh, "Warning", new Vector2(-248f, 212f), new Vector2(42f, 42f),
            new Color(0.95f, 0.78f, 0.12f, 1f));
        warn.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var bang = Label(sh, "!", new Vector2(-248f, 212f), new Vector2(42f, 42f), 34,
            TextAnchor.MiddleCenter);
        bang.color = new Color(0.10f, 0.09f, 0.05f, 1f);
        bang.fontStyle = FontStyle.Bold;
        bang.raycastTarget = false;

        // Винты по углам корпуса.
        var screw = new Color(0.24f, 0.24f, 0.25f, 1f);
        Decor(sh, "Screw1", new Vector2(-262f, 238f), new Vector2(14f, 14f), screw);
        Decor(sh, "Screw2", new Vector2(106f, 238f), new Vector2(14f, 14f), screw);
        Decor(sh, "Screw3", new Vector2(-262f, -238f), new Vector2(14f, 14f), screw);
        Decor(sh, "Screw4", new Vector2(106f, -238f), new Vector2(14f, 14f), screw);

        // --- Крупные кнопки внутри щитка ---
        _startGlow = Decor(sh, "StartGlow", new Vector2(-78f, 148f), new Vector2(352f, 126f),
            new Color(1f, 0.70f, 0.12f, 0.22f));

        var start = ShieldButton(sh, "StartButton", "Начать игру", 148f,
            new Color(0.15f, 0.11f, 0.03f, 1f), new Color(1f, 0.72f, 0.14f, 1f),
            new Color(1f, 0.84f, 0.38f, 1f), font);
        var set = ShieldButton(sh, "TitleSettingsButton", "Настройки", 0f,
            new Color(0.10f, 0.10f, 0.11f, 1f), new Color(0.55f, 0.57f, 0.60f, 1f),
            Color.white, font);
        var quit = ShieldButton(sh, "TitleQuitButton", "Выйти", -148f,
            new Color(0.16f, 0.05f, 0.05f, 1f), new Color(0.88f, 0.22f, 0.18f, 1f),
            new Color(1f, 0.58f, 0.52f, 1f), font);
        _titleButtons = new[] { start, set, quit };

        // Рычажок-тумблер на кнопке старта: дорожка справа и пимпочка на ней.
        // Подпись кнопки сдвигаем влево, чтобы не залезала под рычажок.
        var startLabel = start.GetComponentInChildren<Text>();
        if (startLabel != null)
        {
            startLabel.alignment = TextAnchor.MiddleLeft;
            startLabel.text = "Начать\nигру";
            startLabel.fontSize = 30;
            startLabel.lineSpacing = 0.95f;
            startLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            startLabel.verticalOverflow = VerticalWrapMode.Overflow;
            var lrt = startLabel.GetComponent<RectTransform>();
            lrt.offsetMin = new Vector2(26f, 0f);
            lrt.offsetMax = new Vector2(-118f, 0f);
        }
        var track = Decor(start.transform, "ToggleTrack", new Vector2(108f, 0f),
            new Vector2(96f, 34f), new Color(0.05f, 0.04f, 0.02f, 1f));
        track.rectTransform.SetAsLastSibling();
        Frame(start.transform, "ToggleTrackEdge", new Vector2(108f, 0f),
            new Vector2(96f, 34f), 3f, new Color(1f, 0.72f, 0.14f, 0.9f));
        var knob = Decor(start.transform, "ToggleKnob", new Vector2(78f, 0f),
            new Vector2(38f, 52f), new Color(0.92f, 0.90f, 0.84f, 1f));
        _startKnob = knob.rectTransform;
        Decor(_startKnob, "KnobGrip1", new Vector2(-7f, 0f), new Vector2(5f, 34f),
            new Color(0.45f, 0.44f, 0.40f, 1f));
        Decor(_startKnob, "KnobGrip2", new Vector2(7f, 0f), new Vector2(5f, 34f),
            new Color(0.45f, 0.44f, 0.40f, 1f));
        Decor(_startKnob, "KnobLight", new Vector2(0f, 18f), new Vector2(12f, 8f),
            new Color(1f, 0.45f, 0.10f, 1f));

        start.onClick.AddListener(OnStartMobile);
        set.onClick.AddListener(OpenSettings);
        quit.onClick.AddListener(QuitGame);

        // Заголовок поверх щитка и колонны, как на референсе.
        shadow.transform.SetAsLastSibling();
        title.transform.SetAsLastSibling();

        _titlePanel.SetActive(false);
    }

    /// Крупная кнопка внутри электрощитка: тёмная плашка, цветная рамка,
    /// индикаторная лампочка слева.
    private Button ShieldButton(Transform parent, string name, string caption, float y,
        Color bg, Color edge, Color labelColor, Font font)
    {
        var b = MakeButton(parent, name, caption, new Vector2(-78f, y), new Vector2(330f, 112f));
        StyleButtonColor(b, bg, font);
        var img = b.GetComponent<Image>();
        if (img != null) { img.sprite = null; img.type = Image.Type.Simple; }
        Frame(b.transform, "BtnEdge", Vector2.zero, new Vector2(330f, 112f), 4f, edge);
        Decor(b.transform, "Led", new Vector2(-148f, 38f), new Vector2(12f, 12f), edge);
        var t = b.GetComponentInChildren<Text>();
        if (t != null)
        {
            t.fontSize = 36;
            t.color = labelColor;
            t.alignment = TextAnchor.MiddleCenter;
        }
        return b;
    }

    /// Нажатие «Начать игру» на телефоне: пимпочка-рычажок сдвигается вправо
    /// по дорожке, как активация тумблера, свечение усиливается — и игра
    /// начинается. Время нескалированное: в меню timeScale = 0.
    private void OnStartMobile()
    {
        if (_titleAnimating) return;
        _titleAnimating = true;
        if (_titleButtons != null)
            for (var i = 0; i < _titleButtons.Length; i++)
                if (_titleButtons[i] != null) _titleButtons[i].interactable = false;
        StartCoroutine(ActivateStartToggle());
    }

    private System.Collections.IEnumerator ActivateStartToggle()
    {
        var from = _startKnob != null ? _startKnob.anchoredPosition.x : 78f;
        var to = from + 60f;   // пимпочка уходит в правый конец дорожки
        const float duration = 0.55f;
        var t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / duration;
            var k = Mathf.Clamp01(t);
            // Резкий старт и мягкая остановка в конце дорожки, как у тумблера.
            var e = 1f - Mathf.Pow(1f - k, 3f);
            if (_startKnob != null)
                _startKnob.anchoredPosition = new Vector2(Mathf.Lerp(from, to, e), 0f);
            if (_startGlow != null)
            {
                var c = _startGlow.color;
                c.a = Mathf.Lerp(0.22f, 0.75f, e);
                _startGlow.color = c;
            }
            if (_crackGlow != null)
            {
                var c = _crackGlow.color;
                c.a = Mathf.Lerp(0.30f, 0.65f, e);
                _crackGlow.color = c;
            }
            yield return null;
        }
        // Короткая пауза в активированном положении, чтобы сдвиг читался.
        yield return new WaitForSecondsRealtime(0.18f);

        // Возвращаем меню в исходное состояние на следующий показ.
        if (_startKnob != null) _startKnob.anchoredPosition = new Vector2(from, 0f);
        if (_startGlow != null)
        {
            var c = _startGlow.color; c.a = 0.22f; _startGlow.color = c;
        }
        if (_crackGlow != null)
        {
            var c = _crackGlow.color; c.a = 0.30f; _crackGlow.color = c;
        }
        if (_titleButtons != null)
            for (var i = 0; i < _titleButtons.Length; i++)
                if (_titleButtons[i] != null) _titleButtons[i].interactable = true;
        _titleAnimating = false;
        StartGame();
    }

    private void BuildPausePanel()
    {
        _pausePanel = Dim(_canvas.transform, "PauseMenuPanel");

        // Меню прозрачное: только лёгкое затемнение кадра, чтобы комната
        // оставалась видна. Раньше затемнений было ДВА (0.72 здесь и ещё
        // 0.78 в AddDimBackground) — экран становился почти чёрным.
        var dimImg = _pausePanel.GetComponent<Image>();
        if (dimImg != null) dimImg.color = new Color(0f, 0f, 0f, 0.18f);

        var font = UIFont();

        // Без карточки: заголовок и кнопки стоят слева, центр экрана свободен.
        const float left = 48f;

        // Контейнер содержимого: на телефоне 20:9 канва ниже 720 единиц,
        // и без подгонки заголовок «ПАУЗА» вылезал за верхний край.
        _pauseContent = LeftContent(_pausePanel.transform, "PauseContent");

        var title = LabelLeft(_pauseContent, "ПАУЗА", new Vector2(left, 300f), new Vector2(520f, 76f), 56);
        title.fontStyle = FontStyle.Bold;
        title.color = new Color(0.98f, 0.93f, 0.62f, 0.95f);

        _pauseRoom = LabelLeft(_pauseContent, "", new Vector2(left, 252f), new Vector2(520f, 34f), 24);
        _pauseRoom.color = new Color(0.80f, 0.82f, 0.86f, 0.9f);

        // Разделитель под заголовком.
        var rule = new GameObject("Rule", typeof(RectTransform), typeof(Image));
        PlaceLeft(rule, _pauseContent, new Vector2(left, 210f), new Vector2(380f, 2f));
        var rimg = rule.GetComponent<Image>();
        rimg.color = new Color(0.62f, 0.58f, 0.40f, 0.45f);
        rimg.raycastTarget = false;

        var cont = LeftButton(_pauseContent, "ContinueButton", "Продолжить", 150f, new Vector2(380f, 72f));
        var set = LeftButton(_pauseContent, "SettingsButton", "Настройки", 66f, new Vector2(380f, 62f));
        // Кнопки «Админ-меню» здесь больше нет: в паузу она попадала случайно
        // и мешала. Админка по-прежнему открывается клавишей TAB (на телефоне —
        // кнопкой ADM справа сверху).
        var menu = LeftButton(_pauseContent, "PauseMainMenuButton", "В главное меню", -16f, new Vector2(380f, 62f));
        var quit = LeftButton(_pauseContent, "QuitButton", "Выйти из игры", -90f, new Vector2(380f, 62f));

        // Полупрозрачные кнопки: сквозь них видно комнату. Альфа меньше 1
        // сохраняется, потому что ColorTint умножает цвет, а не заменяет его.
        StyleButtonColor(cont, new Color(0.34f, 0.32f, 0.19f, 0.55f), font);
        var cl = cont.GetComponentInChildren<Text>();
        if (cl != null) cl.fontSize = 30;
        StyleButtonColor(set, new Color(0.20f, 0.21f, 0.24f, 0.5f), font);
        StyleButtonColor(menu, new Color(0.20f, 0.21f, 0.24f, 0.5f), font);
        StyleButtonColor(quit, new Color(0.30f, 0.17f, 0.17f, 0.5f), font);

        _pauseStats = LabelLeft(_pauseContent, "", new Vector2(left, -172f), new Vector2(520f, 30f), 20);
        _pauseStats.color = new Color(0.62f, 0.63f, 0.67f, 0.9f);

        cont.onClick.AddListener(() => SetScreen(MenuScreen.None));
        set.onClick.AddListener(OpenSettings);
        menu.onClick.AddListener(BackToMenu);
        quit.onClick.AddListener(QuitGame);

        _pausePanel.SetActive(false);

        // Отдельная кнопка паузы для телефона (там нет ESC): справа сверху,
        // крупная и полупрозрачная, как остальные экранные кнопки.
        var mb = DefaultControls.CreateButton(Skin());
        mb.name = "MobilePauseButton";
        Place(mb, _canvas.transform, Vector2.zero, new Vector2(138f, 88f));
        var mrt = mb.GetComponent<RectTransform>();
        mrt.anchorMin = mrt.anchorMax = new Vector2(1f, 1f);
        mrt.pivot = new Vector2(1f, 1f);
        mrt.anchoredPosition = new Vector2(-20f, -20f);
        var mlabel = mb.GetComponentInChildren<Text>();
        if (mlabel != null) { mlabel.text = "II"; mlabel.font = font; mlabel.fontSize = 36; }
        StyleButtonColor(mb.GetComponent<Button>(), new Color(0.08f, 0.08f, 0.09f, 0.50f), font);
        mb.GetComponent<Button>().onClick.AddListener(TogglePause);
        _mobilePauseButton = mb;
        _mobilePauseButton.SetActive(MobileInputActive());

        // Кнопка админ-меню (только на телефоне): под кнопкой паузы.
        var ab = DefaultControls.CreateButton(Skin());
        ab.name = "MobileAdminButton";
        Place(ab, _canvas.transform, Vector2.zero, new Vector2(138f, 88f));
        var art = ab.GetComponent<RectTransform>();
        art.anchorMin = art.anchorMax = new Vector2(1f, 1f);
        art.pivot = new Vector2(1f, 1f);
        art.anchoredPosition = new Vector2(-20f, -118f);
        var alabel = ab.GetComponentInChildren<Text>();
        if (alabel != null) { alabel.text = "ADM"; alabel.font = font; alabel.fontSize = 30; }
        StyleButtonColor(ab.GetComponent<Button>(), new Color(0.08f, 0.08f, 0.09f, 0.50f), font);
        ab.GetComponent<Button>().onClick.AddListener(ToggleAdmin);
        _mobileAdminButton = ab;
        _mobileAdminButton.SetActive(MobileInputActive());
    }

    /// Обновляет строку комнаты и статистику на паузе. Вызывается при каждом
    /// открытии паузы, поэтому цифры всегда свежие.
    private void RefreshPauseInfo()
    {
        var b = GameBootstrap.I;
        if (_pauseRoom != null)
        {
            var room = "BEYOND ROOMS";
            if (b != null && b.Cur != null)
            {
                room = b.Cur.Name;
                if (b.InBackrooms) room += " · БЭКРУМС";
                else room += " · РЕАЛЬНАЯ";
            }
            _pauseRoom.text = room;
        }

        if (_pauseStats != null)
        {
            // Количество досок из паузы убрано: это расходуемый ресурс, и
            // держать его в меню незачем — счётчик есть на игровом HUD.
            var parts = new System.Collections.Generic.List<string>(3);
            if (Progress.Runs > 0) parts.Add("забегов: " + Progress.Runs);
            if (Progress.Wins > 0) parts.Add("побед: " + Progress.Wins);
            _pauseStats.text = string.Join("   ·   ", parts.ToArray());
        }
    }

    /// Высота канвы в её собственных единицах. Нужна вёрстке, которая должна
    /// влезть на любой экран: канва масштабируется под разрешение, поэтому
    /// 1060 px коробки настроек на телефоне выше самого экрана.
    private float CanvasHeight()
    {
        var canvasRt = _canvas != null ? _canvas.GetComponent<RectTransform>() : null;
        if (canvasRt != null && canvasRt.rect.height >= 1f) return canvasRt.rect.height;

        // Layout ещё не посчитан — берём экран и масштаб канвы.
        var sf = _canvas != null ? Mathf.Max(0.0001f, _canvas.scaleFactor) : 1f;
        return Screen.height / sf;
    }

    /// Ширина канвы в её собственных единицах.
    private float CanvasWidth()
    {
        var canvasRt = _canvas != null ? _canvas.GetComponent<RectTransform>() : null;
        if (canvasRt != null && canvasRt.rect.width >= 1f) return canvasRt.rect.width;

        var sf = _canvas != null ? Mathf.Max(0.0001f, _canvas.scaleFactor) : 1f;
        return Screen.width / sf;
    }

    /// Декоративный прямоугольник рамки/заклёпок/точечной линии.
    private static Image Decor(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = Place(go, parent, pos, size);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// Строка настроек: ромб-маркер, подпись и точечная линия до контрола.
    private Text SettingsRow(Transform page, string caption, float y)
    {
        var bullet = Decor(page, "Bullet", new Vector2(-396f, y), new Vector2(8f, 8f),
            new Color(0.88f, 0.86f, 0.78f, 1f));
        bullet.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        var lab = Label(page, caption, new Vector2(-238f, y), new Vector2(282f, 32f),
            24, TextAnchor.MiddleLeft);
        for (var i = 0; i < 9; i++)
            Decor(page, "Dots", new Vector2(-88f + i * 10f, y), new Vector2(5f, 3f),
                new Color(0.45f, 0.47f, 0.48f, 0.95f));
        return lab;
    }

    private Toggle SettingsToggle(Transform page, string name, string caption, float y)
    {
        var t = DefaultControls.CreateToggle(Skin());
        t.name = name;
        Place(t, page, new Vector2(-110f, y), new Vector2(540f, 34f));
        var txt = t.GetComponentInChildren<Text>();
        if (txt != null) { txt.text = caption; txt.font = UIFont(); txt.fontSize = 24; }
        return t.GetComponent<Toggle>();
    }

    private Slider SettingsSlider(Transform page, string name, float y)
    {
        var sl = DefaultControls.CreateSlider(Skin());
        sl.name = name;
        Place(sl, page, new Vector2(150f, y), new Vector2(330f, 26f));
        FixFonts(sl, UIFont());
        // Сегментированный трек, как на референсе: светлые длинные штрихи.
        for (var i = 0; i < 11; i++)
            Decor(sl.transform, "Tick" + i, new Vector2(-150f + i * 30f, 0f),
                new Vector2(22f, 6f), new Color(0.55f, 0.56f, 0.55f, 0.95f));
        var pct = Label(page, "0%", new Vector2(342f, y), new Vector2(72f, 30f),
            22, TextAnchor.MiddleLeft);
        pct.color = new Color(0.86f, 0.86f, 0.80f, 1f);
        var comp = pct.gameObject.AddComponent<SliderPercentText>();
        comp.Slider = sl.GetComponent<Slider>();
        comp.Label = pct;
        return sl.GetComponent<Slider>();
    }

    private static GameObject SettingsPage(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return go;
    }

    /// Активная вкладка: светлая плашка и золотой текст.
    private void SelectSettingsTab(int index)
    {
        if (_settingsPages != null)
            for (var i = 0; i < _settingsPages.Length; i++)
                if (_settingsPages[i] != null) _settingsPages[i].SetActive(i == index);
        if (_settingsTabs == null) return;
        for (var i = 0; i < _settingsTabs.Length; i++)
        {
            var b = _settingsTabs[i];
            if (b == null) continue;
            var on = i == index;
            var img = b.GetComponent<Image>();
            if (img != null) img.color = on
                ? new Color(0.36f, 0.38f, 0.40f, 1f)
                : new Color(0.16f, 0.18f, 0.20f, 0.96f);
            var txt = b.GetComponentInChildren<Text>(true);
            if (txt != null) txt.color = on
                ? new Color(1f, 0.88f, 0.46f, 1f)
                : new Color(0.79f, 0.81f, 0.82f, 1f);
        }
    }

    /// Маленькая пиксельная иконка вкладки: монитор, нота или геймпад.
    private static void TabIcon(Transform parent, int kind)
    {
        var c = new Color(0.80f, 0.82f, 0.83f, 1f);
        var dark = new Color(0.10f, 0.11f, 0.12f, 1f);
        if (kind == 0)
        {
            // Монитор: экран, ножка и подставка.
            Decor(parent, "IconSc", new Vector2(-84f, 3f), new Vector2(22f, 15f), c);
            Decor(parent, "IconScIn", new Vector2(-84f, 3f), new Vector2(17f, 10f), dark);
            Decor(parent, "IconLeg", new Vector2(-84f, -7f), new Vector2(4f, 5f), c);
            Decor(parent, "IconBase", new Vector2(-84f, -10f), new Vector2(14f, 3f), c);
        }
        else if (kind == 1)
        {
            // Нота: головка, штиль и флажок.
            Decor(parent, "IconHead", new Vector2(-88f, -5f), new Vector2(9f, 7f), c);
            Decor(parent, "IconStem", new Vector2(-83f, 2f), new Vector2(3f, 16f), c);
            Decor(parent, "IconFlag", new Vector2(-78f, 8f), new Vector2(9f, 4f), c);
        }
        else
        {
            // Геймпад: корпус и две точки кнопок.
            Decor(parent, "IconBody", new Vector2(-84f, 0f), new Vector2(26f, 13f), c);
            Decor(parent, "IconL", new Vector2(-91f, 0f), new Vector2(4f, 4f), dark);
            Decor(parent, "IconR", new Vector2(-77f, 0f), new Vector2(4f, 4f), dark);
        }
    }

    private void BuildSettingsPanel()
    {
        _settingsPanel = Dim(_canvas.transform, "SettingsPanel");

        // Настройки открываются ПОВЕРХ игры: только лёгкое затемнение кадра.
        var settingsDim = _settingsPanel.GetComponent<Image>();
        if (settingsDim != null) settingsDim.color = new Color(0f, 0f, 0f, 0.12f);

        // Вся вёрстка — в «идеальных» 820×780, FitSettingsBox() масштабирует
        // коробку целиком под канву (телефон 20:9 не обрезает низ).
        const float boxW = 820f;
        const float boxH = 780f;
        var box = new GameObject("SettingsBox", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(_settingsPanel.transform, false);
        var brt = box.GetComponent<RectTransform>();
        brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
        brt.pivot = new Vector2(0.5f, 0.5f);
        brt.anchoredPosition = Vector2.zero;
        brt.sizeDelta = new Vector2(boxW, boxH);
        // «Жестяная» панель: комната видна вокруг и чуть сквозь неё.
        box.GetComponent<Image>().color = new Color(0.13f, 0.16f, 0.18f, 0.88f);
        _settingsBox = brt;

        var font = UIFont();
        var metal = new Color(0.45f, 0.48f, 0.50f, 1f);
        var metalDark = new Color(0.05f, 0.07f, 0.08f, 0.95f);
        var groove = new Color(0.30f, 0.33f, 0.35f, 0.9f);

        // --- Рамка: светлый кант, тёмная канавка, внутренний кант ---
        Decor(box.transform, "FrameTop", new Vector2(0f, 387f), new Vector2(boxW, 6f), metal);
        Decor(box.transform, "FrameBottom", new Vector2(0f, -387f), new Vector2(boxW, 6f), metal);
        Decor(box.transform, "FrameLeft", new Vector2(-407f, 0f), new Vector2(6f, boxH), metal);
        Decor(box.transform, "FrameRight", new Vector2(407f, 0f), new Vector2(6f, boxH), metal);
        Decor(box.transform, "GrooveTop", new Vector2(0f, 378f), new Vector2(796f, 3f), metalDark);
        Decor(box.transform, "GrooveBottom", new Vector2(0f, -378f), new Vector2(796f, 3f), metalDark);
        Decor(box.transform, "GrooveLeft", new Vector2(-398f, 0f), new Vector2(3f, 750f), metalDark);
        Decor(box.transform, "GrooveRight", new Vector2(398f, 0f), new Vector2(3f, 750f), metalDark);
        // Заклёпки по углам.
        for (var sx = -1; sx <= 1; sx += 2)
            for (var sy = -1; sy <= 1; sy += 2)
            {
                Decor(box.transform, "Rivet", new Vector2(sx * 388f, sy * 368f),
                    new Vector2(12f, 12f), metal);
                Decor(box.transform, "RivetDot", new Vector2(sx * 388f, sy * 368f),
                    new Vector2(5f, 5f), metalDark);
            }

        // --- Табличка «НАСТРОЙКИ» внутри панели, чтобы на маленьком экране
        // текст не уезжал за верхний край ---
        Decor(box.transform, "PlateBorder", new Vector2(0f, 348f), new Vector2(430f, 62f), metal);
        Decor(box.transform, "Plate", new Vector2(0f, 348f), new Vector2(422f, 54f),
            new Color(0.07f, 0.09f, 0.10f, 0.97f));
        var title = Label(box.transform, "НАСТРОЙКИ", new Vector2(0f, 348f),
            new Vector2(370f, 44f), 32, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;

        // --- Вкладки: ГРАФИКА / ЗВУК / ИГРА с иконками ---
        _settingsTabs = new Button[3];
        _settingsPages = new GameObject[3];
        var tabNames = new[] { "ГРАФИКА", "ЗВУК", "ИГРА" };
        for (var i = 0; i < 3; i++)
        {
            var btn = MakeButton(box.transform, "SettingsTab" + i, tabNames[i],
                new Vector2(-250f + i * 250f, 296f), new Vector2(236f, 46f));
            var tl = btn.GetComponentInChildren<Text>();
            if (tl != null)
            {
                tl.font = font;
                tl.fontSize = 22;
                tl.fontStyle = FontStyle.Bold;
                var trt = tl.GetComponent<RectTransform>();
                trt.sizeDelta = new Vector2(170f, 42f);
                trt.anchoredPosition = new Vector2(26f, 0f);
            }
            TabIcon(btn.transform, i);
            _settingsTabs[i] = btn;
            var idx = i;
            btn.onClick.AddListener(() => SelectSettingsTab(idx));
        }

        // --- Внутренняя панель со строками ---
        var content = new GameObject("SettingsContent", typeof(RectTransform), typeof(Image));
        content.transform.SetParent(box.transform, false);
        var crt = content.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
        crt.pivot = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = new Vector2(0f, -28f);
        crt.sizeDelta = new Vector2(760f, 612f);
        var cimg = content.GetComponent<Image>();
        cimg.color = new Color(0.045f, 0.055f, 0.065f, 0.78f);
        cimg.raycastTarget = false;
        Decor(content.transform, "EdgeT", new Vector2(0f, 309f), new Vector2(760f, 2f), groove);
        Decor(content.transform, "EdgeB", new Vector2(0f, -309f), new Vector2(760f, 2f), groove);
        Decor(content.transform, "EdgeL", new Vector2(-379f, 0f), new Vector2(2f, 620f), groove);
        Decor(content.transform, "EdgeR", new Vector2(379f, 0f), new Vector2(2f, 620f), groove);

        for (var i = 0; i < 3; i++) _settingsPages[i] = SettingsPage(content.transform, "Page" + i);
        var gfx = _settingsPages[0].transform;
        var snd = _settingsPages[1].transform;
        var game = _settingsPages[2].transform;
        const float row0 = 248f;
        const float step = 41f;
        float y;

        // --- ГРАФИКА ---
        y = row0;
        SettingsRow(gfx, "Качество", y);
        var quality = MakeChoice(gfx, "QualityChoice", new Vector2(150f, y), new Vector2(330f, 36f));
        y -= step;
        SettingsRow(gfx, "Разрешение", y);
        var resolution = MakeChoice(gfx, "ResolutionChoice", new Vector2(150f, y), new Vector2(330f, 36f));
        y -= step;
        var fullscreen = SettingsToggle(gfx, "FullscreenToggle", "Полноэкранный режим", y);
        y -= step;
        var vsync = SettingsToggle(gfx, "VSyncToggle", "VSync", y);
        y -= step;
        SettingsRow(gfx, "Тени", y);
        var shadows = MakeChoice(gfx, "ShadowsChoice", new Vector2(150f, y), new Vector2(330f, 36f));
        y -= step;
        SettingsRow(gfx, "Антиалиасинг", y);
        var aa = MakeChoice(gfx, "AntiAliasingChoice", new Vector2(150f, y), new Vector2(330f, 36f));
        y -= step;
        SettingsRow(gfx, "Дальность", y);
        var draw = SettingsSlider(gfx, "DrawDistanceSlider", y);
        y -= step;
        var showFps = SettingsToggle(gfx, "ShowFpsToggle", "Показывать FPS", y);
        y -= step;
        var post = SettingsToggle(gfx, "PostToggle", "Постобработка", y);
        y -= step;
        SettingsRow(gfx, "Пикселизация", y);
        var pixel = MakeChoice(gfx, "PixelChoice", new Vector2(150f, y), new Vector2(330f, 36f));

        // --- ЗВУК ---
        y = row0;
        SettingsRow(snd, "Музыка", y);
        var music = SettingsSlider(snd, "MusicVolumeSlider", y);
        y -= step;
        SettingsRow(snd, "Звуки", y);
        var sfx = SettingsSlider(snd, "SfxVolumeSlider", y);
        y -= step;
        var mute = SettingsToggle(snd, "MusicOnToggle", "Музыка (вкл)", y);

        // --- ИГРА ---
        y = row0;
        // На ПК — чувствительность мыши, на телефоне — размер экранных кнопок.
        sensLabel = SettingsRow(game, "Мышь", y);
        var sens = SettingsSlider(game, "SensitivitySlider", y);
        sens.gameObject.SetActive(!MobileLayout());
        sensLabel.gameObject.SetActive(!MobileLayout());
        btnLabel = SettingsRow(game, "Кнопки", y);
        var btnSize = SettingsSlider(game, "ButtonSizeSlider", y);
        btnSize.gameObject.SetActive(MobileLayout());
        btnLabel.gameObject.SetActive(MobileLayout());

        // --- Назад со стрелкой слева ---
        var back = MakeButton(box.transform, "BackButton", "< Назад",
            new Vector2(0f, -352f), new Vector2(280f, 48f));

        // Единый стиль контролов, потом точечные переопределения под референс.
        StylePanel(box.transform, font);
        title.color = new Color(1f, 0.87f, 0.45f, 1f);

        // Ни одна подпись не должна вылезать за свою строку/край экрана:
        // Press Start 2P широкий, а на телефоне коробка ужимается. Best Fit
        // уменьшает кегль до размера прямоугольника, не перенося текст.
        var boxTexts = box.GetComponentsInChildren<Text>(true);
        for (var i = 0; i < boxTexts.Length; i++)
        {
            var tx = boxTexts[i];
            tx.horizontalOverflow = HorizontalWrapMode.Wrap;
            tx.verticalOverflow = VerticalWrapMode.Truncate;
            tx.resizeTextForBestFit = true;
            tx.resizeTextMinSize = 11;
            tx.resizeTextMaxSize = Mathf.Max(14, tx.fontSize);
        }

        // Чекбоксы: тёмный квадрат, белая галочка, светлая рамка.
        var toggles = box.GetComponentsInChildren<Toggle>(true);
        for (var i = 0; i < toggles.Length; i++)
        {
            var tbg = toggles[i].transform.Find("Background");
            if (tbg != null)
            {
                var timg = tbg.GetComponent<Image>();
                if (timg != null)
                {
                    timg.color = new Color(0.09f, 0.10f, 0.11f, 1f);
                    if (timg.GetComponent<Outline>() == null)
                    {
                        var o = timg.gameObject.AddComponent<Outline>();
                        o.effectColor = new Color(0.45f, 0.47f, 0.48f, 0.95f);
                        o.effectDistance = new Vector2(1.6f, -1.6f);
                    }
                }
            }
            if (toggles[i].graphic != null)
                toggles[i].graphic.color = new Color(0.93f, 0.93f, 0.90f, 1f);
        }

        // Слайдеры: золотая полупрозрачная заливка поверх штрихов, светлая
        // ручка — заполненная часть читается, сегменты не исчезают.
        var sliders = box.GetComponentsInChildren<Slider>(true);
        for (var i = 0; i < sliders.Length; i++)
        {
            if (sliders[i].fillRect != null)
            {
                var fi = sliders[i].fillRect.GetComponent<Image>();
                if (fi != null) fi.color = new Color(0.66f, 0.57f, 0.30f, 0.38f);
            }
            if (sliders[i].handleRect != null)
            {
                var hi = sliders[i].handleRect.GetComponent<Image>();
                if (hi != null) hi.color = new Color(0.92f, 0.92f, 0.89f, 1f);
            }
        }

        // «Назад» — тёмная кнопка со светлой рамкой, как на референсе.
        var backImg = back.GetComponent<Image>();
        if (backImg != null)
        {
            backImg.sprite = null;
            backImg.type = Image.Type.Simple;
            backImg.color = new Color(0.14f, 0.16f, 0.18f, 1f);
        }
        var backRt = back.GetComponent<RectTransform>();
        Decor(backRt, "BackEdgeT", new Vector2(0f, 23f), new Vector2(280f, 2f), metal);
        Decor(backRt, "BackEdgeB", new Vector2(0f, -23f), new Vector2(280f, 2f), metal);
        Decor(backRt, "BackEdgeL", new Vector2(-139f, 0f), new Vector2(2f, 48f), metal);
        Decor(backRt, "BackEdgeR", new Vector2(139f, 0f), new Vector2(2f, 48f), metal);

        SelectSettingsTab(0);

        // Раздаём ссылки в SettingsUI.
        _settings.QualityRow = quality;
        _settings.ResolutionRow = resolution;
        _settings.FullscreenToggle = fullscreen.GetComponent<Toggle>();
        _settings.VSyncToggle = vsync.GetComponent<Toggle>();
        _settings.ShadowsRow = shadows;
        _settings.AntiAliasingRow = aa;
        _settings.DrawDistanceSlider = draw.GetComponent<Slider>();
        _settings.MusicVolumeSlider = music.GetComponent<Slider>();
        _settings.SfxVolumeSlider = sfx.GetComponent<Slider>();
        if (sens != null) _settings.SensitivitySlider = sens.GetComponent<Slider>();
        _settings.ButtonSizeSlider = btnSize != null ? btnSize.GetComponent<Slider>() : null;
        _settings.MusicOnToggle = mute.GetComponent<Toggle>();
        _settings.ShowFpsToggle = showFps.GetComponent<Toggle>();
        _settings.PostToggle = post.GetComponent<Toggle>();
        _settings.PixelRow = pixel;
        _settings.BackButton = back;

        _settingsPanel.SetActive(false);
    }

    /// Админ-меню (TAB): на каждую комнату — две кнопки, БЭКРУМС и ОБЫЧНЫЙ.
    /// Клик мгновенно переносит на выбранный уровень в нужный мир.
    /// Подгоняет админ-панель под размер окна.
    ///
    /// Панель свёрстана в «идеальных» единицах канвы (сетка 5×300 = 1596 px
    /// плюс заголовок и кнопки). На маленьком окне это шире экрана, и правый
    /// столбец с «Закрыть» уезжал за край. Здесь считаем реальные границы
    /// содержимого, масштабируем контейнер и центрируем его.
    private void FitAdminPanel()
    {
        if (_adminContent == null) return;

        // Границы содержимого по дочерним элементам: все они позиционируются
        // от центра контейнера через Place().
        var minX = float.MaxValue;
        var maxX = float.MinValue;
        var minY = float.MaxValue;
        var maxY = float.MinValue;
        var any = false;

        for (var i = 0; i < _adminContent.childCount; i++)
        {
            var ch = _adminContent.GetChild(i) as RectTransform;
            if (ch == null) continue;

            var c = ch.anchoredPosition;
            var sz = ch.sizeDelta;
            var x0 = c.x - sz.x * 0.5f;
            var x1 = c.x + sz.x * 0.5f;
            var y0 = c.y - sz.y * 0.5f;
            var y1 = c.y + sz.y * 0.5f;

            if (x0 < minX) minX = x0;
            if (x1 > maxX) maxX = x1;
            if (y0 < minY) minY = y0;
            if (y1 > maxY) maxY = y1;
            any = true;
        }
        if (!any) return;

        var needW = maxX - minX;
        var needH = maxY - minY;
        if (needW < 1f || needH < 1f) return;

        // Доступная область канвы (в её собственных единицах).
        var w = CanvasWidth();
        var h = CanvasHeight();

        const float pad = 40f;
        var scale = Mathf.Min(1f, Mathf.Min((w - pad) / needW, (h - pad) / needH));
        scale = Mathf.Clamp(scale, 0.35f, 1f);

        _adminContent.localScale = new Vector3(scale, scale, 1f);

        // Диагностика: видно, во что реально ужалась панель и хватает ли места.
        Debug.Log(string.Format(
            "ADMIN FIT: scale={0:F3} need={1:F0}x{2:F0} avail={3:F0}x{4:F0}",
            scale, needW, needH, w, h));

        // Центрируем: центр содержимого не в (0,0) — заголовок выше, «Закрыть» ниже.
        var cx = (minX + maxX) * 0.5f;
        var cy = (minY + maxY) * 0.5f;
        _adminContent.anchoredPosition = new Vector2(-cx * scale, -cy * scale);
    }

    private void BuildAdminPanel()
    {
        _adminPanel = Dim(_canvas.transform, "AdminPanel");

        // Полупрозрачный фон: только лёгкое затемнение кадра, комната остаётся
        // видна. Второй слой (AddDimBackground) убран — вместе с Dim он давал
        // 0.72 + 0.78 и экран становился почти чёрным.
        var adminDim = _adminPanel.GetComponent<Image>();
        if (adminDim != null) adminDim.color = new Color(0f, 0f, 0f, 0.25f);

        var font = UIFont();

        // Контейнер содержимого: всё лежит в нём, и его можно масштабировать
        // целиком под размер окна. Без этого панель рассчитана на одну
        // «идеальную» ширину и на маленьком окне уезжает за края.
        var contentGo = new GameObject("AdminContent", typeof(RectTransform));
        contentGo.transform.SetParent(_adminPanel.transform, false);
        _adminContent = contentGo.GetComponent<RectTransform>();
        _adminContent.anchorMin = _adminContent.anchorMax = new Vector2(0.5f, 0.5f);
        _adminContent.pivot = new Vector2(0.5f, 0.5f);
        _adminContent.anchoredPosition = Vector2.zero;
        _adminContent.sizeDelta = Vector2.zero;

        Label(_adminContent, "АДМИН — ВЫБОР УРОВНЯ", new Vector2(0f, 490f),
            new Vector2(1400f, 70f), 44, TextAnchor.MiddleCenter);

        // --- Настройки игрока: скорость и флай-мод ---
        var skin = Skin();
        // Подписи и подсказки здесь короткие: Press Start 2P широкий
        // (символ ~1.4 кегля), и длинные строки наезжали на слайдер/кнопки.
        Label(_adminContent, "Скорость", new Vector2(-750f, 412f),
            new Vector2(260f, 40f), 26, TextAnchor.MiddleRight);
        var speed = DefaultControls.CreateSlider(skin);
        speed.name = "AdminSpeedSlider";
        Place(speed, _adminContent, new Vector2(-390f, 412f), new Vector2(400f, 30f));
        FixFonts(speed, font);
        var slider = speed.GetComponent<Slider>();
        slider.minValue = 0.5f;
        slider.maxValue = 10f;
        slider.wholeNumbers = false;
        slider.value = 1f;
        var speedVal = Label(_adminContent, "x1.0", new Vector2(-110f, 412f),
            new Vector2(120f, 40f), 26, TextAnchor.MiddleLeft);
        speedVal.color = new Color(0.9f, 0.9f, 0.7f);
        slider.onValueChanged.AddListener(v =>
        {
            speedVal.text = "x" + v.ToString("0.0");
            var p = Player();
            if (p != null) p.SpeedMultiplier = v;
        });

        var flyToggle = DefaultControls.CreateToggle(skin);
        flyToggle.name = "AdminFlyToggle";
        Place(flyToggle, _adminContent, new Vector2(-690f, 336f), new Vector2(380f, 48f));
        var flyText = flyToggle.GetComponentInChildren<Text>();
        if (flyText != null) { flyText.text = "Флай-мод"; flyText.font = font; flyText.fontSize = 26; }
        flyToggle.GetComponent<Toggle>().onValueChanged.AddListener(v =>
        {
            var p = Player();
            if (p != null) p.FlyMode = v;
        });
        var flyHint = Label(_adminContent, "Space — вверх, Ctrl — вниз", new Vector2(-90f, 336f),
            new Vector2(760f, 40f), 22, TextAnchor.MiddleLeft);
        flyHint.color = new Color(0.8f, 0.85f, 0.9f);

        // --- Выдать доски для строительства ---
        var planksBtn = MakeButton(_adminContent, "AdminPlanksButton",
            "Выдать 100 досок", new Vector2(660f, 412f), new Vector2(400f, 70f));
        StyleButtonColor(planksBtn, new Color(0.22f, 0.30f, 0.18f, 0.95f), font);
        var planksLabel = planksBtn.GetComponentInChildren<Text>();
        if (planksLabel != null) planksLabel.fontSize = 22;
        planksBtn.onClick.AddListener(() =>
        {
            BuildTool.AddPlanks(100);
            if (GameBootstrap.I != null)
                GameBootstrap.I.Toast("Выдано 100 досок. Всего: " + BuildTool.Planks, 3f);
        });

        // --- Выдать молоток ---
        // Нужно, если молоток потерян в комнате: без него не построить доску,
        // а значит и не пройти дальше.
        var hammerBtn = MakeButton(_adminContent, "AdminHammerButton",
            "Выдать молоток", new Vector2(660f, 336f), new Vector2(400f, 70f));
        StyleButtonColor(hammerBtn, new Color(0.30f, 0.26f, 0.14f, 0.95f), font);
        var hammerLabel = hammerBtn.GetComponentInChildren<Text>();
        if (hammerLabel != null) hammerLabel.fontSize = 22;
        hammerBtn.onClick.AddListener(() =>
        {
            if (BuildTool.I != null)
            {
                BuildTool.I.GrantHammer();
                if (GameBootstrap.I != null)
                    GameBootstrap.I.Toast("Молоток выдан.", 3f);
            }
        });
        // Стиль контролов админ-панели (Scene, не SettingsPanel).
        StylePanel(_adminContent, font);

        var names = RoomBuilder.StageNames;
        var cols = 5;
        var bw = 340f;        // ширина ячейки комнаты
        var bh = 150f;        // высота ячейки (имя + две кнопки)
        var gapX = 24f;
        var gapY = 26f;
        var totalW = cols * bw + (cols - 1) * gapX;
        var rows = Mathf.CeilToInt(names.Length / (float)cols);

        for (var i = 0; i < names.Length; i++)
        {
            var c = i % cols;
            var r = i / cols;
            var cx = -totalW * 0.5f + bw * 0.5f + c * (bw + gapX);
            var cy = 230f - r * (bh + gapY);

            var idx = i;

            var title = Label(_adminContent, names[i],
                new Vector2(cx, cy + 42f), new Vector2(bw, 40f), 26, TextAnchor.MiddleCenter);
            title.fontStyle = FontStyle.Bold;
            title.color = new Color(0.96f, 0.92f, 0.66f);

            var halfW = (bw - 12f) * 0.5f;
            var back = MakeButton(_adminContent, "AdminBack" + i, "Бэкрумс",
                new Vector2(cx - halfW * 0.5f - 3f, cy - 30f), new Vector2(halfW, 62f));
            StyleButtonColor(back, new Color(0.34f, 0.28f, 0.10f, 0.95f), font);
            var bl = back.GetComponentInChildren<Text>();
            if (bl != null) bl.fontSize = 18;
            back.onClick.AddListener(() => JumpTo(idx, true));

            var real = MakeButton(_adminContent, "AdminReal" + i, "Обычный",
                new Vector2(cx + halfW * 0.5f + 3f, cy - 30f), new Vector2(halfW, 62f));
            StyleButtonColor(real, new Color(0.18f, 0.22f, 0.30f, 0.95f), font);
            var rl = real.GetComponentInChildren<Text>();
            if (rl != null) rl.fontSize = 18;
            real.onClick.AddListener(() => JumpTo(idx, false));
        }

        var close = MakeButton(_adminContent, "AdminClose", "Закрыть",
            new Vector2(0f, 230f - (rows - 1) * (bh + gapY) - 30f - 80f), new Vector2(300f, 64f));
        StyleButtonColor(close, new Color(0.30f, 0.16f, 0.16f, 0.95f), font);
        close.onClick.AddListener(() => SetScreen(MenuScreen.None));

        _adminPanel.SetActive(false);
    }

    /// Перейти на выбранный уровень в нужный мир и закрыть админ-меню.
    private void JumpTo(int index, bool backrooms)
    {
        SetScreen(MenuScreen.None);
        var b = GameBootstrap.I;
        if (b != null) b.JumpToStage(index, backrooms);
    }

    /// Игрок текущей сцены (для админ-настроек).
    private static PlayerController Player()
    {
        var b = GameBootstrap.I;
        return b != null ? b.Player : null;
    }

    /// Сброс в лог всех текстов UI: имя, содержимое, цвет, экранная позиция.
    /// Нужен для диагностики видимости без глаз.
    public void DumpUI()
    {
        if (_canvas == null) { Debug.Log("DUMP: нет canvas"); return; }
        var texts = _canvas.GetComponentsInChildren<Text>(true);
        Debug.Log("DUMP: текстов=" + texts.Length);
        for (var i = 0; i < texts.Length; i++)
        {
            var t = texts[i];
            var rt = t.rectTransform;
            var wp = rt.position;
            var vis = t.gameObject.activeInHierarchy && t.color.a > 0.01f;
            Debug.Log(string.Format(
                "DUMP {0}: '{1}' color=({2:F2},{3:F2},{4:F2},{5:F2}) pos=({6:F0},{7:F0}) active={8} fontSize={9} font={10}",
                t.name, t.text, t.color.r, t.color.g, t.color.b, t.color.a,
                wp.x, wp.y, vis, t.fontSize, t.font != null));
        }

        // Ряды выбора: после заполнения значение обязано быть непустым.
        var rows = _canvas.GetComponentsInChildren<ChoiceRow>(true);
        Debug.Log("DUMP: рядов выбора=" + rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var lbl = rows[i].ValueLabel;
            Debug.Log(string.Format(
                "DUMPC {0}: text='{1}' len={2} color=({3:F2},{4:F2},{5:F2}) size={6} active={7}",
                rows[i].name, lbl != null ? lbl.text : "<нет Text>",
                lbl != null && lbl.text != null ? lbl.text.Length : -1,
                lbl != null ? lbl.color.r : 0f, lbl != null ? lbl.color.g : 0f,
                lbl != null ? lbl.color.b : 0f,
                lbl != null ? lbl.fontSize : 0,
                lbl != null && lbl.gameObject.activeInHierarchy));
        }

        // Состояние меню: какой экран показан и стоит ли время.
        Debug.Log(string.Format("MENUS: screen={0} title={1} pause={2} settings={3} timeScale={4:F2} isPaused={5}",
            _screen,
            _titlePanel != null && _titlePanel.activeSelf,
            _pausePanel != null && _pausePanel.activeSelf,
            _settingsPanel != null && _settingsPanel.activeSelf,
            Time.timeScale, IsPaused));
    }

    /// Проставляет шрифт всем Text внутри созданного контрола (у Dropdown это
    /// и заголовок, и элементы списка-шаблона).
    private static void FixFonts(GameObject root, Font font)
    {
        var texts = root.GetComponentsInChildren<Text>(true);
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i].font = font;
            if (texts[i].fontSize < 20) texts[i].fontSize = 22;
        }
    }

    /// Палитра состояний кнопки/слайдера. transition обязан быть ColorTint:
    /// при Transition.None Unity вообще не красит targetGraphic, и контрол
    /// не реагирует на курсор — выглядит «мёртвым». Цвета здесь
    /// МНОЖАТСЯ на цвет Image, поэтому базовый оттенок сохраняется, а
    /// подсветка только осветляет его.
    private static void TintStates(Selectable s, float normal, float highlighted, float pressed, float disabled)
    {
        if (s == null) return;
        s.transition = Selectable.Transition.ColorTint;
        var cb = s.colors;
        cb.normalColor = new Color(normal, normal, normal, 1f);
        cb.highlightedColor = new Color(highlighted, highlighted, highlighted, 1f);
        cb.selectedColor = cb.highlightedColor;
        cb.pressedColor = new Color(pressed, pressed, pressed, 1f);
        cb.disabledColor = new Color(disabled, disabled, disabled, 0.75f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.06f;
        s.colors = cb;
    }

    /// Тумблер: Toggle рисует «вкл/выкл» именно через цвета перехода —
    /// normalColor для включённого и disabledColor для выключенного. Поэтому
    /// normalColor белый (галочка видна), disabledColor прозрачный (галочка
    /// скрыта). Background красится отдельно и переходом не трогается.
    private static void ToggleStates(Toggle t)
    {
        if (t == null) return;
        t.transition = Selectable.Transition.ColorTint;
        var cb = t.colors;
        cb.normalColor = Color.white;                             // вкл
        cb.highlightedColor = new Color(1.3f, 1.3f, 1.3f, 1f);    // курсор
        cb.selectedColor = cb.highlightedColor;
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        cb.disabledColor = new Color(1f, 1f, 1f, 0f);             // выкл
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.06f;
        t.colors = cb;
    }

    /// Приводит контролы к тёмному стилю с белым текстом. DefaultControls красит
    /// текст в тёмно-серый (50,50,50) и светлые фоны — на тёмной панели меню это
    /// нечитаемо, поэтому перекрашиваем всё явно. Элементы, оформленные самим
    /// PauseMenuController (ChoiceRow и его стрелки), не трогаем.
    private static void StylePanel(Transform box, Font font)
    {
        var rows = new System.Collections.Generic.HashSet<Text>();
        var rowButtons = new System.Collections.Generic.HashSet<Button>();
        var crs = box.GetComponentsInChildren<ChoiceRow>(true);
        for (var i = 0; i < crs.Length; i++)
        {
            if (crs[i].ValueLabel != null) rows.Add(crs[i].ValueLabel);
            if (crs[i].PrevButton != null) rowButtons.Add(crs[i].PrevButton);
            if (crs[i].NextButton != null) rowButtons.Add(crs[i].NextButton);
        }

        // 1) Все подписи — белые.
        var texts = box.GetComponentsInChildren<Text>(true);
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i].color = Color.white;
            if (texts[i].font == null) texts[i].font = font;
        }

        // 2) Кнопки: тёмный фон, реакция на курсор через ColorBlock.
        var buttons = box.GetComponentsInChildren<Button>(true);
        for (var i = 0; i < buttons.Length; i++)
        {
            if (rowButtons.Contains(buttons[i])) continue;   // стрелки ChoiceRow
            TintStates(buttons[i], 1f, 1.3f, 0.82f, 0.5f);
            var img = buttons[i].GetComponent<Image>();
            if (img != null) img.color = new Color(0.22f, 0.22f, 0.26f, 1f);
        }

        // 3) Тумблеры: светлая рамка, тёмная галочка и подпись.
        var toggles = box.GetComponentsInChildren<Toggle>(true);
        for (var i = 0; i < toggles.Length; i++)
        {
            ToggleStates(toggles[i]);
            var bg = toggles[i].transform.Find("Background");
            if (bg != null)
            {
                var bgImg = bg.GetComponent<Image>();
                if (bgImg != null) bgImg.color = new Color(0.90f, 0.90f, 0.92f, 1f);
            }
            if (toggles[i].graphic != null) toggles[i].graphic.color = new Color(0.06f, 0.06f, 0.07f, 1f);
            var tl = toggles[i].GetComponentInChildren<Text>(true);
            if (tl != null)
            {
                tl.color = new Color(0.92f, 0.92f, 0.94f, 1f);
                if (tl.font == null) tl.font = font;
            }
        }

        // 4) Слайдеры: тёмный трек, светлая заливка, белая ручка.
        var sliders = box.GetComponentsInChildren<Slider>(true);
        for (var i = 0; i < sliders.Length; i++)
        {
            TintStates(sliders[i], 1f, 1.25f, 0.85f, 0.5f);
            if (sliders[i].fillRect != null)
            {
                var fi = sliders[i].fillRect.GetComponent<Image>();
                if (fi != null) fi.color = new Color(0.85f, 0.85f, 0.7f, 1f);
            }
            if (sliders[i].handleRect != null)
            {
                var hi = sliders[i].handleRect.GetComponent<Image>();
                if (hi != null) hi.color = Color.white;
            }
            var bg = sliders[i].transform.Find("Background");
            if (bg != null) { var bi = bg.GetComponent<Image>(); if (bi != null) bi.color = new Color(0.16f, 0.16f, 0.19f, 1f); }
        }
    }
}

/// Подпись процента рядом со слайдером настроек (как «75%» на референсе).
public class SliderPercentText : MonoBehaviour
{
    public Slider Slider;
    public Text Label;
    private float _last = -1f;

    private void Update()
    {
        if (Slider == null || Label == null) return;
        var v = Slider.normalizedValue;
        if (Mathf.Abs(v - _last) < 0.0005f) return;
        _last = v;
        Label.text = Mathf.RoundToInt(v * 100f) + "%";
    }
}
