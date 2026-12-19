using UnityEngine;

/// Блок-препятствие: при касании отталкивает игрока, но не наносит урона
/// (здоровья в игре больше нет). Ставится в коридоре третьей комнаты —
/// единственный «шип» на пути: пройти сквозь него нельзя, а при попытке
/// протиснуться блок отбрасывает игрока назад.
public class HazardBlock : MonoBehaviour
{
    [Header("Отталкивание")]
    /// Начальная скорость толчка при касании, м/с.
    public float Knockback = 4f;

    /// Сколько секунд толчок затухает от Knockback до нуля. Раньше толчок
    /// был разовым cc.Move на один кадр (Knockback * Time.deltaTime, т. е.
    /// около 6 см) и почти не ощущался. Теперь скорость гасится линейно за
    /// PushDuration, поэтому суммарный отброс — примерно
    /// Knockback * PushDuration / 2 (при значениях по умолчанию ~0.56 м).
    public float PushDuration = 0.28f;

    /// Пауза между толчками: пока игрок прижат к блоку (например, стеной
    /// сзади), OnCollisionStay/OnTriggerStay не должны толкать его каждый
    /// кадр, поэтому кулдаун толчка живёт прямо здесь.
    public float PushCooldown = 0.8f;

    [Header("Вид")]
    public Color Tint = new Color(0.62f, 0.10f, 0.10f, 1f);

    /// Отмечает ли куб «шипами» — включает красную окантовку.
    public bool Spiked = true;

    private float _nextHitAt;

    // Текущий толчок: кого толкаем, с какой скоростью и как быстро гасим.
    // Механизма внешнего импульса у PlayerController нет, поэтому толчок
    // ведёт сам блок: каждый кадр двигает CharacterController игрока через
    // cc.Move (коллизии при этом учитываются, сквозь стены не протолкнёт).
    private CharacterController _pushTarget;
    private Vector3 _pushVelocity;
    private float _pushDecel;

    private void Awake()
    {
        var r = GetComponent<Renderer>();
        if (r != null && r.material != null)
        {
            r.material.color = Tint;
            if (r.material.HasProperty("_EmissionColor"))
            {
                r.material.EnableKeyword("_EMISSION");
                r.material.SetColor("_EmissionColor", new Color(0.35f, 0.02f, 0.02f));
            }
        }
    }

    /// Создаёт куб-препятствие с отталкиванием внутри комнаты. Шипы —
    /// тёмно-красный куб, который ощутимо отличается от обычных
    /// переносимых блоков.
    public static HazardBlock Create(Transform parent, Vector3 center, Vector3 size)
    {
        var go = Greybox.Box(parent, "Hazard", center, size, new Color(0.52f, 0.07f, 0.07f, 1f));
        Greybox.ApplyBoxUV(go, 1f);

        // Тёмная окантовка снизу: куб читается как «шип», а не как ящик.
        var trim = Greybox.Box(go.transform, "Spikes",
            center + new Vector3(0f, -size.y * 0.5f - 0.03f, 0f),
            new Vector3(size.x * 0.86f, 0.06f, size.z * 0.86f),
            new Color(0.16f, 0.05f, 0.05f, 1f));

        // Отдельный коллайдер не нужен: он лежит внутри основного куба.
        var trimCol = trim.GetComponent<Collider>();
        if (trimCol != null) Destroy(trimCol);

        return go.AddComponent<HazardBlock>();
    }

    private void OnCollisionEnter(Collision c) { Hit(c.collider); }
    private void OnCollisionStay(Collision c) { Hit(c.collider); }
    private void OnTriggerEnter(Collider other) { Hit(other); }
    private void OnTriggerStay(Collider other) { Hit(other); }

    private void Hit(Collider other)
    {
        if (other == null) return;
        if (Time.time < _nextHitAt) return;         // толчок на кулдауне

        // Ищем игрока: у него CharacterController, а не Rigidbody, и на том
        // же объекте висит PlayerController — иначе блок толкал бы любого
        // персонажа с CharacterController.
        var cc = other.GetComponent<CharacterController>();
        if (cc == null) cc = other.GetComponentInParent<CharacterController>();
        if (cc == null) return;
        if (cc.GetComponent<PlayerController>() == null) return;
        if (!cc.enabled) return;                    // флай-мод: коллизии нет

        _nextHitAt = Time.time + PushCooldown;

        // Толчок — чтобы игрока отбрасывало, а нельзя было «встать» в блок.
        var push = cc.transform.position - transform.position;
        push.y = 0f;
        if (push.sqrMagnitude < 0.0001f)
        {
            push = transform.forward;
            push.y = 0f;
        }
        if (push.sqrMagnitude < 0.0001f) push = Vector3.forward;
        push.Normalize();

        _pushTarget = cc;
        _pushVelocity = push * Knockback;
        _pushDecel = Knockback / Mathf.Max(PushDuration, 0.01f);
    }

    private void Update()
    {
        if (_pushTarget == null) return;

        // Игрок включил флай-мод или объект выключили — толчок прекращаем,
        // а не двигаем отключённый CharacterController.
        if (!_pushTarget.enabled)
        {
            _pushTarget = null;
            _pushVelocity = Vector3.zero;
            return;
        }

        var dt = Time.deltaTime;
        if (dt <= 0f) return;                       // пауза (timeScale = 0)

        _pushTarget.Move(_pushVelocity * dt);
        _pushVelocity = Vector3.MoveTowards(_pushVelocity, Vector3.zero, _pushDecel * dt);
        if (_pushVelocity.sqrMagnitude < 0.0001f) _pushTarget = null;
    }
}
