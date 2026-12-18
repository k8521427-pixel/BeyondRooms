using UnityEngine;

/// Страховка от потери объекта: если переносимый предмет (тумба-блок и её
/// копии и т. п.) провалился сквозь пол, улетел за пределы комнаты или вниз,
/// возвращаем его в центр комнаты. Иначе после неудачного броска предмет
/// пропадает навсегда и уровень становится непроходимым.
///
/// Границы комнаты берём по плите пола (дочерний объект «Floor»): половина её
/// габарита — это и есть допустимые пределы. Порог по высоте — общий.
public class FallGuard : MonoBehaviour
{
    /// Ниже этой высоты объект считается провалившимся.
    public float MinY = -4f;

    /// Отступ от стен, на который «прощаем» вылет (м).
    public float Slack = 4f;

    /// Высота центра, на которую возвращаем (чтобы низ оказался чуть над полом).
    public float ResetHeight = 0.6f;

    private Rigidbody _rb;
    private Cabinet _cabinet;
    private float _halfX = 60f;
    private float _halfZ = 60f;
    private Vector3 _center = Vector3.zero;
    private bool _ready;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _cabinet = GetComponent<Cabinet>();
        ComputeBounds();
    }

    /// Границы комнаты — по плите пола активной комнаты. Комнаты стоят в
    /// начале координат, поэтому центр — это локальный ноль.
    private void ComputeBounds()
    {
        _ready = false;
        _center = Vector3.zero;

        var t = transform.parent;
        Transform floor = null;
        for (var i = 0; i < 4 && t != null; i++)
        {
            floor = t.Find("Floor");
            if (floor != null) break;
            t = t.parent;
        }

        if (floor != null)
        {
            _halfX = Mathf.Max(4f, floor.localScale.x * 0.5f);
            _halfZ = Mathf.Max(4f, floor.localScale.z * 0.5f);
        }
        _ready = true;
    }

    private void FixedUpdate()
    {
        if (!_ready) return;
        // В руках объект ведёт игрок — не трогаем.
        if (_cabinet != null && _cabinet.Carried) return;

        var p = transform.position;
        var outX = p.x < -_halfX - Slack || p.x > _halfX + Slack;
        var outZ = p.z < -_halfZ - Slack || p.z > _halfZ + Slack;
        if (p.y >= MinY && !outX && !outZ) return;

        ResetToCenter();
    }

    /// Возвращает объект в центр комнаты на заданной высоте.
    public void ResetToCenter()
    {
        var target = _center + Vector3.up * ResetHeight;

        if (_rb != null)
        {
            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = target;
            _rb.rotation = Quaternion.identity;
        }
        transform.SetPositionAndRotation(target, Quaternion.identity);
    }
}
