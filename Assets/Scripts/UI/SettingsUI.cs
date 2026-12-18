using UnityEngine;
using UnityEngine.UI;

/// Связывает UI-элементы (ChoiceRow / Slider / Toggle) с GraphicsSettingsManager.
/// Ссылки можно задать в инспекторе или передать методом Wire() — если UI
/// строится кодом. При любом изменении значение применяется и сохраняется.
public class SettingsUI : MonoBehaviour
{
    [Header("Ссылки на элементы (можно задать в инспекторе)")]
    public ChoiceRow QualityRow;
    public ChoiceRow ResolutionRow;
    public Toggle FullscreenToggle;
    public Toggle VSyncToggle;
    public ChoiceRow ShadowsRow;
    public ChoiceRow AntiAliasingRow;
    public Slider DrawDistanceSlider;
    public Button BackButton;

    [Header("Музыка")]
    public Slider MusicVolumeSlider;
    public Toggle MusicOnToggle;
    public Slider SfxVolumeSlider;

    [Header("Управление")]
    public Slider SensitivitySlider;

    /// Размер экранных кнопок HUD (0.7..1.6). На телефоне — единственный
    /// способ подогнать джойстик и кнопки под свою руку.
    public Slider ButtonSizeSlider;

    [Header("Прочее")]
    public Toggle ShowFpsToggle;

    /// Постобработка (цветокоррекция, виньетка, сканлайны…). Хранится не в
    /// GraphicsSettingsManager, а в GraphicsRuntime: это отдельная подсистема,
    /// которая решает набор эффектов по платформе.
    public Toggle PostToggle;

    /// Уровень пикселизации фильтра: 1x — как задумано, дальше клетка крупнее.
    public ChoiceRow PixelRow;

    [Header("Менеджер настроек")]
    public GraphicsSettingsManager Manager;

    // Пока true — слушатели не срабатывают. Нужно, чтобы установка текущих
    // значений в Refresh() не вызывала ложных «изменений» и записи в PlayerPrefs.
    private bool _suppress;

    private static readonly string[] ShadowNames = { "Выкл", "Жёсткие", "Все" };
    private static readonly int[] AaValues = { 0, 2, 4, 8 };
    private static readonly string[] AaNames = { "Выкл", "2x", "4x", "8x" };

    /// Подключить менеджер и ссылки, заполнить списки и повесить слушатели.
    /// Вызывается из PauseMenuController после постройки UI.
    public void Wire(GraphicsSettingsManager manager)
    {
        Manager = manager;
        Populate();
        HookListeners();
        Refresh();
    }

    private void Populate()
    {
        // Качество — имена пресетов из движка.
        if (QualityRow != null) QualityRow.SetOptions(QualitySettings.names);

        // Разрешения — динамически из Screen.resolutions.
        if (ResolutionRow != null && Manager != null)
        {
            var res = Manager.Resolutions;
            var opts = new string[res.Count];
            for (var i = 0; i < res.Count; i++)
                opts[i] = res[i].width + " x " + res[i].height;
            ResolutionRow.SetOptions(opts);
        }

        // Тени — ShadowQuality (Disable / HardOnly / All).
        if (ShadowsRow != null) ShadowsRow.SetOptions(ShadowNames);

        // Антиалиасинг — фиксированный набор значений.
        if (AntiAliasingRow != null) AntiAliasingRow.SetOptions(AaNames);

        // Пикселизация — фиксированные уровни клетки.
        if (PixelRow != null) PixelRow.SetOptions(GraphicsRuntime.PixelLevelNames);

        // Дальность прорисовки — 50..2000.
        if (DrawDistanceSlider != null)
        {
            DrawDistanceSlider.minValue = 50f;
            DrawDistanceSlider.maxValue = 2000f;
            DrawDistanceSlider.wholeNumbers = true;
        }

        // Громкость музыки — 0..1.
        if (MusicVolumeSlider != null)
        {
            MusicVolumeSlider.minValue = 0f;
            MusicVolumeSlider.maxValue = 1f;
            MusicVolumeSlider.wholeNumbers = false;
        }

// Громкость звуков — 0..1.
        if (SfxVolumeSlider != null)
        {
            SfxVolumeSlider.minValue = 0f;
            SfxVolumeSlider.maxValue = 1f;
            SfxVolumeSlider.wholeNumbers = false;
        }

        // Чувствительность мыши: 0.2..4 (двойка — исходная скорость обзора).
        if (SensitivitySlider != null)
        {
            SensitivitySlider.minValue = 0.2f;
            SensitivitySlider.maxValue = 4f;
            SensitivitySlider.wholeNumbers = false;
        }

        // Размер экранных кнопок: те же пределы, что в MobileInput.ButtonScale.
        if (ButtonSizeSlider != null)
        {
            ButtonSizeSlider.minValue = 0.7f;
            ButtonSizeSlider.maxValue = 1.6f;
            ButtonSizeSlider.wholeNumbers = false;
        }
    }

    private void HookListeners()
    {
        if (QualityRow != null) QualityRow.ValueChanged += OnQuality;
        if (ResolutionRow != null) ResolutionRow.ValueChanged += OnResolution;
        if (FullscreenToggle != null) FullscreenToggle.onValueChanged.AddListener(OnFullscreen);
        if (VSyncToggle != null) VSyncToggle.onValueChanged.AddListener(OnVSync);
        if (ShadowsRow != null) ShadowsRow.ValueChanged += OnShadows;
        if (AntiAliasingRow != null) AntiAliasingRow.ValueChanged += OnAntiAliasing;
        if (DrawDistanceSlider != null) DrawDistanceSlider.onValueChanged.AddListener(OnDrawDistance);
        if (BackButton != null) BackButton.onClick.AddListener(OnBack);
        if (MusicVolumeSlider != null) MusicVolumeSlider.onValueChanged.AddListener(OnMusicVolume);
        if (MusicOnToggle != null) MusicOnToggle.onValueChanged.AddListener(OnMusicOn);
        if (ShowFpsToggle != null) ShowFpsToggle.onValueChanged.AddListener(OnShowFps);
        if (PostToggle != null) PostToggle.onValueChanged.AddListener(OnPost);
        if (PixelRow != null) PixelRow.ValueChanged += OnPixelLevel;
        if (SfxVolumeSlider != null) SfxVolumeSlider.onValueChanged.AddListener(OnSfxVolume);
        if (SensitivitySlider != null) SensitivitySlider.onValueChanged.AddListener(OnSensitivity);
        if (ButtonSizeSlider != null) ButtonSizeSlider.onValueChanged.AddListener(OnButtonSize);
    }

    /// Обновить элементы по текущим значениям менеджера.
    public void Refresh()
    {
        if (Manager == null) return;
        _suppress = true;

        if (QualityRow != null) QualityRow.Index = Manager.QualityIndex;
        if (ResolutionRow != null) ResolutionRow.Index = Manager.ResolutionIndex;
        if (FullscreenToggle != null) FullscreenToggle.isOn = Manager.Fullscreen;
        if (VSyncToggle != null) VSyncToggle.isOn = Manager.VSync;
        if (ShadowsRow != null) ShadowsRow.Index = Manager.ShadowsIndex;
        if (DrawDistanceSlider != null) DrawDistanceSlider.value = Manager.DrawDistance;

        if (AntiAliasingRow != null)
        {
            var idx = System.Array.IndexOf(AaValues, Manager.AntiAliasing);
            AntiAliasingRow.Index = idx < 0 ? 0 : idx;
        }

        var mus = MusicManager.I;
        if (mus != null)
        {
            if (MusicVolumeSlider != null) MusicVolumeSlider.value = mus.Volume;
            if (MusicOnToggle != null) MusicOnToggle.isOn = !mus.Muted;
        }

        if (ShowFpsToggle != null && FpsCounter.I != null) ShowFpsToggle.isOn = FpsCounter.I.Visible;
        if (PostToggle != null) PostToggle.isOn = GraphicsRuntime.PostEnabled;
        if (PixelRow != null) PixelRow.Index = GraphicsRuntime.PixelLevel;

        if (SfxVolumeSlider != null && Sfx.I != null) SfxVolumeSlider.value = Sfx.I.Volume;
        if (SensitivitySlider != null)
            SensitivitySlider.value = PlayerController.MouseSensitivity;

        if (ButtonSizeSlider != null)
            ButtonSizeSlider.value = MobileInput.ButtonScale;

        _suppress = false;
    }

    /// BackButton закрывает экран настроек. Ссылку на паузу даёт PauseMenuController
    /// через это событие.
    public System.Action BackClicked;
    private void OnBack()
    {
        if (BackClicked != null) BackClicked();
    }

    // --- Обработчики изменений --------------------------------------------

    private void OnQuality(int i)
    {
        if (_suppress || Manager == null) return;
        Manager.SetQuality(i);
        Manager.Save();
    }

    private void OnResolution(int i)
    {
        if (_suppress || Manager == null) return;
        Manager.SetResolution(i);
        Manager.Save();
    }

    private void OnFullscreen(bool v)
    {
        if (_suppress || Manager == null) return;
        Manager.SetFullscreen(v);
        Manager.Save();
    }

    private void OnVSync(bool v)
    {
        if (_suppress || Manager == null) return;
        Manager.SetVSync(v);
        Manager.Save();
    }

    private void OnShadows(int i)
    {
        if (_suppress || Manager == null) return;
        Manager.SetShadows(i);
        Manager.Save();
    }

    private void OnAntiAliasing(int i)
    {
        if (_suppress || Manager == null) return;
        var v = AaValues[Mathf.Clamp(i, 0, AaValues.Length - 1)];
        Manager.SetAntiAliasing(v);
        Manager.Save();
    }

    private void OnDrawDistance(float v)
    {
        if (_suppress || Manager == null) return;
        Manager.SetDrawDistance(v);
        Manager.Save();
    }

    private void OnMusicVolume(float v)
    {
        if (_suppress || MusicManager.I == null) return;
        MusicManager.I.SetVolume(v);
    }

    private void OnMusicOn(bool on)
    {
        if (_suppress || MusicManager.I == null) return;
        MusicManager.I.SetMuted(!on);
    }

    private void OnShowFps(bool on)
    {
        if (_suppress || FpsCounter.I == null) return;
        FpsCounter.I.Visible = on;
    }

    private void OnPost(bool on)
    {
        if (_suppress) return;
        GraphicsRuntime.SetPostEnabled(on);
    }

    private void OnPixelLevel(int i)
    {
        if (_suppress) return;
        GraphicsRuntime.SetPixelLevel(i);
    }

    private void OnSfxVolume(float v)
    {
        if (_suppress || Sfx.I == null) return;
        Sfx.I.SetVolume(v);
    }

    /// Чувствительность обзора мышью. Хранится в PlayerPrefs и сразу
    /// применяется, чтобы регулировать можно было прямо в игре.
    private void OnSensitivity(float v)
    {
        if (_suppress) return;
        PlayerController.SetMouseSensitivity(v);
    }

    /// Размер экранных кнопок. PauseMenu открыт — HUD не рисуется, поэтому
    /// изменение видно сразу после закрытия меню.
    private void OnButtonSize(float v)
    {
        if (_suppress) return;
        MobileInput.SetButtonScale(v);
    }
}

