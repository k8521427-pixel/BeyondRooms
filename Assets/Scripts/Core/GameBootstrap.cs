using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Собирает уровень кодом и держит состояние игры.
///
/// Уровень состоит из нескольких «стадий». Каждая стадия — это ПАРА наложенных
/// комнат: бэкрумс (A) и «реальная» комната (B). Обе комнаты пары стоят в одних
/// и тех же координатах, активна всегда ровно одна. Поэтому [T] «переносит в ту
/// же точку» простым переключением, а копия блока встаёт ровно в те же X/Z,
/// что и оригинал.
///
/// Головоломка стадии: в реальной комнате поставить блок(и) так, чтобы копия
/// в бэкрумсе встала под выходом в стене; затем залезть на копию и вылезти в
/// проём. В комнате 2 выход выше — там надо сложить два блока друг на друга.
public class GameBootstrap : MonoBehaviour
{
    public enum Phase { Intro, Play, End }

    public static GameBootstrap I;

    public Phase State = Phase.Intro;
    public PlayerController Player;

    /// Игрок сейчас в бэкрумсе?
    public bool InBackrooms = true;

    public const float IntroSeconds = 5f;

    /// Сколько секунд после входа в комнату держать задание на экране.
    private const float ObjectiveSeconds = 8f;
    /// Пауза, в течение которой трещина не срабатывает повторно (с).
    /// Без неё игрок остаётся стоять у той же точки и следующим нажатием
    /// сразу уходит обратно — переход читался бы как «мигание».
    private const float CrackLockSeconds = 0.6f;

    /// Имя корневого объекта сцена с комнатами (его создаёт меню
    /// «Комнаты/Построить комнаты в сцене»).
    public const string RoomSceneRoot = "Rooms";

    /// Описание одной стадии: пара наложенных комнат и её головоломка.
    public class Stage
    {
        public string Name;
        public float ExitBottom;
        public float ExitTop;
        public Transform Back;       // бэкрумс
        public Transform Real;       // реальная комната
        public Cabinet[] Blocks;     // блоки в реальной комнате
        public Vector3 ExitGoal;     // куда встать блоку (зависит от габаритов)
        public float AdvanceX;       // отметка X, за которой стадия пройдена
        public bool ExitEast;        // выход в восточной стене (иначе западной)
        public Vector3 CrackPos;     // мировая точка неоновой трещины (реальный мир)
        public bool HasCrack;        // есть ли в комнате трещина в бэкрумс
        public Transform[] Copies;   // их копии в бэкрумсе
    }

    public Stage[] Stages;
    public int StageIndex;

    public Stage Cur
    {
        get
        {
            if (Stages == null || StageIndex < 0 || StageIndex >= Stages.Length) return null;
            return Stages[StageIndex];
        }
    }

    /// Блоки текущей комнаты (в реальной комнате их может быть несколько).
    public Cabinet[] Blocks { get { return Cur != null ? Cur.Blocks : null; } }

    /// Первый блок — для удобства и совместимости.
    public Cabinet Cab
    {
        get { var b = Cur; return (b != null && b.Blocks.Length > 0) ? b.Blocks[0] : null; }
    }

    public const float TargetRadius = RoomBuilder.ExitRadius;

    private float _intro;
    /// true — это вступление первой комнаты (с заголовком и автопереносом в
    /// реальность). Для последующих комнат «осмотр» короткий, без текста.
    private bool _introFirst;

    /// Мобильное управление игрока: нужно, чтобы в интро показать кнопку
    /// «Пропустить» не только на телефоне, но и когда мобильный интерфейс
    /// включён вручную клавишей Y (MobileInput.ForceShow).
    private MobileInput _mobileInput;

    /// Когда вернуть движение после пропуска интро пробелом. Пауза нужна,
    /// чтобы то же нажатие пробела не сработало как прыжок в том же кадре:
    /// порядок Update у GameBootstrap и PlayerController не гарантирован.
    /// 0 — отложенного включения нет.
    private float _moveEnableAt;

    private string _toast = "";
    private float _toastUntil;

    /// Кэш строки «РЕАЛЬНОСТЬ 1 / 10»: собирать её каждый кадр в OnGUI —
    /// лишний мусор для GC, а на телефоне это заметные подёргивания.
    private string _areaText = "";
    private int _areaKey = -1;

    /// До какого времени держать на экране задание текущей комнаты.
    private float _objectiveUntil;
    /// До какого времени показывать подсказку по управлению.
    private float _hintUntil;
    private bool _winSound;
    /// До какого времени трещина «не отвечает» (см. CrackLockSeconds).
    private float _crackLockUntil;

    // --- Статистика прохождения -------------------------------------------
    /// Момент старта забега: Time.time растёт с загрузкой сцены, поэтому
    /// затраченное время = Time.time - _runStart.
    private float _runStart;
    /// Время финального забега (0 — ещё не финишировали).
    private float _runTime;

    private void Awake()
    {
        // Один бутстрап: второй создал бы второго игрока с вторым
        // мобильным интерфейсом поверх первого.
        if (I != null && I != this) { Destroy(gameObject); return; }
        I = this;

        // Android-ядро: сбросить настройки графики старых схем до всего
        // остального, чтобы сломанные значения не применились на старте.
        AndroidCore.SanitizeSavedGraphics();

        // Звук: берём готовые файлы (CC0), при их отсутствии — процедурные.
        Sfx.Ensure();
        if (Sfx.I != null) Sfx.I.OnCarpet = InBackrooms;
        // Потолок кадров раньше был жёстко 60, из-за чего с выключенным VSync
        // FPS всё равно не рос. На ПК верхняя граница теперь задаётся только
        // настройкой VSync (-1 = без ограничения), на телефоне оставляем 60,
        // чтобы не греть батарею.
        Application.targetFrameRate = Application.isMobilePlatform ? 60 : -1;
        QualitySettings.vSyncCount = 0;

        // Тени от ламп: нужны, чтобы блок отбрасывал тень на пол.
        ApplyMobileGraphics();

        // Ambient — ФЛАТ, без градиента.
        //
        // Trilight красит верх стены цветом «неба», а низ — цветом «земли».
        // На больших плоскостях это читается как перепад освещения: светлый низ,
        // тёмный верх, будто свет обрезан посередине стены. Плоский ambient
        // красит поверхность одинаково при любой ориентации — это и есть ровное
        // освещение во всех комнатах сразу.
        // Тёмный холодный ambient: раньше он был почти в полную яркость
        // (0.52) и заливал комнаты ровным светом — теней и настроения не
        // оставалось. Теперь ambient только «проявляет» силуэты в темноте,
        // а свет дают пятна ламп (см. TuneRoomLights).
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.17f, 0.165f, 0.19f);
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.reflectionIntensity = 0.3f;

        // Густой тёмный туман «пыли»: дальние углы тонут в темноте, глубина
        // зала читается сразу. Цвет чуть холоднее ambient — контраст с тёплой
        // лампой бэкрумса.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.030f;
        RenderSettings.fogColor = new Color(0.045f, 0.048f, 0.06f);

        BuildStages();

        // Игрок. На мобильных платформах добавляем виртуальное управление.
        var go = new GameObject("Player");
        Player = go.AddComponent<PlayerController>();
        go.AddComponent<PlayerInteractor>();

        _runStart = Time.time;
        Progress.StartRun();

        // MobileInput нужен и на ПК: клавиша Y включает мобильный интерфейс
        // для теста. На реальном телефоне он активен сразу.
        _mobileInput = go.AddComponent<MobileInput>();
        // Инвентарь и постройка доски молотком.
        go.AddComponent<BuildTool>();
        ApplyStageSpawn();
        Player.Teleport(Player.SpawnPos, Player.SpawnYaw);
        Player.Capture(true);
        if (!HasArg("-selftest") && !HasArg("-uicheck"))
            Gul.Spawn(Cur != null ? Cur.Back : null, Player, StageIndex);

        // Первые секунды ходить нельзя — только смотреть.
        Player.MoveEnabled = false;
        Player.LookEnabled = true;
        _intro = IntroSeconds;
        _introFirst = true;
        InBackrooms = true;

        // Музыка создаётся ДО UI: иначе SettingsUI.Refresh() не найдёт
        // MusicManager и тумблер/слайдер музыки не отразят реальное состояние.
        MusicManager.Ensure();

        // Меню паузы + настройки графики. Строят свой Canvas (Sort Order 100),
        // поэтому не конфликтуют с игровым IMGUI.
        var ui = new GameObject("PauseUI");
        // Изоляция шагов (Android-ядро): падение настроек не должно уносить
        // титульное меню. PauseMenuController сам добавит недостающие
        // компоненты, если какой-то шаг упал.
        AndroidCore.SafeAddComponent<GraphicsSettingsManager>(ui);
        AndroidCore.SafeAddComponent<SettingsUI>(ui);
        AndroidCore.SafeAddComponent<PauseMenuController>(ui);

        if (HasArg("-selftest")) StartCoroutine(SelfTest());
        if (HasArg("-uicheck")) StartCoroutine(UiCheck());
        if (HasArg("-shot")) StartCoroutine(Shot());
    }

    /// Снимок игрового вида без меню — чтобы смотреть картинку, а не угадывать
    /// её по настройкам света.
    ///
    ///   -shot <секунды> <файл> [yaw] [pitch]   снимок вида
    ///   -stage <номер>                          старт с нужной комнаты (0..9)
    private IEnumerator Shot()
    {
        var wait = 4f;
        var file = "shot.png";
        var yaw = float.NaN;
        var pitch = float.NaN;
        var stage = -1;

        var args = System.Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "-shot" && i + 2 < args.Length)
            {
                Num(args[i + 1], out wait);
                file = args[i + 2];
                if (i + 3 < args.Length) Num(args[i + 3], out yaw);
                if (i + 4 < args.Length) Num(args[i + 4], out pitch);
            }
            if (args[i] == "-stage" && i + 1 < args.Length)
                int.TryParse(args[i + 1], out stage);
        }

        // Мышь и ходьба выключены: кадр должен быть детерминированным.
        Player.MoveEnabled = false;
        Player.LookEnabled = false;

        // Вступление затемняет экран, поэтому проматываем его сразу. Update
        // сам переведёт игру в реальную комнату, когда счётчик дойдёт до нуля.
        _intro = 0.01f;
        yield return new WaitForSeconds(0.5f);

        if (stage >= 0)
        {
            StageIndex = Mathf.Clamp(stage, 0, Stages.Length - 1);
            ApplyStage(false);
            ApplyStageSpawn();
            Player.Teleport(Player.SpawnPos, Player.SpawnYaw);
            yield return new WaitForSeconds(0.3f);
        }

        // -pos X,Z [YAW]: поставить игрока в нужную точку (проверка света
        // вплотную к стене, мигания и теней с близкого расстояния).
        for (var pi = 0; pi < args.Length - 1; pi++)
        {
            if (args[pi] != "-pos") continue;
            var parts = args[pi + 1].Split(',');
            float px, pz;
            Num(parts[0], out px);
            Num(parts[1], out pz);
            if (parts.Length > 2 && !float.IsNaN(px) && !float.IsNaN(pz))
            {
                float pyaw;
                Num(parts[2], out pyaw);
                Player.Teleport(new Vector3(px, Player.SpawnPos.y, pz),
                    float.IsNaN(pyaw) ? Player.SpawnYaw : pyaw);
            }
            break;
        }

        ApplyShotView(yaw, pitch);

        // -backrooms: перед снимком перейти в бэкрумс текущей комнаты.
        // Без этого -stage открывает реальную комнату, а Гул живёт в бэкрумсе.
        //
        // Переход делается ДО ожидания: SwitchTo заново создаёт Гула, и если
        // сделать это после, снимок придёт через доли секунды после спавна —
        // монстр будет ещё стоять на месте, сколько бы мы ни ждали.
        if (HasArg("-backrooms"))
        {
            SwitchTo(true);
            ApplyShotView(yaw, pitch);
            yield return new WaitForSeconds(0.4f);
        }

        yield return new WaitForSeconds(Mathf.Max(0.2f, wait));
        ApplyShotView(yaw, pitch);

        // -pause: перед снимком открыть меню паузы (проверка раскладки UI).
        if (HasArg("-pause"))
        {
            var pm = Object.FindFirstObjectByType<PauseMenuController>();
            if (pm != null) pm.TogglePause();
            // Реальное время: пауза ставит timeScale = 0, обычное ожидание
            // не отсчитает ни секунды, и процесс со снимком зависнет.
            yield return new WaitForSecondsRealtime(0.4f);
        }

        // -title: перед снимком показать титульный экран.
        // Ждём в реальном времени: на экране меню timeScale = 0, и обычный
        // WaitForSeconds не отсчитает ни секунды.
        if (HasArg("-title"))
        {
            var pmTitle = Object.FindFirstObjectByType<PauseMenuController>();
            if (pmTitle != null) pmTitle.ShowTitle();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // -resize ШxВ: принудительно поменять размер окна перед снимком.
        // Нужно для проверки UI на разных размерах: обычные аргументы Unity
        // перебиваются настройками разрешения из PlayerPrefs.
        var argsShot = System.Environment.GetCommandLineArgs();
        for (var ai = 0; ai < argsShot.Length - 1; ai++)
        {
            if (argsShot[ai] != "-resize") continue;
            var parts = argsShot[ai + 1].Split('x', 'X');
            int rw, rh;
            if (parts.Length == 2 && int.TryParse(parts[0], out rw) && int.TryParse(parts[1], out rh)
                && rw > 100 && rh > 100)
            {
                Screen.SetResolution(rw, rh, FullScreenMode.Windowed);
                yield return new WaitForSecondsRealtime(0.6f);
            }
            break;
        }

        // -mobile: включить мобильный слой и выдать молоток перед снимком.
        // Нужно, чтобы проверять раскладку кнопок и инвентаря без телефона.
        if (HasArg("-mobile"))
        {
            var miShot = Player != null ? Player.GetComponent<MobileInput>() : null;
            if (miShot != null) miShot.ForceShow = true;
            if (BuildTool.I != null) BuildTool.I.GrantHammer();
            yield return new WaitForSecondsRealtime(0.4f);
        }

        // -editor: перед снимком открыть редактор карты (проверка палитры,
        // джойстика и кнопок высоты без телефона).
        if (HasArg("-editor"))
        {
            var pmEd = Object.FindFirstObjectByType<PauseMenuController>();
            if (pmEd != null) pmEd.OpenEditor();
            yield return new WaitForSecondsRealtime(0.6f);
        }

        // -admin: перед снимком открыть админ-панель.
        if (HasArg("-admin"))
        {
            var pmAdmin = Object.FindFirstObjectByType<PauseMenuController>();
            if (pmAdmin != null) pmAdmin.ShowAdmin();
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // -settings: перед снимком открыть экран настроек (проверка раскладки
        // на маленьких экранах: строк много, и «Назад» легко уезжает за край).
        if (HasArg("-settings"))
        {
            var pmSet = Object.FindFirstObjectByType<PauseMenuController>();
            if (pmSet != null) pmSet.OpenSettings();
            yield return new WaitForSecondsRealtime(0.6f);
        }

        // -top: снимок плана сверху без крыши — потолки и ламповые панели
        // прячем, камеру поднимаем над комнатой и смотрим строго вниз.
        // Верх кадра — восток (+X, выход), лево кадра — юг (-Z), как на схеме.
        if (HasArg("-top"))
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.name == "Ceiling" || r.name == "ExitCeil" || r.name == "LampPanel")
                    r.enabled = false;
            var cam = Player != null ? Player.Cam : Camera.main;
            if (cam != null)
            {
                cam.transform.SetParent(null);
                cam.transform.position = new Vector3(0f, 55f, 0f);
                cam.transform.rotation = Quaternion.Euler(90f, 90f, 0f);
                cam.fieldOfView = 50f;
                cam.farClipPlane = 200f;
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        // Диагностика снимка: какой экран меню активен в момент кадра.
        var pmDiag = Object.FindFirstObjectByType<PauseMenuController>();
        if (pmDiag != null)
            Debug.Log("SHOT UI: screen=" + pmDiag.ScreenName + " title=" + pmDiag.TitleVisible);

        var path = System.IO.Path.Combine(Application.persistentDataPath, file);

        // -slow K: замедлить игровое время перед записью кадров. Захват
        // кадра сам по себе отнимает время, и при обычной скорости событие
        // успевает пройти между кадрами. С замедлением движение остаётся
        // плавным, а кадры при этом снимаются в реальном времени.
        for (var si = 0; si < args.Length - 1; si++)
        {
            if (args[si] != "-slow") continue;
            float k;
            if (float.TryParse(args[si + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out k) && k > 0.01f)
                Time.timeScale = k;
            break;
        }

        // -frames N: вместо одного снимка записать N кадров подряд. Из них
        // потом собирается видео: снимок в -nographics не создаётся, а
        // последовательность кадров — тот же ScreenCapture.
        var frames = 0;
        for (var fi = 0; fi < args.Length - 1; fi++)
            if (args[fi] == "-frames") int.TryParse(args[fi + 1], out frames);

        if (frames > 1)
        {
            var dir = System.IO.Path.Combine(Application.persistentDataPath,
                System.IO.Path.GetFileNameWithoutExtension(file) + "_frames");
            System.IO.Directory.CreateDirectory(dir);
            for (var f = 0; f < frames; f++)
            {
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "f" + f.ToString("D4") + ".png"));
                yield return new WaitForSecondsRealtime(1f / 30f);
            }
            Debug.Log("SHOT FRAMES: " + dir + " (" + frames + ")");
            Time.timeScale = 1f;
            yield return new WaitForSecondsRealtime(1.5f);
            Application.Quit(0);
            yield break;
        }

        // -topshot: план сверху без крыши (проверка схемы уровня).
        // Потолки прячем, туман убираем, камера — ортографическая над залом,
        // верх кадра — восток (+X, выход), право кадра — +Z.
        if (HasArg("-topshot"))
        {
            var room = InBackrooms ? Cur.Back : Cur.Real;
            if (room != null)
                foreach (var r in room.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name == "Ceiling" || r.name == "ExitCeil" || r.name.Contains("LampPanel"))
                        r.enabled = false;
            RenderSettings.fogDensity = 0.001f;
            RenderSettings.ambientLight = new Color(0.55f, 0.52f, 0.42f);
            var cam = Player.Cam;
            if (cam != null)
            {
                Player.enabled = false;
                cam.transform.position = new Vector3(1f, 48f, 0f);
                cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.right);
                cam.orthographic = true;
                cam.orthographicSize = 22.5f;
                var fx = cam.GetComponent<PostFX>();
                if (fx != null) fx.enabled = false;
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }

        ScreenCapture.CaptureScreenshot(path);
        // Реальное время: если открыт экран меню, timeScale = 0 и обычное
        // ожидание не закончится — процесс не вышел бы.
        yield return new WaitForSecondsRealtime(2.5f);
        Debug.Log("SHOT: " + path);
        Application.Quit(0);
    }

    private void ApplyShotView(float yaw, float pitch)
    {
        if (float.IsNaN(yaw) && float.IsNaN(pitch)) return;
        Player.SetView(float.IsNaN(yaw) ? Player.SpawnYaw : yaw,
                       float.IsNaN(pitch) ? 0f : pitch);
    }

    private static void Num(string s, out float v)
    {
        if (!float.TryParse(s, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v))
            v = float.NaN;
    }

    /// Диагностика UI: открывает меню настроек и сохраняет скриншот в
    /// persistentDataPath/ui_shot.png, затем выходит. Нужно, чтобы проверить
    /// видимость текста/галочек без глаз.
    private IEnumerator UiCheck()
    {
        yield return new WaitForSeconds(2f);
        var pause = Object.FindFirstObjectByType<PauseMenuController>();
        if (pause != null)
        {
            pause.TogglePause();
            yield return null;
            pause.OpenSettings();
            yield return null;
            pause.DumpUI();
            var path = System.IO.Path.Combine(Application.persistentDataPath, "ui_shot.png");
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSeconds(2.0f);
            Debug.Log("UICHECK: shot=" + path);
        }
        else Debug.Log("UICHECK: PauseMenuController не найден");
        Application.Quit(0);
    }

    /// Настройки графики для мобильных. Вызывается при старте и ПОСЛЕ каждой
    /// смены качества: QualitySettings.SetQualityLevel перезаписывает эти
    /// параметры значениями пресета, и без повторного применения свет снова
    /// ломается.
    ///
    /// Раньше здесь включался самый лёгкий пресет, и это как раз и ломало свет:
    ///   • pixelLightCount = 1 — все лампы, кроме одной, становились
    ///     вершинными. На огромных гранях 40×40 вершин всего четыре, поэтому
    ///     освещение получалось крупными ступенями;
    ///   • низкое качество текстур из пресета — полосы и «клетки» на стенах;
    ///   • shadowDistance = 18 м при комнате 40×40 — резкая граница, за
    ///     которой тени обрывались.
    public static void ApplyMobileGraphics()
    {
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowProjection = ShadowProjection.StableFit;
        QualitySettings.shadowNearPlaneOffset = 3f;

        // Лимит попиксельных источников задаём на ВСЕХ платформах, а не только
        // на мобильных: иначе на ПК он наследуется из пресета качества, и при
        // низком значении лампы комнаты (центральная, угловые, PoolWarm,
        // фонарик) частично становятся вершинными — свет «рвётся» по объектам.
        QualitySettings.pixelLightCount = 8;

        if (!Application.isMobilePlatform)
        {
            QualitySettings.shadowResolution = ShadowResolution.Medium;

            // Как и на мобильных: тень должна перекрывать всю комнату 40×40
            // (половина диагонали — 28 м), иначе видна граница обрыва теней.
            QualitySettings.shadowDistance = 45f;
            // На ПК включаем MSAA: рёбра геометрии (стены, коробки, колонны)
            // без него «лестничные». Камера это разрешает (allowMSAA = true).
            QualitySettings.antiAliasing = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.globalTextureMipmapLimit = 0;
            return;
        }

        // Свет: источников в огромной комнате до семи (лампа, заполняющий,
        // четыре угловые, выход). При лимите 4 Unity выбирает только четыре
        // «самых важных» НА КАЖДЫЙ ОБЪЕКТ, и разным объектам достаются разные
        // наборы — отсюда рваные границы и тёмные участки, «свет не доходит».
        // Ставим лимит с запасом, чтобы все источники комнаты считались
        // попиксельно и картинка была цельной.
        QualitySettings.pixelLightCount = 8;
        // Полное разрешение текстур: экономия здесь давала полосы и кашу.
        QualitySettings.globalTextureMipmapLimit = 0;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        QualitySettings.antiAliasing = 0;
        QualitySettings.realtimeReflectionProbes = false;
        QualitySettings.softParticles = false;

        // Карта теней одна, поэтому её можно позволить побольше Low: при
        // комнате 40×40 и дистанции 45 м низкое разрешение давало крупные
        // рваные края теней.
        QualitySettings.shadowResolution = ShadowResolution.Medium;
        // Тень должна перекрывать всю комнату: половина диагонали 40×40 — это
        // 28 м, поэтому 45 м с запасом. Иначе видна резкая полоса обрыва.
        QualitySettings.shadowDistance = 45f;
    }

    /// Ищет готовую комнату, собранную в сцене редактором. Корневой объект
    /// `Rooms` лежит в начале координат, поэтому мировые координаты комнат
    /// совпадают с расчётными и логика уровня остаётся верной.
    private static Transform FindRoomRoot(string name)
    {
        var holder = GameObject.Find(RoomSceneRoot);
        if (holder == null) return null;
        return holder.transform.Find(name);
    }

    private void BuildStages()
    {
        // Данные стадий живут в RoomBuilder, чтобы игра и генератор сцены
        // не расходились: 10 комнат, из них 5–10 — огромные 40×40.
        var names = RoomBuilder.StageNames;
        var bottoms = RoomBuilder.StageExitBottoms;
        var counts = RoomBuilder.StageBlockCounts;

        Stages = new Stage[names.Length];
        for (var i = 0; i < Stages.Length; i++)
        {
            var s = new Stage();
            s.Name = names[i];
            s.ExitBottom = bottoms[i];
            s.ExitTop = bottoms[i] + RoomBuilder.ExitOpeningHeight;

            // Габариты комнаты: 1,2,4 — обычные; 3 — коридор; 5–10 — огромные.
            var lay = RoomBuilder.LayoutFor(i);
            s.ExitGoal = lay.ExitGoal;
            s.AdvanceX = lay.AdvanceX;
            s.ExitEast = lay.ExitEast;

            // Комнаты могут быть уже собраны в сцене редактором
            // (меню «Комнаты/Построить комнаты в сцене») — тогда берём их
            // готовыми, вместе с блоками и препятствиями. Если сцены нет,
            // строим всё сами, как раньше.
            var fromScene = FindRoomRoot("Real_" + i) != null && FindRoomRoot("Back_" + i) != null;

            // Комнаты 3–8 (варианты 2..7) — авторские планы: их строим кодом
            // ВСЕГДА, даже если в сцене лежат запечённые версии, иначе
            // показывался бы старый зал вместо нового плана.
            if (i >= 2 && i <= 8)
            {
                if (fromScene)
                {
                    var oldReal = FindRoomRoot("Real_" + i);
                    var oldBack = FindRoomRoot("Back_" + i);
                    if (oldReal != null) Object.Destroy(oldReal.gameObject);
                    if (oldBack != null) Object.Destroy(oldBack.gameObject);
                }
                fromScene = false;
            }

            // Бассейн (11-я комната) тоже строится кодом всегда: его пол режется
            // под чашу, а у запечённой версии из сцены такого выреза нет.
            if (lay.HasPool && fromScene)
            {
                var oldRealPool = FindRoomRoot("Real_" + i);
                var oldBackPool = FindRoomRoot("Back_" + i);
                if (oldRealPool != null) Object.Destroy(oldRealPool.gameObject);
                if (oldBackPool != null) Object.Destroy(oldBackPool.gameObject);
                fromScene = false;
            }

            s.Real = fromScene ? FindRoomRoot("Real_" + i) : RoomBuilder.Build(false, s.ExitBottom, s.ExitTop, i, lay);
            s.Back = fromScene ? FindRoomRoot("Back_" + i) : RoomBuilder.Build(true, s.ExitBottom, s.ExitTop, i, lay);

            // Неоновая трещина — портал между мирами, поэтому она есть в ОБЕИХ
            // комнатах пары: и в реальной, и в бэкрумсе. Стоит на стене,
            // ПРОТИВОПОЛОЖНОЙ выходу, — там нет проёма, и она не мешает
            // лестнице к выходу.
            //
            // Комнаты пары наложены в одних координатах, поэтому у трещины одна
            // позиция на оба мира (s.CrackPos): игрок переходит между мирами,
            // оставаясь на месте.
            {
                var wallX = (lay.ExitEast ? -1f : 1f) * (lay.HalfX - 0.08f);
                var yaw = lay.ExitEast ? 90f : -90f;
                var crackAt = new Vector3(wallX, 0f, 0f);
                // Уровень 9: трещина слева-центр схемы — на стене маленькой
                // комнаты (Z=-7.5), а не на стене спавна.
                if (i == 8) { crackAt = new Vector3(-1f, 0f, -7.25f); yaw = 0f; }
                Props.AddNeonCrack(s.Real, crackAt, yaw);
                Props.AddNeonCrack(s.Back, crackAt, yaw);
                s.CrackPos = crackAt + new Vector3(0f, 1.3f, 0f);
                s.HasCrack = true;
            }

            // Обстановка (стены лабиринта, колонны, мебель) строится ДО тумбы:
            // тогда случайную точку спавна можно проверить по фактической
            // геометрии и не поставить шкаф внутрь стены или колонны.
            BakeStatic(RoomDeco.Decorate(s.Real, lay, false, i));
            BakeStatic(RoomDeco.Decorate(s.Back, lay, true, i));

            // Вывеска выхода: модель вместо старой светящейся плашки.
            // В запечённых комнатах она уже есть — ReplaceExitSigns гасит
            // старую и ставит модель, в собранных кодом — только проверяет.
            var signTop = RoomBuilder.StageExitBottoms[i] + RoomBuilder.ExitOpeningHeight;
            Props.ReplaceExitSigns(s.Real, lay.HalfX, signTop, lay.ExitEast);
            Props.ReplaceExitSigns(s.Back, lay.HalfX, signTop, lay.ExitEast);

            Cabinet[] blocks;
            if (fromScene)
            {
                // Блоки уже лежат в сцене — берём их оттуда. Их количество
                // теперь задаёт редактор, а не массив counts.
                blocks = s.Real.GetComponentsInChildren<Cabinet>(true);
            }
            else
            {
                blocks = new Cabinet[counts[i]];
                for (var b = 0; b < blocks.Length; b++)
                {
                    // В коридоре блок ставим ближе к центру ширины и дальше по
                    // длине: на X = 2.5 он оказался бы уже в стене.
                    var pos = lay.Corridor
                        ? new Vector3(0.6f, Cabinet.Height * 0.5f, 6f - b * 1.2f)
                        : new Vector3(2.5f + b * 1.3f, Cabinet.Height * 0.5f, 3f - b * 1.1f);

                    // Авторские уровни (лабиринт, колоннада, спираль и планы
                    // 6–8) спавнят тумбу в случайной доступной точке — каждый
                    // раз новое место.
                    if (i >= 2 && i <= 7)
                        pos = RandomBlockPosition(i, lay, s.Real);

                    // Бассейн: центр комнаты — это чаша с водой, поэтому
                    // стандартная точка (2.5; 3) оказалась бы ВНУТРИ чаши, и
                    // тумба упала бы в воду. Ставим её на полу западной
                    // плиты, рядом со спавном игрока.
                    if (lay.HasPool)
                        pos = new Vector3(lay.SpawnX + 3f, Cabinet.Height * 0.5f, 0f);

                    // Уровень 9: тумба у стеллажей справа схемы (+Z).
                    if (i == 8)
                        pos = new Vector3(6f, Cabinet.Height * 0.5f, 10f);

                    blocks[b] = Cabinet.Create(s.Real, pos);
                }

                // Препятствие с уроном — только в коридорной (третьей) комнате.
                if (lay.Corridor)
                    HazardBlock.Create(s.Real, new Vector3(0f, 1.1f, -1.5f), new Vector3(1.2f, 2.2f, 1.2f));
            }
            s.Blocks = blocks;
            var copies = new Transform[blocks.Length];
            for (var b = 0; b < copies.Length; b++)
            {
                // Копия — та же модель, что и блок, но без физики (только опора).
                var copy = Cabinet.CreateCopy(s.Back, blocks[b].transform);
                // Копия — зеркальная: отражаем её по Z относительно центра
                // комнаты. Ось X не отражаем: иначе блок у стены выхода
                // «перепрыгнул» бы на противоположную стену и сломал головоломку.
                var mirror = copy.AddComponent<MirrorCopy>();
                mirror.MirrorCenter = Vector3.zero;
                mirror.FlipX = false;
                mirror.FlipZ = true;
                copy.SetActive(false);
                copies[b] = copy.transform;
            }
            s.Copies = copies;

            // Молоток в первой комнате больше не кладём: он выдаётся в шестой
            // комнате (см. ниже) или из админ-панели (TAB → «Выдать молоток»).
            // Раньше он лежал здесь и дублировался в шестой.

            // Комната 6: второй молоток. Шестая комната — зал 44×18 по плану,
            // и если игрок потерял молоток в первой, дальше строить нечем.
            // Кладём его у точки входа: спавн в этой комнате задан планом
            // (левый край зала), а сам вход перегородками не занят.
            if (i == 5)
                Cabinet.CreateHammer(s.Real, new Vector3(lay.SpawnX + 1.5f, 0.2f, lay.SpawnZ));

            // На телефоне приглушаем дополнительные лампы в огромных комнатах
            // и убираем слишком резкое мерцание: на низком FPS оно «дрожит».
            TuneRoomLights(s.Real);
            TuneRoomLights(s.Back);

            // Комнаты из сцены могли быть собраны со старой тонкой плитой пола.
            ThickenFloors(s.Real);
            ThickenFloors(s.Back);

            // Единый вид: пол/потолок/стены — как на эталонном 3-м уровне.
            // Комнаты из сцены запечены старыми материалами, поэтому приводим
            // их к нужным текстурам здесь (сцену не пересобираем).
            RoomBuilder.ReskinRoom(s.Real, false, i);
            RoomBuilder.ReskinRoom(s.Back, true, i);

            // Диагностика в автотесте: видно, какая текстура реально встала на
            // стены. Без неё «текстура не применилась» выглядит как «текстура
            // плохая», и искать приходится вслепую.
            if (HasArg("-selftest") && i == 0)
            {
                var wm = RoomBuilder.RealWallMaterial();
                var mt = wm != null && wm.HasProperty("_MainTex") ? wm.GetTexture("_MainTex") : null;
                Debug.Log(string.Format("WALL: shader={0} mainTex={1} color={2}",
                    wm != null && wm.shader != null ? wm.shader.name : "нет",
                    mt != null ? mt.name : "НЕТ",
                    wm != null ? wm.color.ToString() : "-"));

                // Проверка модели тумбы: если Resources не найдёт префаб,
                // Cabinet молча соберёт процедурный ящик, и понять это будет
                // невозможно. Здесь видно прямо: loaded=True/False.
                var cabPrefab = Resources.Load<GameObject>("Models/cabinet");
                var cabAlbedo = Resources.Load<Texture2D>("Models/cabinet_albedo");
                Debug.Log(string.Format("MODEL: cabinet loaded={0} albedo={1}",
                    cabPrefab != null, cabAlbedo != null ? cabAlbedo.name : "НЕТ"));
            }

            // Диагностика колонн (комната 4): у них должна быть текстура стен,
            // своя для бэкрумса и своя для реальной комнаты.
            if (HasArg("-selftest") && i == 3)
            {
                LogPillar("real", s.Real);
                LogPillar("back", s.Back);
            }

            // Диагностика молотков: в комнатах 1 и 6 он должен быть.
            if (HasArg("-selftest") && (i == 0 || i == 5))
            {
                var tools = s.Real.GetComponentsInChildren<Cabinet>(true);
                var hammerCount = 0;
                for (var ti = 0; ti < tools.Length; ti++)
                    if (tools[ti] != null && tools[ti].IsTool) hammerCount++;
                Debug.Log(string.Format("HAMMER: room {0} (stage {1}) count={2}",
                    i + 1, i, hammerCount));
            }

            Stages[i] = s;
        }

        StageIndex = 0;
        ApplyStage(true);
    }

    /// Случайная доступная точка под тумбу для авторских уровней.
    ///   • 3-я (лабиринт): тумба встаёт в случайную из девяти соединённых
    ///     комнат сетки 3×3 — каждый раз её приходится искать заново.
    ///   • 4-я (колоннада): случайная точка зала, но не у колонны и не у выхода.
    /// Точка проверяется по геометрии (Physics.OverlapBox): не внутри стены или
    /// колонны. Высота — центр блока, низ на полу (без «левитации»).
    private static Vector3 RandomBlockPosition(int variant, RoomBuilder.Layout lay, Transform room)
    {
        var hx = lay.HalfX;
        var hz = lay.HalfZ;
        var y = Cabinet.Height * 0.5f;

        if (variant == 2)
        {
            // Полушаг между центрами комнат сетки 3×3 (линии на X=±9, Z=±8).
            var cw = hx - 9f;
            var ch = hz - 8f;
            for (var attempt = 0; attempt < 40; attempt++)
            {
                var ci = Random.Range(0, 3) - 1;
                var ri = Random.Range(0, 3) - 1;
                var x = ci * cw + Random.Range(-2.2f, 2.2f);
                var z = ri * ch + Random.Range(-2.2f, 2.2f);
                var p = new Vector3(x, y, z);
                if (IsFreeSpot(p)) return p;
            }
            return new Vector3(0f, y, 0f);
        }

        if (variant == 4)
        {
            // Спираль: тумба в центральной камере рядом со спавном (внутреннее
            // кольцо радиусом 8 м). Не в самом центре — там стоит игрок.
            for (var attempt = 0; attempt < 40; attempt++)
            {
                var x = Random.Range(-5.5f, 5.5f);
                var z = Random.Range(-5.5f, 5.5f);
                if (Mathf.Abs(x) < 1.2f && Mathf.Abs(z) < 1.2f) continue;  // не на спавне
                var p = new Vector3(x, y, z);
                if (IsFreeSpot(p)) return p;
            }
            return new Vector3(4f, y, 0f);
        }

        // Колоннада: колонны сеткой с шагом 4.5 м. Любая точка зала доступна,
        // но не должна пересекаться с колонной или выходить за стены.
        // Тем же перебором пользуются залы планов 6–8 (44×18): их перегородки
        // плотные, и щуп сам отбраковывает точки внутри стен.
        for (var attempt = 0; attempt < 120; attempt++)
        {
            var x = Random.Range(-hx + 2f, hx - 2f);
            var z = Random.Range(-hz + 2f, hz - 2f);
            if (x < -hx + 3f) continue;          // не загораживаем выход
            var p = new Vector3(x, y, z);
            if (IsFreeSpot(p)) return p;
        }
        return new Vector3(0f, y, 0f);
    }

    private static readonly Collider[] _spotHits = new Collider[24];

    /// Свободна ли точка под тумбу: щуп размером с блок не пересекает стены,
    /// колонны и прочую статичную геометрию.
    private static bool IsFreeSpot(Vector3 pos)
    {
        var half = new Vector3(Cabinet.Width, Cabinet.Height, Cabinet.Depth) * 0.5f * 0.9f;
        // Проверяем на высоте блока (0.2..1.0 м): пол и потолок в этот
        // диапазон не попадают, а стены и колонны — да.
        var center = new Vector3(pos.x, 0.62f, pos.z);
        var n = Physics.OverlapBoxNonAlloc(center, half, _spotHits, Quaternion.identity,
            ~0, QueryTriggerInteraction.Ignore);
        for (var i = 0; i < n; i++)
        {
            var c = _spotHits[i];
            if (c == null) continue;
            var nm = c.name;
            if (nm == "Floor" || nm == "Ceiling" || nm == "ExitFloor" || nm == "ExitCeil") continue;
            return false;
        }
        return true;
    }

    /// Готовит свет в комнате под телефон.
    ///
    /// Дополнительные лампы НЕ выключаем: без них огромная комната остаётся
    /// тёмной с одиноким пятном в центре. Вместо этого приглушаем их, чтобы
    /// суммарно не пересветить, и уменьшаем мерцание — на низком FPS шум
    /// Перлина сэмплируется редко и свет начинает заметно дёргаться.
/// Приводит свет комнаты к рабочему виду.
    ///
    /// Две разные задачи:
    ///   • убрать мерцание стен (мерцание лампы + зерно постобработки) — это
    ///     делается на всех платформах;
    ///   • подогнать яркость/дальность под телефон — только на мобильных.
    ///
    /// Комнаты 1–4 запечены в сцене со старыми значениями света, поэтому всё
    /// задаётся здесь явно, а не наследуется из сцены.
    /// Лог материала первой колонны комнаты (только для автотеста).
    /// Показывает, какая текстура реально стоит на колоннах.
    private static void LogPillar(string tag, Transform room)
    {
        if (room == null) { Debug.Log("PILLAR " + tag + ": комнаты нет"); return; }

        var all = room.GetComponentsInChildren<MeshRenderer>(true);
        for (var i = 0; i < all.Length; i++)
        {
            var r = all[i];
            if (r == null || r.name != "Shaft") continue;
            var m = r.sharedMaterial;
            var tex = m != null && m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            Debug.Log(string.Format("PILLAR {0}: shader={1} mainTex={2}",
                tag,
                m != null && m.shader != null ? m.shader.name : "нет",
                tex != null ? tex.name : "НЕТ"));
            return;
        }
        Debug.Log("PILLAR " + tag + ": колонн не найдено");
    }

    private static void TuneRoomLights(Transform room)
    {
        if (room == null) return;

        // Дальность прожектора тени. Одна для всех комнат: см. пояснение ниже,
        // иначе залы с большим range выглядят пересвеченными.
        const float SpotRange = 22f;

        var lights = room.GetComponentsInChildren<Light>(true);
        if (lights.Length == 0) return;

        var mobile = Application.isMobilePlatform;
        var backrooms = room.name.StartsWith("Back");

        // Габарит комнаты — по плите пола, она есть всегда.
        var floor = room.Find("Floor");
        var half = floor != null ? Mathf.Max(2f, floor.localScale.x * 0.5f) : 5f;
        var big = half > 8f;
        var range = Mathf.Max(15f, half * 2.6f + 4f);
        var basePower = backrooms ? 1.95f : 2.4f;
        // Бассейн (комнаты *_10): свет слабее, иначе плитка и колонны
        // в центре кадра выбиваются до белого. Другие уровни не трогаем.
        var poolRoom = room.name.EndsWith("_10");
        if (poolRoom) basePower *= 0.07f;

        // Комнаты 5–10 собирались в редакторе, где угловые лампы уже есть.
        // Если комната старше — достраиваем: иначе огромная комната остаётся
        // с одной лампой и свет не доходит.
        var lampT = room.Find("Lamp");
        var lamp = lampT != null ? lampT.GetComponent<Light>() : null;
        if (big && lamp != null && room.Find("Lamp_SW") == null)
        {
            var d = half * 0.5f;
            var y = lampT.position.y;
            var corner = basePower * 0.8f;
            Greybox.PointLight(room, "Lamp_SW", new Vector3(-d, y, -d), lamp.color, corner, range);
            Greybox.PointLight(room, "Lamp_SE", new Vector3(-d, y, d), lamp.color, corner, range);
            Greybox.PointLight(room, "Lamp_NW", new Vector3(d, y, -d), lamp.color, corner, range);
            Greybox.PointLight(room, "Lamp_NE", new Vector3(d, y, d), lamp.color, corner, range);
            lights = room.GetComponentsInChildren<Light>(true);
        }

        for (var i = 0; i < lights.Length; i++)
        {
            var n = lights[i].name;

            // Тени. В комнате их бросает РОВНО одна лампа — центральная
            // «Lamp», и делает это ПРОЖЕКТОРОМ, направленным вниз.
            //
            // Почему не точечным: теневой атлас точечного света — это куб из
            // шести карт. На их стыках при низком разрешении видны швы, а
            // «акне» на больших плоскостях читается как несколько смещённых
            // теней от одного предмета (игрок видит «3–4 тени», «7 теней»).
            // У прожектора карта одна — тень всегда ровно одна, без швов.
            // Остальные источники комнаты (углы, Fill, выход) светят без тени.
            if (n == "Lamp")
            {
                // Прожектор оставлен ТОЛЬКО ради тени: он один во всей комнате
                // бросает тень, и у него одна теневая карта — тень ровно одна,
                // без швов кубической карты и без «акана».
                //
                // Свет он даёт слабый: засветку пола и стен делает omni-заливка
                // ниже, иначе прожектор рисует на полу яркое пятно, а на стене
                // остаётся тёмная верхняя половина — ровно та «кривая» картина,
                // где свет как будто обрезан по середине стены.
                lights[i].type = LightType.Spot;
                lights[i].enabled = true;
                lights[i].transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                // Узкий конус вниз: лампа даёт пятно на полу, а не заливает
                // белым стену, к которой игрок подошёл сразу после загрузки.
                // Свет стен по-прежнему дают тёмный ambient и фонарик.
                // Внутренний угол меньше внешнего: край пятна гаснет плавно,
                // а не обрывается жёстким кругом на полу.
                lights[i].spotAngle = 110f;
                lights[i].innerSpotAngle = 70f;
                lights[i].shadows = LightShadows.Hard;
                // Тени почти чёрные: именно они дают «страшный» объём.
                lights[i].shadowStrength = 0.92f;

                lights[i].shadowResolution = mobile
                    ? UnityEngine.Rendering.LightShadowResolution.Medium
                    : UnityEngine.Rendering.LightShadowResolution.High;

                lights[i].shadowBias = mobile ? 0.12f : 0.04f;
                lights[i].shadowNormalBias = mobile ? 1.2f : 1.0f;

                // Дальность прожектора НЕ растёт с комнатой.
                //
                // Затухание точечных/прожекторных источников в Unity зависит
                // от range: чем он больше, тем медленнее падает яркость. При
                // range, растянутом под зал (у больших комнат это 50–120 м),
                // свет почти не слабеет и заливает стены до белого — комнаты
                // 4–8 выглядели пересвеченными, хотя яркость у всех одинаковая.
                // Фиксированная дальность даёт одинаковую засветку во всех
                // комнатах; остальную площадь добирает плоский ambient.
                lights[i].range = Mathf.Min(range, SpotRange);
                // Теперь ambient тёмный, поэтому прожектор — основной источник
                // света в комнате: яркое пятно под лампой и глубокие тени по
                // краям. Цвет задаём здесь, а не только в RoomBuilder: комнаты
                // 6–10 запечены в сцене со старыми оттенками.
                lights[i].color = backrooms
                    ? new Color(1f, 0.86f, 0.52f)      // болезненно-жёлтый бэкрумс
                    : new Color(0.80f, 0.90f, 1f);     // холодный «больничный» свет
                lights[i].intensity = basePower * RoomBuilder.SpotShare * 0.55f;
            }
            else if (n == "Lamp_SW" || n == "Lamp_SE" || n == "Lamp_NW" || n == "Lamp_NE")
            {
                // Угловые лампы больших комнат: без них зал освещён одним
                // центральным пятном, а углы тонут в темноте («свет не
                // доходит»). Светят слабо и без теней — только чтобы углы
                // читались; дальность ограничена, чтобы не заливать стены
                // до белого (затухание в Unity зависит от range).
                lights[i].type = LightType.Point;
                lights[i].enabled = true;
                lights[i].shadows = LightShadows.None;
                lights[i].color = backrooms
                    ? new Color(1f, 0.86f, 0.52f)
                    : new Color(0.80f, 0.90f, 1f);
                lights[i].range = Mathf.Min(range, 30f);
                lights[i].intensity = basePower * 0.45f;
            }
            else if (n.StartsWith("PoolWarm"))
            {
                // Water Hall: несколько тёплых прожекторов дают те самые
                // полосы света по плитке/колоннам. Без них последний уровень
                // превращался в чёрно-белый тоннель. Лимит pixelLightCount=8,
                // поэтому столько источников безопасно и на телефоне.
                lights[i].enabled = true;
                lights[i].range = Mathf.Max(lights[i].range, 26f);
                // Точки бассейна приглушаем: суммарно с ambient они
                // пересвечивали центр зала.
                lights[i].intensity *= 0.05f;
            }
            else
            {
                // Остальные источники комнаты (Fill, ExitLamp, Lamp_Omni и т.п.)
                // выключаем: точечный свет на большой стене рисует круглое
                // пятно, а на плоскости оно читается концентрическими кругами.
                // Единый свет — прожектор лампы, угловые лампы больших комнат
                // и глобальный ambient, поэтому у комнат нет «разнобоя».
                lights[i].enabled = false;
            }

            // Мерцание. Раньше лампа пульсировала по шуму Перлина, и на
            // больших стенах 40×40 вся поверхность «дышала» оттенком жёлтого.
            // В бэкрумсе выключаем полностью; в обычной комнате оставляем
            // едва заметное, там мерцание не читается как дефект.
            var f = lights[i].GetComponent<FlickerLight>();
            if (f != null)
            {
                // Мерцание выключено везде: и в бэкрумсе, и в обычной комнате.
                // На больших плоскостях 3-й комнаты даже слабая пульсация
                // читалась как «мигающий свет».
                f.Amount = 0f;
                f.WarmShift = 0f;   // сдвиг оттенка — главный источник «дыхания» стен
                // FlickerLight в Awake запоминает яркость и цвет, которые были
                // при создании, и каждый кадр перезаписывает ими Light. После
                // настройки в TuneRoomLights (тип, дальность, цвет, яркость)
                // синхронизируем базу, иначе правки света терялись.
                f.SyncBase(lights[i].intensity, lights[i].color);
            }

            // Заполняющий свет бэкрумса стоял низко (y≈1.2) у южной стены —
            // внизу стен и на полу появлялось яркое пятно. Поднимаем его в центр
            // на середину высоты: остаётся мягкая подсветка, но без пятна.
            // Правим на всех платформах: комнаты в сцене запечены со старым светом.
            //
            // ВЫКЛЮЧЕН: точечный источник на стене даёт круглое пятно, а на
            // большой плоскости оно читается концентрическими кругами.
            if (n == "Fill")
            {
                lights[i].enabled = false;
                continue;
            }

            // Смещения тени уже заданы в блоке Lamp выше (разные для ПК и
            // телефона). Здесь их НЕ трогаем: иначе мобильное значение 0.6
            // затирало бы 1.2 и «акан» возвращался. Угловые лампы настроены
            // выше одинаково для всех платформ.
        }

        // Стены освещает отдельный omni-источник в точке лампы.
        // Комнаты в сцене запечены БЕЗ него, поэтому создаём в рантайме — так же,
        // как выше достраиваются угловые лампы. Без этого верх стен остаётся
        // тёмным: прожектор, направленный вниз, стену выше себя не освещает
        // (лампа на 4.9 м, потолок 5.5 м).
        //
        // ВЫКЛЮЧЕН: точечный свет с квадратичным затуханием рисует на стене
        // круглое пятно — на большой плоскости оно читается концентрическими
        // кругами. Ровную засветку стен даёт ambient-градиент (см. Build),
        // который не зависит от расстояния и не даёт пятен.
        if (lampT != null)
        {
            var omniT = room.Find("Lamp_Omni");
            var omni = omniT != null ? omniT.GetComponent<Light>() : null;
            if (omni != null)
            {
                omni.enabled = false;
            }
        }

        // Диагностика только в автотесте: видно, сколько источников реально
        // в комнате и что у них с типом/яркостью/дальностью.
        if (HasArg("-selftest"))
        {
            var all = room.GetComponentsInChildren<Light>(true);
            for (var li = 0; li < all.Length; li++)
            {
                var L = all[li];
                if (!L.name.StartsWith("Lamp") && L.name != "Fill" && L.name != "ExitLamp") continue;
                Debug.Log(string.Format(
                    "LIGHT: {0}/{1} type={2} int={3:F2} range={4:F1} posY={5:F2} spot={6:F0} shadow={7} res={8} bias={9:F2} nbias={10:F2} enabled={11}",
                    room.name, L.name, L.type, L.intensity, L.range,
                    L.transform.position.y, L.spotAngle, L.shadows, L.shadowResolution,
                    L.shadowBias, L.shadowNormalBias, L.enabled));
            }
        }
    }
    /// вниз, верх оставляем на месте, поэтому пересобирать комнаты не нужно.
    private static void ThickenFloors(Transform room)
    {
        if (room == null) return;

        var all = room.GetComponentsInChildren<Transform>(true);
        for (var i = 0; i < all.Length; i++)
        {
            var t = all[i];
            if (t.name != "Floor" && t.name != "ExitFloor") continue;

            var s = t.localScale;
            if (s.y >= RoomBuilder.FloorThickness * 0.9f) continue;   // уже толстая

            var top = t.position.y + s.y * 0.5f;    // верх плиты не двигаем
            s.y = RoomBuilder.FloorThickness;
            t.localScale = s;
            var p = t.position;
            p.y = top - s.y * 0.5f;
            t.position = p;
        }
    }

    /// Стены комнаты: снять блик («золото») и оставить только текстуру.
    ///
    /// Стены в сцене запечены с материалом, у которого есть карта гладкости —
    /// жёлтые обои бэкрумса бликовали и читались как золотые. Заменяем материал
    /// стен на матовый вариант с теми же картами (альбедо + нормаль), не
    /// пересобирая сцену. Пол, потолок, выход не трогаем — там блик уместен.
    private static void MatteWalls(Transform room)
    {
        if (room == null) return;

        var renderers = room.GetComponentsInChildren<MeshRenderer>(true);
        for (var i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];

            // Точечную фильтрацию снимаем со ВСЕХ карт комнаты (пол, стены,
            // потолок): близкие поверхности иначе крупно-пиксельные.
            var mats = r.sharedMaterials;
            for (var mi = 0; mi < mats.Length; mi++)
            {
                var mm = mats[mi];
                if (mm == null) continue;
                if (mm.HasProperty("_MainTex")) Greybox.Smooth(mm.GetTexture("_MainTex") as Texture2D);
                if (mm.HasProperty("_BumpMap")) Greybox.Smooth(mm.GetTexture("_BumpMap") as Texture2D);
            }

            var n = r.name;
            var isWall = n == "WallWest" || n == "WallEast" || n == "WallSouth" || n == "WallNorth"
                || n.StartsWith("West_");
            if (!isWall) continue;

            var src = r.sharedMaterial;
            if (src == null) continue;

            // Уже матовый (без карты металличности) — пропускаем.
            if (!src.HasProperty("_MetallicGlossMap") ||
                src.GetTexture("_MetallicGlossMap") == null) continue;

            r.sharedMaterial = Greybox.MatteFrom(src);
        }
    }


    /// Сливает статичную обстановку в общие меши: десятки коробок, колонн и
    /// пятен превращаются в несколько вызовов отрисовки вместо сотен.
    ///
    /// Трогаем ТОЛЬКО контейнер обстановки: тумбы-блоки двигаются, их
    /// объединять нельзя — иначе они «прилипнут» к общему мешу и перестанут
    /// перемещаться.
    private static void BakeStatic(Transform propsRoot)
    {
        if (propsRoot == null || propsRoot.childCount == 0) return;

        var renderers = propsRoot.GetComponentsInChildren<MeshRenderer>(true);
        if (renderers.Length == 0) return;

        // Прозрачные объекты (пятна, лужи) из слияния убираем: в одном батче
        // они теряют индивидуальную сортировку и начинают накладываться
        // друг на друга в неверном порядке.
        foreach (var r in renderers)
        {
            var sm = r.sharedMaterial;
            if (sm == null || !sm.HasProperty("_Mode")) continue;
            if (sm.GetFloat("_Mode") >= 3f) r.gameObject.isStatic = false;
        }

        // Combine требует активную иерархию: комнаты в сцене лежат выключенными,
        // поэтому включаем на время слияния. Происходит в Awake, до первого
        // кадра, так что игрок ничего не заметит.
        var go = propsRoot.gameObject;
        var wasActive = go.activeSelf;
        if (!wasActive) go.SetActive(true);
        StaticBatchingUtility.Combine(go);
        if (!wasActive) go.SetActive(false);

        // Диагностика только в автотесте: сколько объектов объединили.
        if (HasArg("-selftest"))
            Debug.Log(string.Format("DECO: {0} renderers={1}", propsRoot.parent.name, renderers.Length));
    }

    private static bool HasArg(string arg)
    {
        return System.Array.IndexOf(System.Environment.GetCommandLineArgs(), arg) >= 0;
    }

    private void Update()
    {
        var st = Cur;
        if (st == null) return;

        // Копии всегда повторяют положение блоков реальной комнаты (в т. ч.
        // по высоте — это нужно, когда блоки ставят друг на друга).
        for (var i = 0; i < st.Blocks.Length; i++)
        {
            var blk = st.Blocks[i];
            var cp = st.Copies[i];
            if (blk == null || cp == null) continue;
            if (!blk.HasBeenPlaced) continue;
            if (!cp.gameObject.activeSelf) cp.gameObject.SetActive(true);
            var mirror = cp.GetComponent<MirrorCopy>();
            if (mirror != null) mirror.Sync(blk.transform);
            else blk.CopyLookTo(cp);
        }

        if (State == Phase.Intro)
        {
            // Пропуск осмотра пробелом. Движение во время интро выключено,
            // поэтому конфликта с прыжком нет; само нажатие прыжком не станет
            // из-за отложенного включения движения в FinishIntro. На паузе
            // не пропускаем: таймер интро там тоже стоит (deltaTime = 0).
            if (!PauseMenuController.IsPaused && Input.GetKeyDown(KeyCode.Space))
            {
                FinishIntro(true);
                return;
            }

            _intro -= Time.deltaTime;
            if (_intro <= 0f) FinishIntro(false);
            return;
        }

        // Отложенное включение движения после пропуска интро (см. FinishIntro).
        if (_moveEnableAt > 0f && Time.time >= _moveEnableAt)
        {
            _moveEnableAt = 0f;
            if (State == Phase.Play && Player != null) Player.MoveEnabled = true;
        }

        // Игрок дошагал до конца тамбура за проёмом — стадия пройдена.
        // Отметка зависит от габаритов комнаты и стороны выхода: при выходе
        // на восток надо уйти ЗА положительную отметку (x > AdvanceX), при
        // выходе на запад — за отрицательную (x < AdvanceX). Раньше всегда
        // стояло x < AdvanceX: на восточных уровнях почти вся комната лежит
        // левее отметки, и при высоком прыжке (y > порога) игрок мгновенно
        // «телепортировался» на следующую стадию.
        if (State == Phase.Play && Player != null
            && Player.transform.position.y > st.ExitBottom - 0.6f)
        {
            var px = Player.transform.position.x;
            if (st.ExitEast ? px > st.AdvanceX : px < st.AdvanceX)
                AdvanceStage();
        }
    }

    /// Завершение осмотра комнаты — общее для истечения таймера, пробела и
    /// экранной кнопки «Пропустить»: после осмотра переносим в реальную
    /// комнату во всех уровнях и возвращаем управление.
    private void FinishIntro(bool skipped)
    {
        if (State != Phase.Intro) return;

        _intro = 0f;

        var st = Cur;

        SwitchTo(false);
        State = Phase.Play;
        ShowObjective();

        if (skipped)
        {
            // Движение вернём через короткую паузу (см. _moveEnableAt), чтобы
            // нажатие пробела, пропустившее интро, не сработало как прыжок.
            Player.MoveEnabled = false;
            _moveEnableAt = Time.time + 0.25f;
        }
        else
        {
            _moveEnableAt = 0f;
            Player.MoveEnabled = true;  // осмотр кончился — управление вернулось
        }

        Player.Capture(true);

        if (st != null)
            Toast(st.Name + " — реальная комната. Возьми блок [E] и поставь [ЛКМ].");
    }

    // --- Стадии ------------------------------------------------------------

    private void ApplyStage(bool backrooms)
    {
        InBackrooms = backrooms;

        // Бэкрумс чуть светлее и теплее: жёлтые стены должны читаться в
        // темноте, но без ровной заливки — свет по-прежнему дают лампа
        // и фонарик. В реальной комнате ambient холоднее и темнее.
        RenderSettings.ambientLight = backrooms
            ? new Color(0.21f, 0.195f, 0.165f)
            : new Color(0.17f, 0.165f, 0.19f);
        RenderSettings.fogColor = backrooms
            ? new Color(0.06f, 0.055f, 0.045f)
            : new Color(0.045f, 0.048f, 0.06f);
        RenderSettings.fogDensity = 0.030f;

        // Бассейн (стадия 11) — исключение: светлый бирюзовый туман и
        // дневной ambient, как в референсах poolrooms. Остальные комнаты
        // остаются тёмными, плотность тумана выше сбрасывается каждый раз.
        if (StageIndex == 10)
        {
            // Приглушено по просьбе: центр кадра пересвечивался до белого.
            RenderSettings.ambientLight = backrooms
                ? new Color(0.021f, 0.03f, 0.023f)
                : new Color(0.024f, 0.033f, 0.031f);
            RenderSettings.fogColor = backrooms
                ? new Color(0.03f, 0.045f, 0.035f)
                : new Color(0.035f, 0.05f, 0.05f);
            RenderSettings.fogDensity = 0.02f;
        }
        for (var i = 0; i < Stages.Length; i++)
        {
            var cur = i == StageIndex;
            if (Stages[i].Back != null) Stages[i].Back.gameObject.SetActive(cur && backrooms);
            if (Stages[i].Real != null) Stages[i].Real.gameObject.SetActive(cur && !backrooms);
        }
    }

    private void AdvanceStage()
    {
        StageIndex++;
        Progress.ReachStage(Mathf.Min(StageIndex, Stages.Length - 1));
        if (StageIndex >= Stages.Length)
        {
            EndLevel();
            return;
        }

        ApplyStage(true);
        if (!HasArg("-selftest") && !HasArg("-uicheck"))
            Gul.Spawn(Cur != null ? Cur.Back : null, Player, StageIndex);
        ApplyStageSpawn();
        Player.Teleport(Player.SpawnPos, Player.SpawnYaw);

        // Новая комната: короткий «осмотр» — 5 секунд нельзя ходить, только
        // смотреть. Без текста вступления (он только у первой комнаты).
        Player.MoveEnabled = false;
        Player.LookEnabled = true;
        _intro = IntroSeconds;
        _introFirst = false;
        State = Phase.Intro;
        ShowObjective();
    }

    public void SwitchTo(bool backrooms)
    {
        ApplyStage(backrooms);
        // Шаги: в бэкрумсе ковёр (глухие), в обычной комнате — бетон.
        if (Sfx.I != null) Sfx.I.OnCarpet = backrooms;
    }

    /// «Начать игру» из меню: гарантированный спавн в комнате 0.
    /// Раньше старт только прятал меню и полагался на то, что игрок и
    /// камера уже стоят где надо; после редактора/меню камера или тело
    /// оставались в локации лобби (высота +60) — «спавнюсь в лобби».
    public void StartNewGame()
    {
        StageIndex = 0;
        ApplyStage(false);
        InBackrooms = false;
        ApplyStageSpawn();
        if (Player != null)
        {
            Player.ForceCameraHome();
            Player.Teleport(Player.SpawnPos, Player.SpawnYaw);
            Player.Unfreeze();
            Player.Capture(true);
        }
        _intro = 0f;
        _moveEnableAt = 0f;
        State = Phase.Play;
        Progress.StartRun();
        ShowObjective();
    }

    /// «Продолжить»: если тело или камера застряли в локации меню
    /// (высота лобби +60), вернуть игрока на спавн текущей комнаты.
    public void EnsurePlayerInCurrentRoom()
    {
        if (Player == null) return;
        Player.ForceCameraHome();
        if (Player.transform.position.y > 30f)
        {
            ApplyStageSpawn();
            Player.Teleport(Player.SpawnPos, Player.SpawnYaw);
        }
        Player.Unfreeze();
    }

    /// Админ-переход на произвольную комнату (меню по Tab).
    public void JumpToStage(int index, bool backrooms)
    {
        if (Stages == null || Stages.Length == 0) return;
        StageIndex = Mathf.Clamp(index, 0, Stages.Length - 1);

        ApplyStage(backrooms);
        InBackrooms = backrooms;
        if (Sfx.I != null) Sfx.I.OnCarpet = backrooms;
        if (!HasArg("-selftest") && !HasArg("-uicheck"))
            Gul.Spawn(Cur != null ? Cur.Back : null, Player, StageIndex);
        ApplyStageSpawn();
        Player.Teleport(Player.SpawnPos, Player.SpawnYaw);
        Player.MoveEnabled = true;
        Player.LookEnabled = true;
        State = Phase.Play;
        ShowObjective();
        Toast(Cur.Name + (backrooms ? " — БЭКРУМС" : " — РЕАЛЬНАЯ"));
    }

    public void ToggleRoom()
    {
        if (State != Phase.Play) return;
        // Пока блок в руках, переноситься нельзя: он бы «застрял» в другой комнате.
        var blocks = Blocks;
        if (blocks != null)
            for (var i = 0; i < blocks.Length; i++)
                if (blocks[i] != null && blocks[i].Carried) { Toast("Сначала поставь блок [ЛКМ]."); return; }

        SwitchTo(!InBackrooms);
        Toast(InBackrooms ? Cur.Name + " — БЭКРУМС." : Cur.Name + " — РЕАЛЬНАЯ.");
    }

    /// Игрок рядом с неоновой трещиной. Работает в ЛЮБОМ мире: трещина есть
    /// и в реальной комнате, и в бэкрумсе.
    public bool NearCrack()
    {
        var st = Cur;
        if (st == null || !st.HasCrack || Player == null) return false;
        var p = Player.transform.position;
        var d = new Vector2(p.x - st.CrackPos.x, p.z - st.CrackPos.z).magnitude;
        return d < 2.2f && Mathf.Abs(p.y - st.CrackPos.y) < 2.6f;
    }

    /// Переход через неоновую трещину в ДРУГОЙ мир: из реальной комнаты — в
    /// бэкрумс, из бэкрумса — обратно в реальную. Направление берётся из
    /// InBackrooms, поэтому один [E] работает в обе стороны.
    public void UseCrack()
    {
        if (State != Phase.Play) return;
        if (Time.time < _crackLockUntil) return;

        // Пока блок в руках, переноситься нельзя: он остался бы в другом мире.
        var blocks = Blocks;
        if (blocks != null)
            for (var i = 0; i < blocks.Length; i++)
                if (blocks[i] != null && blocks[i].Carried) { Toast("Сначала поставь блок [ЛКМ]."); return; }

        var toBackrooms = !InBackrooms;
        _crackLockUntil = Time.time + CrackLockSeconds;

        SwitchTo(toBackrooms);
        Player.Capture(true);
        if (Sfx.I != null) Sfx.I.Throw();
        Toast(toBackrooms
            ? Cur.Name + " — БЭКРУМС. Трещина затянула тебя."
            : Cur.Name + " — РЕАЛЬНАЯ КОМНАТА. Трещина выпустила тебя.");
    }

    // --- Головоломка -------------------------------------------------------

    /// Самая высокая копия, стоящая у выхода (или null).
    private Transform TopCopyAtExit()
    {
        var st = Cur;
        if (st == null || st.Copies == null) return null;
        Transform best = null;
        var bestY = float.NegativeInfinity;
        for (var i = 0; i < st.Copies.Length; i++)
        {
            var c = st.Copies[i];
            if (c == null || !c.gameObject.activeSelf) continue;
            var p = c.position;
            var flat = new Vector2(p.x - Cur.ExitGoal.x, p.z - Cur.ExitGoal.z).magnitude;
            if (flat <= RoomBuilder.ExitRadius && p.y > bestY)
            {
                bestY = p.y;
                best = c;
            }
        }
        return best;
    }

    /// Копия блока стоит у выхода?
    public bool CopyAtExit()
    {
        return TopCopyAtExit() != null;
    }

    /// Достаточно ли высоко стоит копия, чтобы дотянуться до выхода?
    public bool StageReached()
    {
        var t = TopCopyAtExit();
        if (t == null) return false;
        var top = t.position.y + Cabinet.Height * 0.5f;
        return top >= Cur.ExitBottom - RoomBuilder.ReachFromTop;
    }

    /// [E] в бэкрумсе: залезть на копию / вылезти в проём.
    public void BackroomsInteract()
    {
        if (!InBackrooms) return;
        var st = Cur;
        if (st == null) return;

        var t = TopCopyAtExit();
        if (t == null)
        {
            Toast("Сначала поставь блок в реальной комнате так, чтобы копия встала у выхода в стене.");
            return;
        }

        var top = t.position.y + Cabinet.Height * 0.5f;
        if (top < st.ExitBottom - RoomBuilder.ReachFromTop)
        {
            Toast(st.Blocks.Length > 1
                ? "Выход выше — поставь два блока друг на друга."
                : "Блок стоит слишком низко под выходом.");
            return;
        }

        var pp = Player.transform.position;
        var cp = t.position;
        var flat = new Vector2(pp.x - cp.x, pp.z - cp.z).magnitude;
        var onCopy = pp.y >= top - 0.2f && flat <= 1.2f;

        if (onCopy)
        {
            // Ставим игрока в сам проём: дальше он идёт вперёд сам и доходит
            // до конца тамбура, где стадия завершается (см. Update).
            Player.SpawnPos = new Vector3(cp.x - 0.9f, st.ExitBottom + 0.05f, cp.z);
            Player.Teleport(Player.SpawnPos, Player.transform.eulerAngles.y);
            Toast("Ты в проёме. Иди вперёд.");
            return;
        }

        if (flat <= 2.2f)
        {
            Player.SpawnPos = new Vector3(cp.x, top + 0.05f, cp.z);
            Player.Teleport(Player.SpawnPos, Player.transform.eulerAngles.y);
            Toast("Стоишь на копии. [E] — вылезти в проём.");
        }
        else
        {
            Toast("Подойди к копии блока у выхода.");
        }
    }

    private void EndLevel()
    {
        State = Phase.End;
        Player.MoveEnabled = false;
        Player.LookEnabled = false;
        Player.Capture(false);

        // Фиксируем результат забега: время и рекорды.
        _runTime = Mathf.Max(0f, Time.time - _runStart);
        Progress.FinishRun(_runTime);
    }

    public void BackToMenu()
    {
        // Отдельной сцены-меню больше нет: «в меню» — это перезапуск игровой
        // сцены, который снова показывает титульный экран Beyond Rooms.
        Time.timeScale = 1f;
        PauseMenuController.IsPaused = false;
        SceneManager.LoadScene("Game");
    }

    // --- Сообщения ---------------------------------------------------------

    /// Точка спавна комнаты: у авторских уровней она задана в макете, у
    /// обычных — считается автоматически.
    private static void SpawnOf(RoomBuilder.Layout lay, out Vector3 pos, out float yaw)
    {
        if (lay.CustomSpawn)
        {
            pos = new Vector3(lay.SpawnX, 0.2f, lay.SpawnZ);
            yaw = lay.SpawnYaw;
            return;
        }
        pos = lay.Corridor
            ? new Vector3(0f, 0.2f, -lay.HalfZ + 1.5f)
            : new Vector3(0f, 0.2f, 0f);
        yaw = 270f;
    }

    /// Применяет спавн текущей стадии (после постройки комнат).
    private void ApplyStageSpawn()
    {
        var lay = RoomBuilder.LayoutFor(StageIndex);
        Vector3 p;
        float yaw;
        SpawnOf(lay, out p, out yaw);
        Player.SpawnPos = p;
        Player.SpawnYaw = yaw;
    }

    /// Показать задание текущей комнаты и (в первой комнате) подсказку по
    /// управлению. Через несколько секунд текст сам гаснет.
    public void ShowObjective()
    {
        _objectiveUntil = Time.time + ObjectiveSeconds;
        if (StageIndex == 0) _hintUntil = Time.time + ObjectiveSeconds + 6f;
    }

    public void Toast(string text)
    {
        Toast(text, 4f);
    }

    /// Тост с явным временем показа: короткие подсказки (инвентарь, постройка)
    /// не должны висеть четыре секунды.
    public void Toast(string text, float seconds)
    {
        _toast = text;
        _toastUntil = Time.time + Mathf.Max(0.5f, seconds);
    }

    // --- Интерфейс ---------------------------------------------------------

    /// Масштаб интерфейса под плотность экрана (на ПК — 1).
    private static float U { get { return GuiStyles.UiScale(); } }

    private void OnGUI()
    {
        // Во время паузы игровой слой не рисуем — поверх идёт меню.
        if (PauseMenuController.IsPaused) return;

        if (State == Phase.Intro) { DrawIntro(); return; }

        var st = Cur;
        if (st == null) return;

        DrawCrosshair();
        DrawAreaLabel();
        DrawObjective();
        DrawToast();
        DrawCrackHint();

        if (State == Phase.End) DrawWin();
    }

    /// Подсказка у трещины: когда игрок подошёл, показываем, куда она ведёт.
    /// Текст зависит от мира: из реальности — в бэкрумс, из бэкрумса — обратно.
    private void DrawCrackHint()
    {
        if (!NearCrack()) return;
        var s = GuiStyles.Label(20, TextAnchor.MiddleCenter, FontStyle.Bold);
        s.normal.textColor = new Color(0.5f, 1f, 0.97f, 0.95f);
        GUI.Label(new Rect(0f, Screen.height * 0.5f + 46f * U, Screen.width, 30f * U),
            InBackrooms ? "[E] — выйти в реальную комнату" : "[E] — войти в трещину", s);
    }

    /// Вступление: кадр проявляется из темноты, по экрану идут строки, снизу
    /// тянется тонкая полоса ожидания. Раньше здесь висело служебное
    /// «НЕ ДВИГАЙСЯ · ОСТАЛОСЬ N с» — это текст для отладки, не для игры.
    private void DrawIntro()
    {
        var e = IntroSeconds - Mathf.Max(0f, _intro);     // сколько прошло

        var black = 1f - Mathf.Clamp01(e / 1.2f);
        if (black > 0.01f) Fill(new Color(0f, 0f, 0f, black));

        // Заголовок и рассказ — только у первой комнаты. Промежуточный
        // «осмотр» перед новой комнатой идёт без текста: просто проявление
        // из темноты и полоса ожидания.
        if (_introFirst)
        {
            var titleA = Mathf.Min(Mathf.Clamp01((e - 0.8f) / 1.0f),
                                   Mathf.Clamp01((IntroSeconds - 2.2f - e) / 1.2f));
            if (titleA > 0.01f)
                Banner(new Rect(0f, Screen.height * 0.33f, Screen.width, Screen.height * 0.14f),
                    "ПУСТЫЕ КОМНАТЫ", 0.075f, new Color(0.96f, 0.91f, 0.62f, titleA));

            var line = e < 1.8f
                ? "Ты не помнишь, как здесь оказался…"
                : (e < 3.4f ? "Стены помнят больше, чем люди." : "Найди выход.");
            var lineA = Mathf.Clamp01((e - 1.0f) / 1.0f);
            if (lineA > 0.01f)
                Banner(new Rect(0f, Screen.height * 0.55f, Screen.width, Screen.height * 0.08f),
                    line, 0.028f, new Color(0.88f, 0.88f, 0.9f, lineA));
        }

        // Полоса ожидания.
        var p = 1f - Mathf.Clamp01(_intro / Mathf.Max(0.01f, IntroSeconds));
        var w = Screen.width * 0.3f;
        var x = (Screen.width - w) * 0.5f;
        var y = Screen.height * 0.68f;
        var prev = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, 0.14f);
        GUI.DrawTexture(new Rect(x, y, w, 3f), Texture2D.whiteTexture);
        GUI.color = new Color(0.96f, 0.91f, 0.62f, 0.7f);
        GUI.DrawTexture(new Rect(x, y, w * p, 3f), Texture2D.whiteTexture);
        GUI.color = prev;

        // Пропуск осмотра: на телефоне (и при включённом клавишей Y мобильном
        // интерфейсе) — экранная кнопка, на ПК — подсказка про пробел.
        // Кнопка внизу по центру: не перекрывает заголовок и полосу ожидания.
        var mobileUi = Application.isMobilePlatform
            || (_mobileInput != null && _mobileInput.ForceShow);

        if (mobileUi)
        {
            var bw = 220f * U;
            var bh = 56f * U;
            if (GUI.Button(new Rect((Screen.width - bw) * 0.5f, Screen.height * 0.78f, bw, bh),
                    "Пропустить"))
                FinishIntro(true);
        }
        else
        {
            var s = GuiStyles.Label(17, TextAnchor.MiddleCenter);
            s.normal.textColor = new Color(0.8f, 0.8f, 0.84f, 0.75f);
            GUI.Label(new Rect(0f, Screen.height * 0.78f, Screen.width, 28f * U),
                "Пробел — пропустить", s);
        }
    }

    /// Тихая подпись мира сверху: где мы и какая это комната по счёту.
    private void DrawAreaLabel()
    {
        var area = InBackrooms ? "БЭКРУМС" : "РЕАЛЬНОСТЬ";
        var s = GuiStyles.Label(18, TextAnchor.UpperCenter, FontStyle.Bold, true);
        s.normal.textColor = InBackrooms
            ? new Color(0.97f, 0.86f, 0.45f, 0.6f)
            : new Color(0.88f, 0.9f, 0.95f, 0.5f);
        var key = StageIndex * 2 + (InBackrooms ? 1 : 0);
        if (key != _areaKey || string.IsNullOrEmpty(_areaText))
        {
            _areaKey = key;
            _areaText = area + "   " + (StageIndex + 1) + " / " + Stages.Length;
        }
        GUI.Label(new Rect(0f, 12f * U, Screen.width, 26f * U), _areaText, s);
    }

    /// Задание и подсказка по управлению. Показываются после входа в комнату и
    /// плавно гаснут — постоянный текст на экране превращал игру в отладку.
    private void DrawObjective()
    {
        if (Time.time > _objectiveUntil) return;

        var alpha = Mathf.Clamp01((_objectiveUntil - Time.time) / 1.5f);

        var s = GuiStyles.Label(20, TextAnchor.UpperCenter, FontStyle.Normal, true);
        s.normal.textColor = new Color(0.84f, 0.9f, 1f, 0.92f * alpha);
        GUI.Label(new Rect(Screen.width * 0.08f, 42f * U, Screen.width * 0.84f, 30f * U), ObjectiveText(), s);

        // Управление подсказываем только в первой комнате и только первое время.
        if (Time.time < _hintUntil && StageIndex == 0)
        {
            var h = GuiStyles.Label(17, TextAnchor.UpperCenter);
            h.normal.textColor = new Color(0.8f, 0.8f, 0.84f, 0.8f * alpha);
            GUI.Label(new Rect(Screen.width * 0.05f, 70f * U, Screen.width * 0.9f, 26f * U),
                Application.isMobilePlatform
                    ? "Джойстик — идти   ·   ВЗЯТЬ: тап — взять/поставить, держать — кинуть   ·   A: тап — прыжок, держать — присед"
                    : "WASD — идти   ·   [E] — взять   ·   ЛКМ — поставить", h);
        }
    }

    /// Что делать прямо сейчас — по состоянию комнаты и мира.
    private string ObjectiveText()
    {
        var st = Cur;
        if (st == null) return "";

        var two = st.Blocks != null && st.Blocks.Length > 1;

        if (InBackrooms)
            return two
                ? "Поднимись по копиям к проёму и вылези наружу."
                : "Дойди до копии у проёма и вылези наружу.";

        return two
            ? "Сложи две тумбы у проёма, затем войди в неоновую трещину [E]."
            : "Отнеси тумбу к проёму, затем войди в неоновую трещину [E].";
    }

    /// Короткая строка-подсказка внизу: подбирается и гаснет сама.
    private void DrawToast()
    {
        if (Time.time >= _toastUntil || string.IsNullOrEmpty(_toast)) return;

        var a = Mathf.Clamp01((_toastUntil - Time.time) / 0.8f);
        var s = GuiStyles.Label(18, TextAnchor.LowerCenter, FontStyle.Normal, true);
        s.normal.textColor = new Color(1f, 0.95f, 0.74f, a);
        GUI.Label(new Rect(0f, Screen.height - 92f * U, Screen.width, 28f * U), _toast, s);
    }

    /// Финал: затемнение и итог.
    private void DrawWin()
    {
        if (!_winSound)
        {
            _winSound = true;
            if (Sfx.I != null) Sfx.I.Win();
        }

        Fill(new Color(0f, 0f, 0f, 0.86f));
        Banner(new Rect(0f, Screen.height * 0.24f, Screen.width, Screen.height * 0.12f),
            "ТЫ ВЫБРАЛСЯ", 0.075f, new Color(0.97f, 0.92f, 0.62f));

        // Итог забега. Раньше здесь была одна строка «Пройдено комнат: N» —
        // по ней нельзя было понять, как ты прошёл.
        var best = Progress.BestTime;
        var isRecord = best <= 0f || _runTime <= best + 0.01f;
        var stats =
            "Время: " + Progress.FormatTime(_runTime) + (isRecord ? "   (рекорд)" : "") + "\n" +
            "Лучшее время: " + Progress.FormatTime(best);

        var s = GuiStyles.Label(Mathf.RoundToInt(Screen.height * 0.026f), TextAnchor.UpperCenter, FontStyle.Normal, true);
        s.normal.textColor = new Color(0.88f, 0.88f, 0.92f);
        GUI.Label(new Rect(0f, Screen.height * 0.4f, Screen.width, Screen.height * 0.2f), stats, s);

        var w = 260f;
        var gap = 24f;
        var y = Screen.height * 0.66f;
        var r1 = new Rect((Screen.width - w) * 0.5f - (w * 0.5f + gap * 0.5f), y, w, 54f);
        var r2 = new Rect((Screen.width - w) * 0.5f + (w * 0.5f + gap * 0.5f), y, w, 54f);

        if (GUI.Button(r1, "Ещё раз")) RestartRun();
        if (GUI.Button(r2, "В главное меню")) BackToMenu();
    }

    /// Заново, сразу в игру (без титульного экрана).
    private void RestartRun()
    {
        Time.timeScale = 1f;
        PauseMenuController.IsPaused = false;
        PauseMenuController.SkipTitleOnce = true;
        SceneManager.LoadScene("Game");
    }

    private static GUIStyle Rich(int size, Color color)
    {
        var s = GuiStyles.Label(size, TextAnchor.UpperLeft, FontStyle.Normal, true);
        s.normal.textColor = color;
        return s;
    }

    private static void Banner(Rect rect, string text, float sizeFactor, Color color)
    {
        var s = GuiStyles.Label(Mathf.RoundToInt(Screen.height * sizeFactor), TextAnchor.MiddleCenter, FontStyle.Bold);
        s.normal.textColor = color;
        GUI.Label(rect, text, s);
    }

    private static void Fill(Color c)
    {
        var prev = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prev;
    }

    /// Прицел по центру экрана — маленький крестик.
    private static void DrawCrosshair()
    {
        var cx = Screen.width * 0.5f;
        var cy = Screen.height * 0.5f;
        var t = 2f;                                   // толщина
        var len = Mathf.Max(6f, Screen.height * 0.012f) * (PlayerInteractor.AimAtBlock ? 1.35f : 1f); // длина луча
        var gap = len * 0.45f;                        // зазор в центре

        var prev = GUI.color;
        // Наведение на предмет подсвечиваем: прицел желтеет и расходится —
        // сразу видно, что предмет можно взять.
        GUI.color = PlayerInteractor.AimAtBlock
            ? new Color(1f, 0.85f, 0.35f, 0.95f)
            : new Color(1f, 1f, 1f, 0.75f);

        GUI.DrawTexture(new Rect(cx - t * 0.5f, cy - gap - len, t, len), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(cx - t * 0.5f, cy + gap, t, len), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(cx - gap - len, cy - t * 0.5f, len, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(cx + gap, cy - t * 0.5f, len, t), Texture2D.whiteTexture);

        // Центральная точка.
        GUI.DrawTexture(new Rect(cx - 1f, cy - 1f, 2f, 2f), Texture2D.whiteTexture);

        GUI.color = prev;
    }

    // --- Автотест ----------------------------------------------------------

    /// Запускается ключом -selftest: быстро проходит интро, проверяет, что мир
    /// собрался и игрок стоит на полу, решает первую стадию и проверяет переход
    /// во вторую комнату.
    private IEnumerator SelfTest()
    {
        _intro = 0.1f;
        yield return new WaitForSeconds(1.5f);

        // Ждём, пока игрок реально встанет на пол: после загрузки тяжёлой
        // модели первый кадр длинный, и флаг Grounded может быть ещё false.
        var waitGround = 0f;
        while (!Player.Grounded && waitGround < 4f)
        {
            waitGround += Time.deltaTime;
            yield return null;
        }

        var ok = Stages != null && Stages.Length == RoomBuilder.StageCount && Player != null && Player.Grounded;

        SwitchTo(true);
        Cur.Blocks[0].ForcePlace(Cur.Real, Cur.ExitGoal);
        yield return null;
        var atExit = CopyAtExit();
        var reached = StageReached();

        Player.Teleport(new Vector3(Cur.ExitGoal.x + 1.5f, 0.1f, Cur.ExitGoal.z), 270f);
        yield return null;
        BackroomsInteract();                       // залезть на копию
        yield return null;
        BackroomsInteract();                       // войти в проём
        yield return null;
        Player.DriveForward = true;
        var t = 0f;
        while (t < 15f && StageIndex == 0)
        {
            t += Time.deltaTime;
            yield return null;
        }
        Player.DriveForward = false;
        var advanced = StageIndex == 1;

        // Проверка меню паузы: ESC-логика ставит timeScale=0 и снимает обратно.
        var pause = Object.FindFirstObjectByType<PauseMenuController>();
        var pauseOk = false;
        if (pause != null)
        {
            pause.TogglePause();
            yield return null;
            pauseOk = PauseMenuController.IsPaused && Mathf.Approximately(Time.timeScale, 0f);
            pause.TogglePause();
            yield return null;
            pauseOk = pauseOk && !PauseMenuController.IsPaused && Mathf.Approximately(Time.timeScale, 1f);
        }

        ok = ok && atExit && reached && advanced && pauseOk;

        // --- Трещина как двусторонний портал ---
        // Проверяем то, что нельзя увидеть в логе иначе: трещина есть в ОБЕИХ
        // комнатах пары, а [E] у неё переводит в другой мир в обе стороны.
        _intro = 0.01f;                  // проматываем «осмотр» новой комнаты
        yield return new WaitForSeconds(0.3f);

        var inReal = !InBackrooms && State == Phase.Play;
        var crackInReal = Cur.Real != null && Cur.Real.Find("NeonCrack") != null;
        var crackInBack = Cur.Back != null && Cur.Back.Find("NeonCrack") != null;

        // Встаём у трещины (она на стене напротив выхода) и уходим в бэкрумс.
        var near = new Vector3(Cur.CrackPos.x - Mathf.Sign(Cur.CrackPos.x) * 1.0f, 0.2f, 0f);
        Player.Teleport(near, 0f);
        yield return null;
        var nearOk = NearCrack();

        UseCrack();
        yield return null;
        var wentBack = InBackrooms;

        // Обратный переход. Пауза в CrackLockSeconds не даёт трещине
        // сработать дважды мгновенно — её надо переждать, иначе тест
        // проверял бы блокировку, а не сам переход.
        yield return new WaitForSeconds(0.8f);
        var nearInBack = NearCrack();
        UseCrack();
        yield return null;
        var cameBack = !InBackrooms;

        Debug.Log(string.Format(
            "CRACK: вРеальности={0} трещина_реал={1} трещина_бэк={2} рядом={3} ушёл_в_бэк={4} рядом_в_бэк={5} вернулся={6}",
            inReal, crackInReal, crackInBack, nearOk, wentBack, nearInBack, cameBack));

        ok = ok && inReal && crackInReal && crackInBack && nearOk && wentBack && nearInBack && cameBack;

        // Возвращаем игрока на спавн комнаты: проверка трещины телепортировала
        // его к стене, и без этого финальная строка «на_земле» врала бы —
        // он ещё падал бы в момент лога.
        ApplyStageSpawn();
        Player.Teleport(Player.SpawnPos, Player.SpawnYaw);
        var landWait = 0f;
        while (!Player.Grounded && landWait < 3f)
        {
            landWait += Time.deltaTime;
            yield return null;
        }

        // Управление снова выключаем: проверка трещины проматывает интро и
        // включает его, а дальше идёт тест мобильных кнопок, который жмёт «A».
        // При включённом управлении это настоящий прыжок, и игрок к финальной
        // строке лога оказывался в воздухе — «на_земле» ложно становилось
        // False. При выключенном движении тест проверяет ровно сигналы кнопок.
        Player.MoveEnabled = false;

        // --- Раскладка HUD ---
        // Слоты полупрозрачные, по пикселям их положение не проверить надёжно,
        // поэтому проверяем числами: ряд по центру снизу, октагоны сгенерированы.
        var sb = BuildTool.SlotsBounds();
        var centered = Mathf.Abs(sb.center.x - Screen.width * 0.5f) < 2f;
        var atBottom = sb.yMax <= Screen.height && sb.y > Screen.height * 0.75f;
        var octa = UISprites.Octagon() != null;

        Debug.Log(string.Format(
            "UI LAYOUT: slots=({0:F0},{1:F0},{2:F0}x{3:F0}) centered={4} bottom={5} octagon={6}",
            sb.x, sb.y, sb.width, sb.height, centered, atBottom, octa));

        ok = ok && centered && atBottom && octa;

        // --- Мобильные кнопки: тап против удержания ---
        // Проверяем прямо на устройстве ввода, синтетическими нажатиями:
        //   ВЗЯТЬ:  тап -> Interact (взять/поставить), удержание -> Throw
        //   A:      тап -> Jump, удержание -> Crouch
        var miTest = Player != null ? Player.GetComponent<MobileInput>() : null;
        if (miTest != null)
        {
            var wasForce = miTest.ForceShow;
            miTest.ForceShow = true;      // на ПК слой иначе выключен
            yield return null;

            miTest.TestResetCounters();

            // Тап по «ВЗЯТЬ»: должно быть Interact, но не Throw.
            miTest.TestBegan(miTest.ActionRect.center);
            yield return null;
            miTest.TestEnded(miTest.ActionRect.center);
            yield return null;
            var tapOk = miTest.TestInteractCount == 1 && miTest.TestThrowCount == 0;

            // Удержание «ВЗЯТЬ»: должно быть Throw, но не Interact.
            miTest.TestResetCounters();
            miTest.TestBegan(miTest.ActionRect.center);
            yield return new WaitForSecondsRealtime(0.35f);
            miTest.TestEnded(miTest.ActionRect.center);
            yield return null;
            var holdOk = miTest.TestThrowCount == 1 && miTest.TestInteractCount == 0;

            // Тап по «A»: прыжок, без приседа.
            miTest.TestResetCounters();
            miTest.TestBegan(miTest.JumpRect.center);
            yield return null;
            miTest.TestEnded(miTest.JumpRect.center);
            yield return null;
            var jumpTapOk = miTest.TestJumpCount == 1 && miTest.TestCrouchFrames == 0;

            // Удержание «A»: присед, без прыжка.
            miTest.TestResetCounters();
            miTest.TestBegan(miTest.JumpRect.center);
            yield return new WaitForSecondsRealtime(0.35f);
            var crouchWhileHeld = miTest.TestCrouchFrames > 0;
            miTest.TestEnded(miTest.JumpRect.center);
            yield return null;
            var holdCrouchOk = crouchWhileHeld && miTest.TestJumpCount == 0;

            miTest.ForceShow = wasForce;

            Debug.Log(string.Format(
                "MOBILE BUTTONS: tapAction={0} holdAction={1} tapJump={2} holdCrouch={3}",
                tapOk, holdOk, jumpTapOk, holdCrouchOk));

            ok = ok && tapOk && holdOk && jumpTapOk && holdCrouchOk;
        }

        // Инвентарь: выбранный предмет показывается в руке, пустой слот —
        // скрывает. Проверяем прямо по состоянию BuildTool, без глаз.
        var inv = BuildTool.I;
        var invShown = false;
        var invHidden = false;
        if (inv != null)
        {
            inv.GrantHammer();
            yield return null;
            invShown = inv.ViewVisible;

            inv.SelectSlotForTest(1);   // слот 2 пуст
            yield return null;
            invHidden = !inv.ViewVisible;

            Debug.Log(string.Format("INVENTORY: shownAfterGrant={0} hiddenAfterEmptySlot={1}",
                invShown, invHidden));
        }
        ok = ok && invShown && invHidden;

        // Диагностика: реально ли менеджер графики меняет настройки движка.
        var gfx = Object.FindFirstObjectByType<GraphicsSettingsManager>();
        if (gfx != null)
        {
            gfx.SetQuality(0);
            var q = QualitySettings.GetQualityLevel();
            gfx.SetVSync(true);
            var vs = QualitySettings.vSyncCount;
            gfx.SetShadows(0);
            var sh = (int)QualitySettings.shadows;
            gfx.SetAntiAliasing(4);
            var aa = QualitySettings.antiAliasing;
            gfx.SetDrawDistance(123f);
            var draw = Camera.main != null ? Camera.main.farClipPlane : -1f;
            var resBefore = Screen.width;
            gfx.SetResolution(0);
            yield return null;
            Debug.Log(string.Format(
                "SETTINGS: quality={0}({1}) vsync={2} shadows={3} aa={4} draw={5} resBefore={6}",
                q, QualitySettings.names.Length, vs, sh, aa, draw, resBefore));

            // Вернуть нормальные значения, чтобы не портить прогон.
            gfx.SetQuality(Mathf.Max(0, QualitySettings.names.Length - 1));
            gfx.SetVSync(false);
            gfx.SetShadows(2);
            gfx.SetAntiAliasing(0);
            gfx.SetDrawDistance(300f);
        }
        else
        {
            Debug.Log("SETTINGS: GraphicsSettingsManager не найден");
        }

        Debug.Log(string.Format(
            "SELFTEST: комнаты={0} на_земле={1} у_выхода={2} достигнут_выход={3} следующая_комната={4} пауза={5}",
            Stages != null && Stages.Length == RoomBuilder.StageCount && Player != null, Player != null && Player.Grounded,
            atExit, reached, advanced, pauseOk));
        Debug.Log(ok ? "SELFTEST RESULT: OK" : "SELFTEST RESULT: FAIL");
        Application.Quit(ok ? 0 : 1);
    }
}
