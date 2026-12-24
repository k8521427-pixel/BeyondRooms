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
    private MobileInput _mi;
    public static bool IsOn = true;
    private float _base;
    private float _cur;
    private float _baseRange;
    private float _curRange;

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
        _baseRange = _l.range;
        _curRange = _baseRange;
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
        if (_mi == null) _mi = FindFirstObjectByType<MobileInput>();
        if (_mi != null && _mi.Active && _mi.FlashlightToggle) IsOn = !IsOn;
        if (Input.GetKeyDown(KeyCode.F)) IsOn = !IsOn;
        _l.enabled = IsOn;
        if (!IsOn) return;

        // Пять лучей по конусу: центр и края. Ближайшая стена режет дальность
        // света, поэтому фонарик не заливает комнату за перегородкой, даже
        // если карта теней там не справляется (тонкие стены, bias).
        var dist = NearDistance;
        var wall = _baseRange;
        for (var i = 0; i < 5; i++)
        {
            var dir = transform.forward;
            if (i == 1) dir = Quaternion.AngleAxis(28f, transform.right) * dir;
            else if (i == 2) dir = Quaternion.AngleAxis(-28f, transform.right) * dir;
            else if (i == 3) dir = Quaternion.AngleAxis(28f, transform.up) * dir;
            else if (i == 4) dir = Quaternion.AngleAxis(-28f, transform.up) * dir;
            RaycastHit hit;
            if (!Physics.Raycast(transform.position, dir, out hit,
                    _baseRange, WallMask, QueryTriggerInteraction.Ignore))
                continue;
            if (i == 0) dist = Mathf.Min(NearDistance, Mathf.Max(0.05f, hit.distance));
            // Краевые лучи учитываем мягче: стена сбоку не должна гасить
            // дальность луча, который смотрит в открытое пространство.
            var d = i == 0 ? hit.distance : hit.distance * 1.6f;
            if (d < wall) wall = d;
        }

        var t = Mathf.Clamp01(dist / NearDistance);
        var target = _base * Mathf.Lerp(NearScale, 1f, t);

        // Сглаживание, чтобы при приближении к стене свет не дёргался.
        var k = 1f - Mathf.Exp(-8f * Time.deltaTime);
        _cur = Mathf.Lerp(_cur, target, k);
        _l.intensity = _cur;

        var targetRange = Mathf.Clamp(wall + 1.2f, 3.5f, _baseRange);
        _curRange = Mathf.Lerp(_curRange, targetRange, k);
        _l.range = _curRange;
    }
}
