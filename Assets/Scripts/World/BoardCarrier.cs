using UnityEngine;

/// Держит конструкцию из досок перед камерой, как тумбу.
/// Корень конструкции остаётся кинематическим, поэтому доски не проверяют
/// опору и не разваливаются, пока их несут.
public class BoardCarrier : MonoBehaviour
{
    public static BoardCarrier I { get; private set; }

    public bool Carried { get; private set; }

    /// Куда относительно камеры вешается конструкция.
    private static readonly Vector3 HoldOffset = new Vector3(0f, -0.35f, 2.3f);

    private const float FollowRate = 9f;

    private Transform _cam;
    private Rigidbody _rb;
    private CharacterController _playerCc;
    private readonly System.Collections.Generic.List<Collider> _playerIgnored =
        new System.Collections.Generic.List<Collider>();

    public void Init(Transform cam)
    {
        _cam = cam;
        _rb = GetComponent<Rigidbody>();
        if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
        _rb.isKinematic = true;
        _rb.useGravity = false;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        Carried = true;
        I = this;

        // Игрок держит постройку прямо перед собой, поэтому её доски не должны
        // толкать или блокировать его капсулу. Со стенами и мебелью они при
        // этом сталкиваются как обычно — иначе конструкция пролезет сквозь стену.
        _playerCc = cam != null ? cam.GetComponentInParent<CharacterController>() : null;
        IgnoreForPlayer(GetComponentsInChildren<Collider>(true));

        // Как и тумба в руках: коллайдеры несомой конструкции — триггеры,
        // иначе на неё можно встать и «лететь» за камерой (CharacterController
        // не слушает IgnoreCollision, а луч проверки земли видит доски).
        SetCarriedTrigger(true);
        Cabinet.NotePickup();
    }

    /// Отключить столкновения указанных коллайдеров с игроком.
    /// Вызывается и для досок, присоединённых к несомой конструкции позже.
    public void IgnoreForPlayer(Collider[] cols)
    {
        if (_playerCc == null || cols == null) return;
        for (var i = 0; i < cols.Length; i++)
        {
            if (cols[i] == null || _playerIgnored.Contains(cols[i])) continue;
            Physics.IgnoreCollision(cols[i], _playerCc, true);
            _playerIgnored.Add(cols[i]);
        }
    }

    private void RestorePlayerCollision()
    {
        if (_playerCc == null) return;
        for (var i = 0; i < _playerIgnored.Count; i++)
            if (_playerIgnored[i] != null) Physics.IgnoreCollision(_playerIgnored[i], _playerCc, false);
        _playerIgnored.Clear();
    }

    private void LateUpdate()
    {
        if (!Carried || _cam == null || _rb == null) return;

        var target = _cam.position
                     + _cam.forward * HoldOffset.z
                     + _cam.up * HoldOffset.y;
        var k = 1f - Mathf.Exp(-FollowRate * Time.deltaTime);
        _rb.MovePosition(Vector3.Lerp(_rb.position, target, k));

        var targetRot = Quaternion.Euler(0f, _cam.eulerAngles.y, 0f);
        _rb.MoveRotation(Quaternion.Slerp(_rb.rotation, targetRot, k));
    }

    /// Опустить конструкцию. velocity — начальная скорость (0 — просто отпустить).
    public void Drop(Vector3 velocity)
    {
        if (!Carried) return;
        Carried = false;
        if (I == this) I = null;

        var boards = GetComponentsInChildren<Board>(true);
        for (var i = 0; i < boards.Length; i++)
            if (boards[i] != null) boards[i].OnStructureReleased();

        SetCarriedTrigger(false);
        RestorePlayerCollision();
        // Задержка перед следующим взятием, как у тумб.
        Cabinet.NotePickup();

        if (_rb != null)
        {
            _rb.isKinematic = false;
            _rb.useGravity = true;
            _rb.mass = 7f * Mathf.Max(1, boards.Length);
            _rb.linearVelocity = velocity;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        Destroy(this);
    }

    private void SetCarriedTrigger(bool on)
    {
        var cols = GetComponentsInChildren<Collider>(true);
        for (var i = 0; i < cols.Length; i++)
            if (cols[i] != null) cols[i].isTrigger = on;
    }

    private void OnDestroy()
    {
        RestorePlayerCollision();
        if (I == this) I = null;
    }
}
