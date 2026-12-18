using System;
using UnityEngine;

/// Состояние заражения игрока.
/// Компонент независим от HP: заражение — сюжетная шкала, а не обычный урон.
public class InfectionSystem : MonoBehaviour
{
    public static InfectionSystem I { get; private set; }

    [Range(0f, 100f)] public float Amount;
    public float MaxAmount = 100f;
    public float LiquidRate = 8f;
    public float PassiveRate;
    public float HumanThreshold = 25f;
    public float DistortionThreshold = 50f;
    public float GulThreshold = 100f;

    public bool InLiquid { get; private set; }
    public bool IsGul { get { return Amount >= GulThreshold; } }
    public event Action<float> Changed;

    private void Awake()
    {
        if (I != null && I != this)
        {
            Destroy(gameObject);
            return;
        }
        I = this;
    }

    private void OnDestroy()
    {
        if (I == this) I = null;
    }

    private void Update()
    {
        var rate = InLiquid ? LiquidRate : PassiveRate;
        if (rate > 0f) Add(rate * Time.deltaTime);
    }

    public void SetLiquid(bool value)
    {
        InLiquid = value;
    }

    public void Add(float value)
    {
        if (value <= 0f || IsGul) return;
        var next = Mathf.Clamp(Amount + value, 0f, MaxAmount);
        if (Mathf.Approximately(next, Amount)) return;
        Amount = next;
        if (Changed != null) Changed(Amount);
    }

    public void SetAmount(float value)
    {
        Amount = Mathf.Clamp(value, 0f, MaxAmount);
        if (Changed != null) Changed(Amount);
    }
}
