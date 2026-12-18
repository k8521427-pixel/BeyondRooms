using UnityEngine;

/// Синхронизирует копию блока с оригиналом через центр зеркалирования.
///
/// Копия в бэкрумсе — «зеркальный мир»: позиция отражается относительно
/// центра комнаты, поворот по вертикали меняет знак, визуал сохраняет
/// собственный разворот. Оси отражения настраиваются флагами: для головоломки
/// нельзя отражать X (иначе блок у стены выхода «перелетит» на другую стену),
/// а отражение по Z безопасно и как раз даёт зеркальность.
public class MirrorCopy : MonoBehaviour
{
    public bool Enabled = true;
    public Vector3 MirrorCenter;

    [Tooltip("Отражать X. Для комнат с выходом в боковой стене выключено.")]
    public bool FlipX = true;

    [Tooltip("Отражать Z.")]
    public bool FlipZ = true;

    public bool IsAt(Vector3 goal, float radius)
    {
        var delta = transform.position - goal;
        delta.y = 0f;
        return delta.magnitude <= radius;
    }

    public void Sync(Transform source)
    {
        if (!Enabled || source == null) return;

        var p = source.position - MirrorCenter;
        transform.position = MirrorCenter + new Vector3(
            FlipX ? -p.x : p.x,
            p.y,
            FlipZ ? -p.z : p.z);

        // Зеркало отражает направление взгляда: поворот строим по отражённому
        // forward, иначе копия смотрит не туда, куда оригинал.
        var fwd = source.forward;
        fwd = new Vector3(FlipX ? -fwd.x : fwd.x, fwd.y, FlipZ ? -fwd.z : fwd.z);
        if (fwd.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);

        // Разворот визуала внутри оболочки копируется как есть: он задаётся
        // самим предметом, а не зеркалом.
        var sv = source.Find("Visual");
        var cv = transform.Find("Visual");
        if (sv != null && cv != null) cv.localRotation = sv.localRotation;
    }
}
