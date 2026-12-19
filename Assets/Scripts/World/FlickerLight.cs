using UnityEngine;

/// Дешёвое «дыхание»/мерцание лампы на шуме Перлина. Никаких доп. источников
/// и постобработки — просто покачивает яркость уже существующего света.
/// Хорошо идёт на мобильных и добавляет хоррорной живости.
[RequireComponent(typeof(Light))]
public class FlickerLight : MonoBehaviour
{
    public float Amount = 0.25f;   // на сколько проседает яркость (0..1)
    public float Speed = 3.5f;     // скорость мерцания
    public float WarmShift = 0.12f; // на просадке свет уходит в тепло (0..1)

    private Light _l;
    private float _base;
    private Color _color;
    private float _seed;

    private void Awake()
    {
        _l = GetComponent<Light>();
        if (_l == null) { enabled = false; return; }
        _base = _l.intensity;
        _color = _l.color;
        _seed = Random.value * 100f;
    }

    /// <summary>
    /// Пересинхронизировать базовые яркость/цвет. Нужно после того, как свет
    /// перенастроили в рантайме (TuneRoomLights): иначе компонент вернёт
    /// значения, запомненные в Awake при создании комнаты.
    /// </summary>
    public void SyncBase(float intensity, Color color)
    {
        _base = intensity;
        _color = color;
        if (_l == null) _l = GetComponent<Light>();
        // Применяем всегда: при Amount > 0 следующий Update пересчитает
        // яркость от _base, а при выключении мерцания после SyncBase
        // свет не останется на просевшей яркости.
        if (_l != null)
        {
            _l.intensity = _base;
            _l.color = _color;
        }
    }

    private void Update()
    {
        if (_l == null) return;
        // Мерцание выключено — не трогаем свет вообще: иначе компонент
        // перезаписывает яркость и цвет, выставленные в TuneRoomLights.
        if (Amount <= 0.001f) return;
        // n в [0..1]; на просадке яркость падает до base*(1-Amount).
        var n = Mathf.PerlinNoise(_seed, Time.time * Speed);
        var dip = 1f - n;                       // 0 — ровно, 1 — максимальная просадка
        var amount = Mathf.Clamp01(Amount);
        var warm = Mathf.Clamp(WarmShift, 0f, 0.45f);
        _l.intensity = _base * (1f - amount * dip);
        // На просадке свет «уходит в тепло»: красного чуть больше, синего меньше.
        _l.color = _color * new Color(1f + warm * 0.5f * dip, 1f - warm * dip, 1f - warm * 2.2f * dip);
    }
}
