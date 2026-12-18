using UnityEngine;

/// Блок-препятствие: при касании наносит игроку урон и отталкивает его.
/// Ставится в коридоре третьей комнаты — единственный «шип» на пути.
public class HazardBlock : MonoBehaviour
{
    [Header("Урон")]
    public float Damage = 20f;

    /// Скорость толчка при попадании, м/с.
    public float Knockback = 4f;

    [Header("Вид")]
    public Color Tint = new Color(0.62f, 0.10f, 0.10f, 1f);

    /// Отмечает ли куб «шипами» — включает красную окантовку.
    public bool Spiked = true;

    private float _nextHitAt;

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

    /// Создаёт куб-препятствие с уроном внутри комнаты. Шипы — тёмно-красный
    /// куб, который ощутимо отличается от обычных переносимых блоков.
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
    private void OnTriggerEnter(Collider other) { Hit(other); }

    private void Hit(Collider other)
    {
        if (other == null) return;

        // Ищем игрока: у него CharacterController, а не Rigidbody.
        var cc = other.GetComponent<CharacterController>();
        if (cc == null) cc = other.GetComponentInParent<CharacterController>();
        if (cc == null) return;

        var health = cc.GetComponent<PlayerHealth>();
        if (health == null) return;

        if (!health.Damage(Damage)) return;         // урон на кулдауне — не дублируем
        if (Sfx.I != null) Sfx.I.Hurt(Damage);

        // Толчок — чтобы игрока отбрасывало, а нельзя было «встать» в блок.
        var push = cc.transform.position - transform.position;
        push.y = 0f;
        if (push.sqrMagnitude < 0.0001f) push = transform.forward;
        push.Normalize();
        cc.Move(push * (Knockback * Time.deltaTime));
    }
}
