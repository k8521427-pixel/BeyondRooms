using UnityEngine;

/// Компенсация фонарика у близких поверхностей.
///
/// Без неё луч, направленный в стену вплотную, заливает поверхность белым:
/// затухание Unity на 1–2 м почти не работает, и вся стена в кадре светится.
/// Луч вперёд ищет ближайшую геометрию и плавно приглушает яркость, пока
/// игрок не отойдёт. Ядро луча остаётся заметным, но пересвета нет.
[RequireComponent(typeof(Light))]
public class Flashlight : MonoBehaviour
{
    /// Расстояние, на котором фонарик считается «у стены».
    public float NearDistance = 5.5f;

    /// Во сколько раз гасим свет вплотную к поверхности (0.12 = до 12%).
    public float NearScale = 0.12f;

    /// Слои, которые считаются «стеной» для приглушения. По умолчанию все;
    /// сюда стоит исключить слой несомых предметов, если он есть.
    public LayerMask WallMask = ~0;

    private Light _l;
    private float _base;
    private float _cur;

    private void Awake()
    {
        _l = GetComponent<Light>();
        if (_l == null) enabled = false;
    }

    private void Start()
    {
        if (_l == null) return;
        _base = _l.intensity;
        _cur = _base;
    }

    /// Пересинхронизировать базовую яркость после перенастройки света
    /// в рантайме, иначе Update вернёт значение из Start.
    public void SyncBase(float intensity)
    {
        _base = intensity;
    }

    private void Update()
    {
        if (_l == null) return;

        var dist = NearDistance;
        RaycastHit hit;
        if (Physics.Raycast(transform.position, transform.forward, out hit,
                NearDistance, WallMask, QueryTriggerInteraction.Ignore))
            dist = Mathf.Max(0.05f, hit.distance);

        var t = Mathf.Clamp01(dist / NearDistance);
        var target = _base * Mathf.Lerp(NearScale, 1f, t);

        // Сглаживание, чтобы при приближении к стене свет не дёргался.
        var k = 1f - Mathf.Exp(-8f * Time.deltaTime);
        _cur = Mathf.Lerp(_cur, target, k);
        _l.intensity = _cur;
    }
}
