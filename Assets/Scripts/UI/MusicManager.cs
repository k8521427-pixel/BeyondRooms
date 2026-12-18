using UnityEngine;

/// Фоновая музыка. Живёт между сценами (меню → игра) через DontDestroyOnLoad,
/// поэтому трек не обрывается при переходах. Громкость и mute сохраняются в
/// PlayerPrefs отдельно от графики (ключи с префиксом mus_).
public class MusicManager : MonoBehaviour
{
    public static MusicManager I;

    private const string KeyVolume = "mus_volume";
    private const string KeyMute = "mus_mute";

    public float Volume { get; private set; }
    public bool Muted { get; private set; }

    private AudioSource _src;

    /// Гарантирует, что менеджер музыки существует. Можно звать из любой сцены —
    /// повторные вызовы просто вернут уже созданный объект.
    public static MusicManager Ensure()
    {
        if (I != null) return I;
        var go = new GameObject("MusicManager");
        return go.AddComponent<MusicManager>();
    }

    private void Awake()
    {
        if (I != null && I != this) { Destroy(gameObject); return; }
        I = this;
        DontDestroyOnLoad(gameObject);

        // Камеры создаются кодом и без AudioListener, поэтому звука не было бы
        // вообще. Держим один слушатель на постоянном объекте — он покрывает
        // и меню, и уровень.
        if (Object.FindFirstObjectByType<AudioListener>() == null)
            gameObject.AddComponent<AudioListener>();

        _src = gameObject.AddComponent<AudioSource>();
        _src.clip = Resources.Load<AudioClip>("Music/backrooms_theme");
        _src.loop = true;
        _src.playOnAwake = false;
        _src.spatialBlend = 0f;      // 2D-звук: фон, не зависящий от позиции
        _src.volume = 0f;

        Load();
        if (_src.clip != null) _src.Play();
        else Debug.LogWarning("MusicManager: нет Resources/Music/backrooms_theme");
    }

    private void Apply()
    {
        if (_src != null) _src.volume = Muted ? 0f : Volume;
    }

    public void SetVolume(float v)
    {
        Volume = Mathf.Clamp01(v);
        Apply();
        Save();
    }

    public void SetMuted(bool m)
    {
        Muted = m;
        Apply();
        Save();
    }

    public void Save()
    {
        PlayerPrefs.SetFloat(KeyVolume, Volume);
        PlayerPrefs.SetInt(KeyMute, Muted ? 1 : 0);
        PlayerPrefs.Save();
    }

    public void Load()
    {
        Volume = PlayerPrefs.GetFloat(KeyVolume, 0.6f);
        Muted = PlayerPrefs.GetInt(KeyMute, 0) == 1;
        Apply();
    }
}
