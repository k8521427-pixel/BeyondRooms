using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// Доска, построенная молотком.
///
/// Поведение:
///  - доска держится в воздухе только пока под ней есть опора (пол, другая
///    доска, любой коллайдер). Пропала опора — падает вся конструкция целиком
///    (один Rigidbody на связанные доски), поэтому постройка не разваливается;
///  - конструкцию можно взять в руки, как тумбу, но только если она стоит:
///    падающую или катящуюся взять нельзя;
///  - новую доску можно присоединить к уже движущейся/несомой конструкции —
///    тогда она становится частью того же тела.
public class Board : MonoBehaviour
{
    public const int MaxHealth = 5;

    /// Скорость, ниже которой конструкция считается лежащей (м/с).
    private const float RestSpeed = 0.25f;
    private const float RestSpin = 0.6f;

    public int Health { get; private set; }

    /// Доска уже падает (стала физической).
    public bool Falling { get; private set; }

    /// Доска сейчас в руках игрока.
    public bool Carried { get; private set; }

    /// Корень конструкции (если доска сгруппирована), иначе null.
    public Transform GroupRoot { get { return _groupRoot; } }

    private Rigidbody _rb;
    private Collider _col;
    private Vector3 _baseScale;
    private Renderer _renderer;
    private bool _flash;

    private bool _grouped;
    private Transform _groupRoot;

    /// Все доски в мире. Проверка опоры идёт по «островам» (связанным доскам),
    /// а не по каждой доске отдельно: иначе доски поддерживают друг друга и
    /// большая постройка висит в воздухе.
    public static readonly List<Board> All = new List<Board>();

    private static float _nextIslandCheck;
    private static readonly HashSet<Board> _visited = new HashSet<Board>();
    private float _spawnedAt;

    private void Awake()
    {
        Health = MaxHealth;
        _baseScale = transform.localScale;

        _rb = GetComponent<Rigidbody>();
        if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
        _rb.mass = 7f;
        _rb.isKinematic = true;
        _rb.useGravity = false;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        _renderer = GetComponent<Renderer>();
        _col = GetComponent<Collider>();

        _spawnedAt = Time.time;
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDestroy()
    {
        All.Remove(this);
    }

    private void Update()
    {
        // Упавшая за пределы комнаты конструкция удаляется, чтобы не копить мусор.
        if (transform.position.y < -20f)
        {
            if (_groupRoot != null) Destroy(_groupRoot.gameObject);
            else Destroy(gameObject);
            return;
        }

        if (Falling || _grouped) return;

        if (Time.time >= _nextIslandCheck)
        {
            _nextIslandCheck = Time.time + 0.3f;
            CheckIslands();
        }
    }

    /// Раз в 0.2 с разбивает доски на связные «острова» и роняет те, у которых
    /// нет ни пола, ни стены, ни мебели — целиком, одним телом.
    private static void CheckIslands()
    {
        _visited.Clear();
        for (var i = 0; i < All.Count; i++)
        {
            var start = All[i];
            if (start == null || start.Falling || start._grouped) continue;
            if (Time.time < start._spawnedAt + 0.3f) continue;
            if (_visited.Contains(start)) continue;

            var island = start.CollectGroup();
            for (var k = 0; k < island.Count; k++) _visited.Add(island[k]);

            if (IslandSupported(island)) continue;

            var lowest = island[0];
            for (var k = 1; k < island.Count; k++)
                if (island[k].transform.position.y < lowest.transform.position.y)
                    lowest = island[k];
            lowest.FallGroup(island);
        }
    }

    // Буферы физики: OverlapBox возвращает новый массив на каждый вызов,
    // а проверка идёт регулярно и по всем доскам — это заметный мусор в GC.
    private static readonly Collider[] _probe = new Collider[32];

    /// Есть ли у конструкции хоть одна внешняя опора: пол, стена, мебель.
    /// Доски между собой опорой не считаются.
    private static bool IslandSupported(List<Board> island)
    {
        for (var i = 0; i < island.Count; i++)
        {
            var board = island[i];
            if (board == null) continue;
            var col = board._col != null ? board._col : board.GetComponent<Collider>();
            if (col == null) continue;

            var b = col.bounds;
            var n = Physics.OverlapBoxNonAlloc(b.center, b.extents + Vector3.one * BoardTouch,
                _probe, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (var h = 0; h < n; h++)
            {
                var other = _probe[h];
                if (other == null) continue;
                if (other.transform == board.transform) continue;
                if (other.transform.IsChildOf(board.transform)) continue;
                if (other.GetComponentInParent<Board>() != null) continue;
                if (other.GetComponentInParent<PlayerController>() != null) continue;
                return true;
            }
        }
        return false;
    }

    /// Собирает все доски, связанные с этой (стоят друг на друге / касаются).
    private List<Board> CollectGroup()
    {
        var result = new List<Board>(8);
        var queue = new Queue<Board>();
        result.Add(this);
        queue.Enqueue(this);

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            var col = cur._col != null ? cur._col : cur.GetComponent<Collider>();
            if (col == null) continue;

            var b = col.bounds;
            var n = Physics.OverlapBoxNonAlloc(b.center, b.extents + Vector3.one * BoardTouch,
                _probe, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < n; i++)
            {
                var other = _probe[i] != null ? _probe[i].GetComponentInParent<Board>() : null;
                if (other == null || other == cur || other.Falling) continue;
                if (result.Contains(other)) continue;
                result.Add(other);
                queue.Enqueue(other);
            }
        }
        return result;
    }
    /// Все доски конструкции: если она уже сгруппирована — дети её корня,
    /// иначе — связный «остров» вокруг этой доски.
    public static List<Board> GroupOf(Board board)
    {
        if (board == null) return new List<Board>();
        if (board._groupRoot != null)
        {
            var kids = board._groupRoot.GetComponentsInChildren<Board>(true);
            var list = new List<Board>(kids.Length);
            for (var i = 0; i < kids.Length; i++)
                if (kids[i] != null) list.Add(kids[i]);
            return list;
        }
        return board.CollectGroup();
    }

    /// Зазор, в котором доски считаются скреплёнными (м).
    private const float BoardTouch = 0.06f;

    private static Transform EnsureRoot(List<Board> group)
    {
        for (var i = 0; i < group.Count; i++)
            if (group[i] != null && group[i]._groupRoot != null) return group[i]._groupRoot;

        var center = Vector3.zero;
        for (var i = 0; i < group.Count; i++) center += group[i].transform.position;
        center /= Mathf.Max(1, group.Count);

        var root = new GameObject("BoardStructure");
        root.transform.SetParent(group[0].transform.parent, true);
        root.transform.SetPositionAndRotation(center, Quaternion.identity);
        root.transform.localScale = Vector3.one;
        return root.transform;
    }

    /// Включить доску в конструкцию: дальше её положение задаёт корень.
    private void JoinRoot(Transform root, bool falling, bool carried)
    {
        _grouped = true;
        _groupRoot = root;
        Falling = falling;
        Carried = carried;

        var rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.detectCollisions = false;
            Destroy(rb);
        }
        if (transform.parent != root) transform.SetParent(root, true);
    }

    /// Присоединить только что построенную доску к уже движущейся или несомой
    /// конструкции, если она касается её. Неподвижную постройку не трогаем.
    public void TryJoinNeighbourStructure()
    {
        var col = GetComponent<Collider>();
        if (col == null) return;

        var b = col.bounds;
        var n = Physics.OverlapBoxNonAlloc(b.center, b.extents + Vector3.one * BoardTouch,
            _probe, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);

        for (var i = 0; i < n; i++)
        {
            if (_probe[i] == null) continue;
            if (_probe[i].transform == transform) continue;
            var other = _probe[i].GetComponentInParent<Board>();
            if (other == null || other == this) continue;

            var root = other._groupRoot;
            if (root == null) continue;
            var rb = root.GetComponent<Rigidbody>();
            if (rb == null) continue;

            var carrier = root.GetComponent<BoardCarrier>();
            var moving = !rb.isKinematic || (carrier != null && carrier.Carried);
            if (!moving) continue;

            JoinRoot(root, !rb.isKinematic, carrier != null && carrier.Carried);
            if (carrier != null && carrier.Carried)
                carrier.IgnoreForPlayer(GetComponentsInChildren<Collider>(true));
            return;
        }
    }

    /// Уронить доску (и всю её конструкцию) одним телом.
    public void Fall()
    {
        if (Falling || _grouped) return;
        FallGroup(CollectGroup());
    }

    private void FallGroup(List<Board> group)
    {
        if (group == null || group.Count == 0) return;
        if (Falling || _grouped) return;

        if (group.Count <= 1)
        {
            Falling = true;
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            MakeDynamic(_rb);
            return;
        }

        var root = EnsureRoot(group);
        for (var i = 0; i < group.Count; i++) group[i].JoinRoot(root, true, false);

        var carrier = root.GetComponent<BoardCarrier>();
        if (carrier != null) Destroy(carrier);

        var body = root.GetComponent<Rigidbody>();
        if (body == null) body = root.gameObject.AddComponent<Rigidbody>();
        body.mass = 7f * group.Count;
        body.isKinematic = false;
        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.angularVelocity = Random.insideUnitSphere * 0.25f;
    }

    private static void MakeDynamic(Rigidbody rb)
    {
        if (rb == null) return;
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.mass = 7f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.angularVelocity = Random.insideUnitSphere * 0.6f;
    }

    // --- Взятие в руки ------------------------------------------------------

    /// Взять конструкцию, на которую смотрит игрок. Возвращает false, если
    /// брать нельзя (падает, катится, уже в руках).
    public static bool TryPickUp(Board hit, PlayerController player)
    {
        if (hit == null || player == null || player.Cam == null) return false;
        if (hit.Carried) return false;

        var group = GroupOf(hit);
        if (group.Count == 0) return false;

        // Лежащую конструкцию взять можно, движущуюся — нет.
        if (!AtRest(hit, group)) return false;

        var root = EnsureRoot(group);
        for (var i = 0; i < group.Count; i++) group[i].JoinRoot(root, false, true);

        var rb = root.GetComponent<Rigidbody>();
        if (rb == null) rb = root.gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        var carrier = root.GetComponent<BoardCarrier>();
        if (carrier == null) carrier = root.gameObject.AddComponent<BoardCarrier>();
        carrier.Init(player.Cam.transform);

        if (Sfx.I != null) Sfx.I.Pickup();
        return true;
    }

    /// Конструкция стоит на месте (не падает и почти не движется)?
    private static bool AtRest(Board hit, List<Board> group)
    {
        var root = hit._groupRoot;
        if (root != null)
        {
            var rb = root.GetComponent<Rigidbody>();
            if (rb == null) return true;
            if (rb.isKinematic) return true;
            return rb.linearVelocity.magnitude <= RestSpeed
                   && rb.angularVelocity.magnitude <= RestSpin;
        }

        for (var i = 0; i < group.Count; i++)
        {
            var b = group[i];
            if (b == null) continue;
            if (b.Falling) return false;
            var rb = b.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic &&
                rb.linearVelocity.magnitude > RestSpeed) return false;
        }
        return true;
    }

    /// Отпустить несомую конструкцию: снова падает физически.
    public void OnStructureReleased()
    {
        Carried = false;
        Falling = true;
    }

    /// Удар молотком. Возвращает true, если доска сломалась.
    public bool Hit(Vector3 point)
    {
        Health--;
        StartCoroutine(Flash());

        if (Health > 0)
        {
            if (Sfx.I != null) Sfx.I.Place();
            return false;
        }

        Break();
        return true;
    }

    private void Break()
    {
        if (Sfx.I != null) Sfx.I.Throw();
        Destroy(gameObject);
    }

    private IEnumerator Flash()
    {
        if (_renderer == null) yield break;
        if (_flash) yield break;
        _flash = true;

        var mat = _renderer.material;
        var original = mat.color;
        mat.color = Color.Lerp(original, Color.white, 0.75f);

        var t = 0f;
        while (t < 0.12f)
        {
            t += Time.deltaTime;
            var k = 1f - Mathf.Clamp01(t / 0.12f);
            transform.localScale = Vector3.Lerp(_baseScale,
                new Vector3(_baseScale.x * 1.02f, _baseScale.y * 0.8f, _baseScale.z * 1.05f), k);
            yield return null;
        }

        if (_renderer != null && _renderer.material != null) _renderer.material.color = original;
        transform.localScale = _baseScale;
        _flash = false;
    }
}
