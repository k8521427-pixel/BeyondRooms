using System.Collections.Generic;
using UnityEngine;

/// Вся логика настроек графики: применение к движку и сохранение в PlayerPrefs.
/// Load() вызывается в Awake, поэтому настройки поднимаются при старте игры.
/// Никаких ссылок на UI-элементы тут нет — этим занимается SettingsUI.
public class GraphicsSettingsManager : MonoBehaviour
{
    // Ключи PlayerPrefs. С префиксом, чтобы не пересекаться с другими системами.
    private const string KeyQuality = "gfx_quality";
    private const string KeyResIndex = "gfx_res_index";
    private const string KeyFullscreen = "gfx_fullscreen";
    // v2: старый ключ сбрасываем — раньше VSync по умолчанию был включён
    // пресетом качества и резал FPS до частоты монитора (60).
    private const string KeyVSync = "gfx_vsync_v2";
    private const string KeyDraw = "gfx_draw";
    private const string KeyShadows = "gfx_shadows";
    private const string KeyAA = "gfx_aa";

    /// Уникальные разрешения (по ширине×высоте), максимум частоты. Заполняется
    /// динамически из Screen.resolutions — как требует задание.
    public List<Resolution> Resolutions { get; private set; }

    public int QualityIndex { get; private set; }
    public int ResolutionIndex { get; private set; }
    public bool Fullscreen { get; private set; }
    public bool VSync { get; private set; }
    public float DrawDistance { get; private set; }
    public int ShadowsIndex { get; private set; }
    public int AntiAliasing { get; private set; }

    /// Значения по умолчанию, если сохранений ещё нет.
    public const float DefaultDrawDistance = 300f;

    private void Awake()
    {
        // Android-ядро: сначала сбросить настройки старых схем (могли остаться
        // от сломанных сборок), только потом читать значения.
        AndroidCore.SanitizeSavedGraphics();
        BuildResolutionList();
        // Постобработка живёт отдельно от пресетов качества, поэтому её
        // состояние поднимаем до применения настроек.
        GraphicsRuntime.Load();
        Load();
    }

    /// Список разрешений строится из Screen.resolutions. В редакторе он может
    /// быть пустым — тогда добавляем текущее разрешение, чтобы список не был пуст.
    private void BuildResolutionList()
    {
        Resolutions = new List<Resolution>();
        var seen = new HashSet<string>();

        var src = Screen.resolutions;
        if (src != null && src.Length > 0)
        {
            for (var i = 0; i < src.Length; i++)
            {
                var r = src[i];
                var key = r.width + "x" + r.height;
                if (seen.Contains(key)) continue;
                // Оставляем запись с наибольшей частотой обновления.
                if (Resolutions.Exists(x => x.width == r.width && x.height == r.height)) continue;
                seen.Add(key);
                Resolutions.Add(r);
            }
            // Отсортировать по площади, затем по ширине — стабильный порядок.
            Resolutions.Sort((a, b) =>
            {
                var sa = a.width * a.height;
                var sb = b.width * b.height;
                if (sa != sb) return sa.CompareTo(sb);
                return a.width.CompareTo(b.width);
            });
        }

        if (Resolutions.Count == 0 || !Resolutions.Exists(r => r.width == Screen.width && r.height == Screen.height))
            Resolutions.Add(new Resolution { width = Screen.width, height = Screen.height, refreshRate = (int)Screen.currentResolution.refreshRateRatio.value });
    }

    // --- Публичные сеттеры (их вызывает SettingsUI) -----------------------

    public void SetQuality(int index)
    {
        index = Mathf.Clamp(index, 0, QualitySettings.names.Length - 1);
        QualityIndex = index;
        QualitySettings.SetQualityLevel(index, !AndroidCore.IsAndroid);
        // SetQualityLevel перезаписывает pixelLightCount, качество текстур и
        // тени значениями пресета — на телефоне это ломало свет. Возвращаем
        // мобильные значения обратно.
        GameBootstrap.ApplyMobileGraphics();
        // После смены уровня переприменяем и то, что не входит в пресет.
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        ApplyFrameRateCap();
        QualitySettings.shadows = (ShadowQuality)ShadowsIndex;
        QualitySettings.antiAliasing = AntiAliasing;
        ApplyDrawDistance();
    }

    public void SetResolution(int index)
    {
        if (Resolutions == null || Resolutions.Count == 0) return;
        index = Mathf.Clamp(index, 0, Resolutions.Count - 1);
        ResolutionIndex = index;
        var r = Resolutions[index];
        // Современный API с FullScreenMode — без устаревших перегрузок.
        ApplyResolution(r.width, r.height, Fullscreen);
    }

    /// Применяет разрешение с поправкой на оконный режим.
    ///
    /// В окне нельзя ставить размер больше рабочего стола: тогда заголовок с
    /// кнопками «развернуть»/«закрыть» уезжает за верхний край, и окно не
    /// сдвинуть мышью. Поэтому размер подрезается под экран с запасом на рамку.
    private static void ApplyResolution(int width, int height, bool fullscreen)
    {
        // На телефоне разрешение задаёт система; SetResolution на старте —
        // одна из причин серого экрана. На Android это полный no-op.
        if (AndroidCore.IsAndroid) return;
        if (!fullscreen && !Application.isMobilePlatform)
        {
            var maxW = Mathf.Max(800, Screen.currentResolution.width - 80);
            var maxH = Mathf.Max(600, Screen.currentResolution.height - 120);
            if (width > maxW || height > maxH)
            {
                var k = Mathf.Min(maxW / (float)width, maxH / (float)height);
                width = Mathf.Max(800, Mathf.RoundToInt(width * k));
                height = Mathf.Max(600, Mathf.RoundToInt(height * k));
            }
        }
        Screen.SetResolution(width, height,
            fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
    }

    public void SetFullscreen(bool value)
    {
        Fullscreen = value;
        var w = Screen.width;
        var h = Screen.height;
        if (Resolutions != null && Resolutions.Count > 0)
        {
            var r = Resolutions[Mathf.Clamp(ResolutionIndex, 0, Resolutions.Count - 1)];
            w = r.width;
            h = r.height;
        }
        ApplyResolution(w, h, value);
    }

    public void SetVSync(bool value)
    {
        VSync = value;
        QualitySettings.vSyncCount = value ? 1 : 0;
        ApplyFrameRateCap();
    }

    /// Потолок кадров. При включённом VSync его задаёт vsyncCount (частота
    /// монитора), а Application.targetFrameRate игнорируется. При выключенном
    /// VSync единственный ограничитель — targetFrameRate, поэтому там нужно
    /// ставить -1, иначе FPS упирается в 60.
    private void ApplyFrameRateCap()
    {
        // ПК: -1 всегда (при включённом VSync потолок задаёт монитор,
        // при выключенном ограничения нет). Телефон: 60 ради батареи.
        Application.targetFrameRate = Application.isMobilePlatform ? 60 : -1;
    }

    public void SetDrawDistance(float value)
    {
        DrawDistance = Mathf.Clamp(value, 50f, 2000f);
        ApplyDrawDistance();
    }

    private void ApplyDrawDistance()
    {
        var cam = Camera.main;
        if (cam != null) cam.farClipPlane = DrawDistance;
        ApplyTextureSharpness();
    }

    /// Резкость текстур на удалении привязана к дальности прорисовки.
    ///
    /// Раньше ползунок «прописовка» менял только обрезку камеры, а текстуры
    /// вдали всё равно брали грубый мип — на глаз это выглядело так, будто
    /// чётко видно только в метре от игрока. Теперь чем больше дальность, тем
    /// сильнее отрицательный mip-bias (текстуры берут более детальный мип) и
    /// выше анизотропия; при малой дальности наоборот — мягче и дешевле.
    private void ApplyTextureSharpness()
    {
        var t = Mathf.InverseLerp(50f, 2000f, DrawDistance);   // 0..1

        // Отрицательный bias = резче вдали. Держим в разумных пределах,
        // чтобы не ловить сильную рябь на мелкой плитке.
        var bias = Mathf.Lerp(0.5f, -1.5f, t);

        // На телефоне не перебираем все текстуры: дорого и опасно на старте.
        if (AndroidCore.IsAndroid) return;
        var textures = Resources.FindObjectsOfTypeAll<Texture2D>();
        for (var i = 0; i < textures.Length; i++)
        {
            var tex = textures[i];
            if (tex == null) continue;
            tex.mipMapBias = bias;
        }

        // Анизотропия: на большую дистанцию — принудительно, на малую — по
        // текстуре. Это тоже влияет на чёткость пола/стен под углом.
        QualitySettings.anisotropicFiltering = t > 0.35f
            ? AnisotropicFiltering.ForceEnable
            : AnisotropicFiltering.Enable;
    }

    public void SetShadows(int index)
    {
        ShadowsIndex = Mathf.Clamp(index, 0, 2);
        QualitySettings.shadows = (ShadowQuality)ShadowsIndex;
    }

    public void SetAntiAliasing(int value)
    {
        AntiAliasing = value;
        QualitySettings.antiAliasing = value;
    }

    // --- Сохранение / загрузка --------------------------------------------

    public void Save()
    {
        PlayerPrefs.SetInt(KeyQuality, QualityIndex);
        PlayerPrefs.SetInt(KeyResIndex, ResolutionIndex);
        PlayerPrefs.SetInt(KeyFullscreen, Fullscreen ? 1 : 0);
        PlayerPrefs.SetInt(KeyVSync, VSync ? 1 : 0);
        PlayerPrefs.SetFloat(KeyDraw, DrawDistance);
        PlayerPrefs.SetInt(KeyShadows, ShadowsIndex);
        PlayerPrefs.SetInt(KeyAA, AntiAliasing);
        PlayerPrefs.Save();
    }

    public void Load()
    {
        QualityIndex = PlayerPrefs.GetInt(KeyQuality, QualitySettings.GetQualityLevel());
        ResolutionIndex = PlayerPrefs.GetInt(KeyResIndex, IndexOfCurrentResolution());
        Fullscreen = PlayerPrefs.GetInt(KeyFullscreen, Screen.fullScreen ? 1 : 0) == 1;
        VSync = PlayerPrefs.GetInt(KeyVSync, 0) == 1; // по умолчанию выкл: без лимита FPS
        DrawDistance = PlayerPrefs.GetFloat(KeyDraw, DefaultDrawDistance);
        ShadowsIndex = PlayerPrefs.GetInt(KeyShadows, (int)QualitySettings.shadows);
        AntiAliasing = PlayerPrefs.GetInt(KeyAA, QualitySettings.antiAliasing);

        // Применяем загруженное к движку. На Android — отложенно, после меню
        // (см. AndroidCore): графика в Awake ломала старт на телефоне.
        AndroidCore.ApplyGraphicsAfterMenu(this, ApplyLoadedToEngine);
    }

    private void ApplyLoadedToEngine()
    {
        QualitySettings.SetQualityLevel(Mathf.Clamp(QualityIndex, 0, QualitySettings.names.Length - 1), !AndroidCore.IsAndroid);
        GameBootstrap.ApplyMobileGraphics();
        QualitySettings.vSyncCount = VSync ? 1 : 0;
        ApplyFrameRateCap();
        QualitySettings.shadows = (ShadowQuality)Mathf.Clamp(ShadowsIndex, 0, 2);
        QualitySettings.antiAliasing = AntiAliasing;

        if (Resolutions != null && Resolutions.Count > 0)
        {
            ResolutionIndex = Mathf.Clamp(ResolutionIndex, 0, Resolutions.Count - 1);
            var r = Resolutions[ResolutionIndex];
            ApplyResolution(r.width, r.height, Fullscreen);
        }
        ApplyDrawDistance();
    }

    private int IndexOfCurrentResolution()
    {
        if (Resolutions == null) return 0;
        for (var i = 0; i < Resolutions.Count; i++)
            if (Resolutions[i].width == Screen.width && Resolutions[i].height == Screen.height) return i;
        return Mathf.Max(0, Resolutions.Count - 1);
    }

    /// Сброс к значениям по умолчанию (пригодится для кнопки «Сброс»).
    public void ResetToDefaults()
    {
        QualityIndex = QualitySettings.names.Length - 1;
        ResolutionIndex = IndexOfCurrentResolution();
        Fullscreen = true;
        VSync = false;
        DrawDistance = DefaultDrawDistance;
        ShadowsIndex = (int)ShadowQuality.All;
        AntiAliasing = 0;
        SetQuality(QualityIndex);
        SetFullscreen(Fullscreen);
        SetVSync(VSync);
        SetShadows(ShadowsIndex);
        SetAntiAliasing(AntiAliasing);
        SetDrawDistance(DrawDistance);
        Save();
    }
}
