using UnityEngine;

/// Здоровье игрока. Урон приходит из HazardBlock'ов (блоки-препятствия).
/// Событие Changed нужно HUD, чтобы нарисовать полоску здоровья.
public class PlayerHealth : MonoBehaviour
{
    [Header("Здоровье")]
    public float MaxHp = 100f;

    /// Пауза между уронами, чтобы при постоянном касании блока HP
    /// не обнулялись за долю секунды.
    public float HurtCooldown = 0.8f;

    /// Короткая неуязвимость после смерти, чтобы не попасть в бесконечный
    /// цикл «умер — возродился — снова умер».
    public float RespawnDelay = 1.2f;

    /// Текущее здоровье.
    public float Hp { get; private set; }

    /// Не жив ли игрок (нужно HUD, чтобы показать «ВЫ ПОГИБЛИ»).
    public bool Dead { get; private set; }

    /// (hp, maxHp) — для HUD.
    public System.Action<float, float> Changed;

    /// Вызывается при смерти — на него вешается GameBootstrap (возрождение).
    public System.Action OnDied;

    private float _nextHurtAt;

    private void Awake()
    {
        Hp = MaxHp;
    }

    /// Нанести урон. Возвращает true, если урон реально прошёл: во время
    /// кулдауна или после смерти вызов игнорируется, и звук проигрывать не надо.
    public bool Damage(float amount)
    {
        if (Dead || amount <= 0f) return false;
        if (Time.time < _nextHurtAt) return false;

        _nextHurtAt = Time.time + HurtCooldown;
        Hp = Mathf.Max(0f, Hp - amount);
        Raise();

        if (Hp <= 0f) Die();
        return true;
    }

    /// Восстановить здоровье (например, при переходе на новую комнату).
    public void Heal(float amount)
    {
        if (Dead) return;
        if (Hp >= MaxHp) return;

        Hp = Mathf.Min(MaxHp, Hp + amount);
        Raise();
    }

    /// Полное восстановление и снятие смерти. Вызывается при возрождении.
    public void Revive()
    {
        Dead = false;
        Hp = MaxHp;
        _nextHurtAt = Time.time + RespawnDelay;
        Raise();
    }

    private void Die()
    {
        Dead = true;
        _nextHurtAt = float.MaxValue;     // до Revive() урон не проходит
        Raise();
        if (OnDied != null) OnDied();
    }

    private void Raise()
    {
        if (Changed != null) Changed(Hp, MaxHp);
    }
}
