using UnityEngine;

/// Лужа заражающей жидкости.
/// Создание визуала не обязательно: компонент можно повесить на любой Collider.
public class LiquidZone : MonoBehaviour
{
    public float InfectionPerSecond = 8f;
    public bool AffectOnlyPlayer = true;
    public Color LiquidColor = new Color(0.03f, 0.07f, 0.06f, 0.9f);

    private InfectionSystem _infection;
    private Renderer _renderer;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        if (_renderer != null)
        {
            var shader = Shader.Find("Backrooms/PS2Liquid");
            if (shader == null) shader = Shader.Find("Standard");
            var material = new Material(shader);
            material.color = LiquidColor;
            if (material.HasProperty("_Specular")) material.SetFloat("_Specular", 0.35f);
            material.SetFloat("_Glossiness", 0.85f);
            material.SetFloat("_Metallic", 0.15f);
            _renderer.sharedMaterial = material;
        }

        var trigger = GetComponent<Collider>();
        if (trigger != null) trigger.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        TrySet(other, true);
    }

    private void OnTriggerStay(Collider other)
    {
        if (_infection != null) _infection.Add(InfectionPerSecond * Time.deltaTime);
    }

    private void OnTriggerExit(Collider other)
    {
        if (_infection == null) return;
        _infection.SetLiquid(false);
        _infection = null;
    }

    private void TrySet(Collider other, bool active)
    {
        var infection = other.GetComponentInParent<InfectionSystem>();
        if (infection == null) return;
        if (AffectOnlyPlayer && infection.gameObject.name != "Player") return;
        _infection = infection;
        infection.LiquidRate = InfectionPerSecond;
        infection.SetLiquid(active);
    }

    /// Создаёт плоскую лужу из стандартного примитива.
    public static LiquidZone Create(Transform parent, Vector3 position, Vector3 size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "LiquidZone";
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.localScale = size;
        var collider = go.GetComponent<BoxCollider>();
        collider.isTrigger = true;
        return go.AddComponent<LiquidZone>();
    }
}
