using UnityEngine;

/// Клавиши уровня: [E] — взять блок / залезть / положить / войти в трещину,
/// [ЛКМ] — швырнуть вперёд. На мобильных платформах те же действия берутся из
/// MobileInput (виртуальные кнопки). Всё остальное (движение, мышь, прыжок) —
/// в PlayerController.
///
/// Блоков в комнате может быть несколько (например, когда надо сложить два
/// друг на друга), поэтому перебираем все блоки текущей комнаты.
public class PlayerInteractor : MonoBehaviour
{
    private MobileInput _mi;
    private bool _lastInteract;
    private bool _lastThrow;

    /// Смотрит ли игрок прямо сейчас на блок, который можно взять. HUD по
    /// этому флагу подсвечивает прицел — понятно, что предмет «взят на мушку».
    public static bool AimAtBlock;

    private void Update()
    {
        var b = GameBootstrap.I;
        if (b == null || b.State != GameBootstrap.Phase.Play)
        {
            AimAtBlock = false;
            return;
        }
        if (PauseMenuController.IsPaused)
        {
            AimAtBlock = false;
            return;
        }

        // Переносимый предмет в руках (блок головоломки или молоток и т. п.).
        var carried = CarriedItem();
        var boardCarrier = BoardCarrier.I;
        var carryingBoard = boardCarrier != null && boardCarrier.Carried;

        // Один луч на кадр: и для HUD, и для [E]. Раньше здесь было два
        // отдельных Raycast (блок и доска) — лишняя работа каждый кадр.
        RefreshAim(b);
        AimAtBlock = _aimCabinet != null || _aimBoard != null;

        // ЛКМ / кнопка Г: швырнуть.
        bool throwPress = UseMobile ? _mi.Throw && !_lastThrow : Input.GetMouseButtonDown(0);
        if (throwPress)
        {
            if (carried != null && !carried.JustGrabbed) carried.Throw(b.Player);
            else if (carryingBoard)
                boardCarrier.Drop(b.Player.Cam.transform.forward * 2.5f + Vector3.up * 0.5f);
        }

        // E / кнопка E: взять / залезть / положить / войти в трещину.
        bool ePress = UseMobile ? _mi.Interact && !_lastInteract : Input.GetKeyDown(KeyCode.E);
        if (ePress)
        {
            if (carried != null)
            {
                if (!carried.JustGrabbed) carried.Drop(b.Player);
            }
            else if (carryingBoard)
            {
                boardCarrier.Drop(Vector3.zero);
            }
            else if (b.NearCrack() && !(_aimCabinet != null || _aimBoard != null))
            {
                // Стоим у неоновой трещины и ни на что не наведены — [E]
                // переводит в ДРУГОЙ мир: из реальности в бэкрумс или обратно.
                // Условие «ни на что не наведены» важно в бэкрумсе: там трещина
                // стоит в той же стене, что и копия блока у выхода, и без него
                // нельзя было бы залезть на копию, стоя рядом с трещиной.
                // Сама трещина — часть геометрии стены, без коллайдера, поэтому
                // прицел на неё не попадает.
                b.UseCrack();
            }
            else if (b.InBackrooms)
            {
                b.BackroomsInteract();
            }
            else
            {
                var aimed = _aimCabinet;
                if (aimed != null)
                {
                    // Инструмент (молоток) не таскается перед собой — он уходит
                    // в инвентарь, откуда его применяют для постройки доски.
                    if (aimed.IsTool)
                    {
                        // Та же задержка между взятиями, что и у тумб.
                        if (Cabinet.PickupOnCooldown) { /* рано */ }
                        else
                        {
                            BuildTool.I.TakeHammer(aimed);
                            Cabinet.NotePickup();
                            if (Sfx.I != null) Sfx.I.Pickup();
                        }
                    }
                    else
                    {
                        aimed.TryPickup(b.Player);
                    }
                }
                else
                {
                    // Доска или целая постройка: берём, только если она стоит
                    // и задержка между взятиями прошла.
                    var board = _aimBoard;
                    if (Cabinet.PickupOnCooldown)
                    {
                        // Рано: молча ждём, звук отказа тут только раздражает.
                    }
                    else if (board == null || !Board.TryPickUp(board, b.Player))
                    {
                        if (Sfx.I != null) Sfx.I.Deny();
                    }
                }
            }
        }

        if (UseMobile)
        {
            _lastInteract = _mi.Interact;
            _lastThrow = _mi.Throw;
        }
    }

    /// Предмет, в который попал луч из камеры. Именно он берётся по [E] — раньше
    /// предмет выбирался по «наибольшему углу» и можно было взять его, даже не
    /// глядя. Ищем среди ВСЕХ переносимых предметов (Cabinet.All): это и блоки
    /// головоломки, и предметы вроде молотка.
    // Результат одного луча за кадр: что под прицелом и можно ли это взять.
    private static Cabinet _aimCabinet;
    private static Board _aimBoard;

    /// Один Raycast на кадр вместо двух: заполняет _aimCabinet и _aimBoard.
    /// Луч идёт из камеры и упирается в первый коллайдер в пределах
    /// Cabinet.PickupRayDistance.
    private static void RefreshAim(GameBootstrap b)
    {
        _aimCabinet = null;
        _aimBoard = null;
        if (b == null || b.Player == null || b.Player.Cam == null) return;

        var cam = b.Player.Cam.transform;
        if (!Physics.Raycast(cam.position, cam.forward, out var hit,
                Cabinet.PickupRayDistance, ~0, QueryTriggerInteraction.Ignore))
            return;

        var col = hit.collider;
        if (col == null) return;

        var all = Cabinet.All;
        for (var i = 0; i < all.Count; i++)
        {
            var c = all[i];
            if (c == null || !c.isActiveAndEnabled) continue;
            if (c.CanPickup(b.Player) && c.ContainsCollider(col))
            {
                _aimCabinet = c;
                return;
            }
        }

        _aimBoard = col.GetComponentInParent<Board>();
    }
    /// Предмет, который игрок держит в руках (или null).
    private static Cabinet CarriedItem()
    {
        var all = Cabinet.All;
        for (var i = 0; i < all.Count; i++)
            if (all[i] != null && all[i].Carried) return all[i];
        return null;
    }

    private bool UseMobile
    {
        get
        {
            if (_mi == null) _mi = GetComponent<MobileInput>();
            return _mi != null && _mi.Active;
        }
    }
}
