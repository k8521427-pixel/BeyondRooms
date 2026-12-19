using UnityEngine;

/// Параметры единственного эффекта постобработки — пикселизации с
/// квантованием цвета и матрицей Байера (порт шейдера из Godot).
public struct PostSettings
{
    /// 0 — фильтр выключен целиком (PostFX сделает простой blit).
    public float Strength;

    /// Сторона клетки в пикселях экрана: 1 — без пикселизации, 16 — максимум.
    public float PixelSize;

    /// Число уровней цвета на канал. Чем меньше, тем грубее палитра.
    public float ColorLevels;

    /// Сила Bayer-дитеринга: разбивает ступеньки квантования в сетку.
    public float DitherStrength;

    /// Затемнение углов кадра (0 — выкл). Даёт эффект «фонарика» и сгущает
    /// темноту по краям — картинка становится камернее и тревожнее.
    public float Vignette;
}

/// Определяет графические возможности по платформе и пресету качества.
public static class GraphicsRuntime
{
    private const string KeyPost = "gfx_post";
    private const string KeyPixel = "gfx_pixel_level";

    /// Пользовательский выключатель постобработки из настроек.
    public static bool PostEnabled { get; private set; } = true;

    /// Уровни пикселизации по номерам от 1 до 9. Уровень 5 — ровно тот вид,
    /// что был до появления настройки (множитель 1.0 к клетке профиля).
    /// Ниже 5 клетка крупнее (эффект сильнее), выше 5 — мельче: пикселей на
    /// экране больше, картинка чище.
    ///
    /// Шаги нелинейные: близкие множители (0.9, 0.85, 0.8) после округления
    /// давали одинаковую клетку, и соседние уровни выглядели как один и тот же.
    public static readonly float[] PixelLevelScales =
        { 1.55f, 1.35f, 1.15f, 1.07f, 1.00f, 0.85f, 0.70f, 0.55f, 0.40f };

    /// Подписи уровней: просто номера, чтобы строка значения не обрезалась.
    public static readonly string[] PixelLevelNames = { "1", "2", "3", "4", "5", "6", "7", "8", "9" };

    /// Уровень 5 из 9 — текущий вид, он же по умолчанию (индекс 4).
    private const int DefaultPixelLevel = 4;

    /// Текущий уровень пикселизации (индекс в PixelLevelNames).
    public static int PixelLevel { get; private set; } = DefaultPixelLevel;

    /// Телефон или планшет: там клетка фильтра мельче, иначе экран теряет
    /// детали, которых и так немного.
    public static bool IsMobile
    {
        get { return Application.isMobilePlatform; }
    }

    public static void Load()
    {
        PostEnabled = PlayerPrefs.GetInt(KeyPost, 1) == 1;
        PixelLevel = Mathf.Clamp(PlayerPrefs.GetInt(KeyPixel, DefaultPixelLevel), 0, PixelLevelNames.Length - 1);
    }

    public static void SetPostEnabled(bool value)
    {
        PostEnabled = value;
        PlayerPrefs.SetInt(KeyPost, value ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void SetPixelLevel(int level)
    {
        PixelLevel = Mathf.Clamp(level, 0, PixelLevelNames.Length - 1);
        PlayerPrefs.SetInt(KeyPixel, PixelLevel);
        PlayerPrefs.Save();
    }

    /// Собирает настройки фильтра.
    ///
    /// quality01 — положение пресета качества от 0 (Very Low) до 1 (Ultra).
    /// Оно меняет только размер клетки: на слабом железе крупный «пиксель»
    /// скрывает мыло текстур и дёшев по выборкам. Уровень пикселизации (1–9)
    /// умножает эту базовую клетку: 5 — как было, выше — мельче и чище.
    public static PostSettings Build(float quality01)
    {
        var q = Mathf.Clamp01(quality01);

        // Клетка фильтра — в пикселях ЭКРАНА, поэтому одинаковый размер
        // клетки даёт одинаковый вид на любом устройстве с той же высотой
        // кадра. Раньше на телефоне стояла клетка 1 px, и фильтр вырождался:
        // шейдер с ps=1 просто берёт центр пикселя, то есть обычную картинку
        // без пикселизации — на Android эффект «как в PS2» не появлялся.
        var baseCell = Mathf.Lerp(2f, 3f, q);

        return new PostSettings
        {
            Strength = PostEnabled ? 1f : 0f,
            // Уровней много, поэтому квантование почти незаметно, а слабый
            // дитеринг только разбивает полосы. Сильный давал ровную точечную
            // сетку на каждой поверхности — кадр выглядел однотипным.
            PixelSize = Mathf.Max(1f, baseCell * PixelLevelScales[PixelLevel]),
            // Уровней цвета с запасом: при 48 плавный спад фонарика на стене
            // резался на видимые концентрические кольца (бандинг), а слабый
            // дизеринг 0.12 их не разбивал. 96 уровней + дизеринг 0.7 дают
            // зернистый, но непрерывный градиент; PS2-вид держат пикселизация
            // и виньетка, а не грубая палитра.
            ColorLevels = IsMobile ? 64f : 96f,
            DitherStrength = 0.7f,
            Vignette = 0.42f,
        };
    }
}