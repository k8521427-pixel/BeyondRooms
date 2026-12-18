using UnityEngine;

/// Звуковые эффекты игры. Клипы генерируются кодом — во-первых, не нужны
/// внешние ассеты, во-вторых, их нельзя забыть импортировать при сборке.
///
/// Это отдельный источник, не связанный с музыкой: громкость музыки и
/// громкость эффектов регулируются независимо.
public class Sfx : MonoBehaviour
{
    public static Sfx I;

    private const string KeyVolume = "sfx_volume";

    /// Громкость эффектов 0..1.
    public float Volume { get; private set; } = 0.7f;

    private AudioSource _src;

    /// Отдельный источник только для шагов: его можно оборвать мгновенно, когда
    /// игрок остановился, не задев остальные звуки.
    private AudioSource _stepSrc;

    private AudioClip _pickup, _place, _hurt, _deny, _win, _throw, _stepFallback, _jump;

    /// Шаги по разным поверхностям: ковёр в бэкрумсе глухой, бетон в обычной
    /// комнате звонкий. Игрок выбирает случайный из нескольких, чтобы шаги не
    /// звучали как метроном.
    private AudioClip[] _stepCarpet;
    private AudioClip[] _stepConcrete;

    /// Текущая поверхность под ногами: true — ковёр (бэкрумс).
    public bool OnCarpet;

    public static Sfx Ensure()
    {
        if (I != null) return I;
        var go = new GameObject("Sfx");
        return go.AddComponent<Sfx>();
    }

    /// Берёт файлы из Resources/Sfx. Если конкретного файла нет — возвращает
    /// null, и тогда используется процедурная замена, чтобы звук был всегда.
    private static AudioClip[] LoadAll(string[] names)
    {
        var list = new System.Collections.Generic.List<AudioClip>();
        for (var i = 0; i < names.Length; i++)
        {
            var c = Resources.Load<AudioClip>("Sfx/" + names[i]);
            if (c != null) list.Add(c);
        }
        return list.Count > 0 ? list.ToArray() : null;
    }

    private static AudioClip One(string name)
    {
        return Resources.Load<AudioClip>("Sfx/" + name);
    }

    private void Awake()
    {
        if (I != null && I != this) { Destroy(gameObject); return; }
        I = this;
        DontDestroyOnLoad(gameObject);

        _src = gameObject.AddComponent<AudioSource>();
_src.playOnAwake = false;
        _src.spatialBlend = 0f;      // 2D: эффекты слышны одинаково со всех сторон

        // --- Реальные звуки (CC0, Kenney.nl) ---
        // Берём файлы, если они есть; любой пропавший откатывается на
        // процедурный вариант ниже, так что сломанный ассет не останется без
        // звука.
        _pickup = One("select_002");
        _place = One("impactWood_medium_000");
        _hurt = One("impactWood_heavy_000");
        _deny = One("error_002");
        _win = One("confirmation_002");

        // Прыжок: пользователь принёс свою запись прыжков по бетону
        // (732580__lewisemmott5__jumps-concrete.wav), обрезанную до одного прыжка.
        _jump = One("jump_concrete");
        // Шаги: пользователь принёс СВОИ звуки шагов (steps-5.mp3), старые
        // наборы Kenney (footstep_carpet_*/footstep_concrete_*) удалены.
        // Различие «ковёр / бетон» теперь только в небольшой подстройке тона,
        // поэтому набор один и тот же.
        _stepCarpet = LoadAll(new[] { "steps-5" });
        _stepConcrete = LoadAll(new[] { "steps-5" });

        // Швыряние — короткий глухой удар, пока бросают в воздух.
        _throw = One("impactSoft_heavy_000");

        // --- Процедурные запасные варианты ---
        // Время (с) -> амплитуда (-1..1). Короткие огибающие, чтобы звуки не
        // сливались при частых действиях.
        if (_pickup == null)
            _pickup = Make("sfx_pickup", 0.16f, t =>
            {
                var f = 420f + 900f * t;                       // уходящий вверх тон
                return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-16f * t);
            });

        if (_place == null)
            _place = Make("sfx_place", 0.22f, t =>
            {
                var tone = Mathf.Sin(2f * Mathf.PI * 120f * t) * 0.7f;
                var thud = Noise(t) * 0.5f;
                return (tone + thud) * Mathf.Exp(-11f * t);
            });

        if (_hurt == null)
            _hurt = Make("sfx_hurt", 0.34f, t =>
            {
                var tone = Mathf.Sin(2f * Mathf.PI * (95f - 40f * t) * t) * 0.8f;
                var grit = Noise(t) * 0.35f * Mathf.Exp(-24f * t);
                return (tone + grit) * Mathf.Exp(-6f * t);
            });

        if (_deny == null)
            _deny = Make("sfx_deny", 0.12f, t =>
                Mathf.Sin(2f * Mathf.PI * 160f * t) * Mathf.Exp(-18f * t));

        if (_win == null)
            _win = Make("sfx_win", 0.7f, t =>
            {
                // Три ступеньки вверх — простой «победный» мотив.
                var step = Mathf.Floor(t / 0.12f);
                var f = 392f * Mathf.Pow(1.26f, Mathf.Min(step, 3f));
                var local = t - Mathf.Min(step, 3f) * 0.12f;
                return Mathf.Sin(2f * Mathf.PI * f * local) * Mathf.Exp(-4f * local) * 0.7f;
            });

        // Запасной шаг на случай, если файлы ш��гов не подгрузились.
        _stepFallback = Make("sfx_step", 0.09f, t =>
            (Noise(t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 85f * t) * 0.25f) * Mathf.Exp(-45f * t));

        Load();
    }

    /// Детерминированный «шум» без Random: быстрый хеш по номеру сэмпла.
    private static float Noise(float t)
    {
        var x = Mathf.Sin(t * 12345.6789f) * 43758.5453f;
        return (x - Mathf.Floor(x)) * 2f - 1f;
    }

    private static AudioClip Make(string name, float seconds, System.Func<float, float> gen)
    {
        const int rate = 44100;
        var n = Mathf.Max(1, Mathf.RoundToInt(seconds * rate));
        var data = new float[n];
        for (var i = 0; i < n; i++) data[i] = Mathf.Clamp(gen(i / (float)rate), -1f, 1f);

        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Play(AudioClip c, float volume, float pitch)
    {
        if (_src == null || c == null) return;
        _src.pitch = pitch;
        _src.PlayOneShot(c, Mathf.Clamp01(volume * Volume));
    }

    /// Оборвать текущий шаг: игрок остановился — звук должен смолкнуть сразу,
    /// а не доиграть до конца.
    public void StopStep()
    {
        if (_stepSrc != null) _stepSrc.Stop();
    }

    private void PlayStep(AudioClip c, float volume, float pitch)
    {
        if (c == null) return;

        // Отдельный источник нужен, чтобы StopStep() не глушил остальные звуки.
        if (_stepSrc == null)
        {
            _stepSrc = gameObject.AddComponent<AudioSource>();
            _stepSrc.playOnAwake = false;
            _stepSrc.spatialBlend = 0f;
        }
        _stepSrc.pitch = pitch;
        _stepSrc.Stop();
        _stepSrc.clip = c;
        _stepSrc.volume = Mathf.Clamp01(volume * Volume);
        _stepSrc.Play();
    }

    // --- События игры ------------------------------------------------------

    public void Pickup() { Play(_pickup, 0.9f, Random.Range(0.95f, 1.08f)); }
    public void Place() { Play(_place, 0.9f, Random.Range(0.92f, 1.05f)); }
    /// Прыжок. Звук пользовательский; если файл не загрузился — тишина.
    /// Удар при приземлении. scale 0..1 — насколько сильно упали: чем выше
    /// падение, тем громче удар и ниже его тон (больше веса).
    /// Шкала нелинейная (квадрат): маленький прыжок должен быть еле слышным
    /// щелчком, громкий удар — только при реальном падении с высоты.
    public void Jump(float scale)
    {
        if (_jump == null) return;
        scale = Mathf.Clamp01(scale);
        var s = scale * scale;
        var vol = Mathf.Lerp(0.06f, 0.9f, s);
        var pitch = Mathf.Lerp(1.10f, 0.86f, s);
        Play(_jump, vol, pitch);
    }

    public void Jump()
    {
        Jump(0.5f);
    }

    public void Throw() { Play(_throw != null ? _throw : _place, 0.7f, Random.Range(1.05f, 1.15f)); }
    public void Hurt(float amount) { Play(_hurt, Mathf.Clamp01(amount / 25f + 0.4f), Random.Range(0.95f, 1.05f)); }
    public void Deny() { Play(_deny, 0.5f, 1f); }
    public void Win() { Play(_win, 0.9f, 1f); }

    /// Шаг: берём случайный из набора под текущую поверхность, чтобы шаги не
    /// повторялись как метроном.
    public void Step()
    {
        var set = OnCarpet ? _stepCarpet : _stepConcrete;
        if (set == null || set.Length == 0)
        {
            PlayStep(_stepFallback, 0.5f, Random.Range(0.9f, 1.12f));
            return;
        }

        // Разброс тона по поверхности: на бетоне шаг звонче и выше, на ковре
        // глуше. Случайный разброс внутри диапазона убирает «метроном».
        var pitch = OnCarpet ? Random.Range(0.9f, 1.02f) : Random.Range(1.02f, 1.16f);
        PlayStep(set[Random.Range(0, set.Length)], 0.5f, pitch);
    }

    public void SetVolume(float v)
    {
        Volume = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat(KeyVolume, Volume);
        PlayerPrefs.Save();
    }

    private void Load()
    {
        Volume = PlayerPrefs.GetFloat(KeyVolume, 0.7f);
    }
}
