using UnityEngine;

/// Раскладывает объекты (Props) по комнате: у каждой комнаты своя «обстановка»,
/// но раскладка детерминированная — один и тот же номер комнаты всегда даёт
/// одинаковый результат.
///
/// Почему отдельный модуль, а не RoomBuilder: комнаты 1–4 уже запечены в сцене,
/// и добавлять объекты нужно и им тоже. Поэтому раскладка вызывается в рантайме
/// для всех комнат, независимо от того, построены они кодом или лежат в сцене.
///
/// Объекты не перекрывают проход (центр коридора и зона у выхода свободны),
/// поэтому не мешают главной механике — переносу тумбы.
public static class RoomDeco
{
    /// Имя контейнера с объектами. По нему GameBootstrap понимает, что комната
    /// уже обставлена, и не добавляет второй комплект.
    public const string ContainerName = "Props";

    /// Обставляет комнату. Возвращает контейнер (или null, если уже обставлена).
    public static Transform Decorate(Transform room, RoomBuilder.Layout lay, bool backrooms, int variant)
    {
        if (room == null) return null;
        if (room.Find(ContainerName) != null) return null;      // уже обставлена

        var holder = new GameObject(ContainerName).transform;
        holder.SetParent(room, false);

        var rnd = new Props.Rand(variant * 97 + 13);
        var hx = lay.HalfX;
        var hz = lay.HalfZ;
        var height = backrooms ? RoomBuilder.BackHeight : RoomBuilder.RealHeight;

        if (variant == 2) Labyrinth(holder, hx, hz, height, backrooms);
        else if (variant == 3) Colonnade(holder, hx, hz, height, backrooms);
        else if (variant == 4) Spiral(holder, hx, hz, height, backrooms);
        else if (variant == 5) Court(holder, height, backrooms);
        else if (variant == 6) Blocks(holder, height, backrooms);
        else if (variant == 7) Snake(holder, height, backrooms);
        else if (variant == 8) Level9(holder, height, backrooms);
        else if (variant == 10) Pool(holder, lay, height, backrooms);
        else if (lay.Corridor) Corridor(holder, rnd, hx, hz, height, backrooms);
        else if (hx > 8f) Huge(holder, rnd, hx, hz, height, backrooms, variant);
        else Square(holder, rnd, hx, hz, height, backrooms, variant);

        // Плинтусы — по всему периметру, независимо от типа комнаты.
        Props.Baseboards(holder, hx, hz, backrooms);

        // Указатель выхода — общий для всех комнат.
        Props.ExitSign(holder, hx, RoomBuilder.StageExitBottoms[Mathf.Clamp(variant, 0, RoomBuilder.StageCount - 1)] + RoomBuilder.ExitOpeningHeight, lay.ExitEast);

        return holder;
    }

    /// Комната 3 — «лабиринт» по верхнему плану игрока.
    ///
    /// Спавн — на «галочке» у западной стены, выход (ножницы) — в восточной.
    /// Перегородки делят зал на комнаты, но в каждой оставлен проём, и проёмы
    /// чередуются по высоте: путь от спавна к выходу идёт зигзагом и всегда
    /// проходим. В бэкрумсе перегородки — жёлтые обои, в реальной комнате —
    /// белые панели, как и основные стены.
    private static void Labyrinth(Transform p, float hx, float hz, float height, bool backrooms)
    {
        const float th = 0.3f;         // толщина перегородки
        var h = height;                // перегородки до потолка
        const float gap = 1.6f;        // полупроём (проход шириной 3.2 м)

        // Материал перегородок — тот же, что у стен комнаты (общий хелпер):
        // бэкрумс — жёлтые обои, реальная комната — белая штукатурка.
        var wallMat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();

        // Сетка 3×3 на поле 52×44: вертикали на X=−9 и X=+9, горизонтали на
        // Z=−8 и Z=+8. Девять больших комнат.
        //
        // Галочка (спавн) — в левой средней комнате (C0/R1), ножницы (выход)
        // — в правой средней (C2/R1). Проёмы:
        //   · X=−9: Z=0 (C0R1→C1R1), Z=14 (C0R0→C1R0)
        //   · Z=+8: X=0 (C1R1→C1R0), X=18 (C2R0→C2R1) ← выход достижим
        //   · X=+9: Z=14 (C1R0→C2R0), Z=−14 (C1R2→C2R2)
        //   · Z=−8: X=−18 (C0R1→C0R2), X=18 (C2R1→C2R2)
        // Путь спавн→выход: C0R1→C1R1→(X=0 вверх)→C1R0→(X=9, Z=14)→
        // C2R0→(Z=8, X=18 вниз)→C2R1→выход. Все девять комнат связаны.
        VerticalWall(p, -9f, hz, new[] { 0f, 14f }, gap, h, th, wallMat, backrooms);
        VerticalWall(p, 9f, hz, new[] { 14f, -14f }, gap, h, th, wallMat, backrooms);
        HorizontalWall(p, 8f, hx, new[] { 0f, 18f }, gap, h, th, wallMat, backrooms);
        HorizontalWall(p, -8f, hx, new[] { -18f, 18f }, gap, h, th, wallMat, backrooms);

        // Свет в каждой из девяти комнат: одна центральная лампа комнаты 52×44
        // не дотягивается за высокие перегородки, углы уходили в темноту.
        // Тени эти лампы не дают — только заполняющий свет.
        var cw = (hx - 9f);            // полушаг между центрами средних и крайних комнат
        var ch = (hz - 8f);
        var rng = Mathf.Max(cw, ch) * 1.35f;
        for (var ix = -1; ix <= 1; ix++)
            for (var iz = -1; iz <= 1; iz++)
            {
                var cx = ix * cw;
                var cz = iz * ch;
                Greybox.Glow(p, "MazeLamp" + ix + iz, new Vector3(cx, height - 0.06f, cz),
                    new Vector3(1.1f, 0.05f, 1.1f), new Color(1f, 0.9f, 0.66f), 2.0f);
                Greybox.PointLight(p, "MazeLight" + ix + iz, new Vector3(cx, height - 0.7f, cz),
                    new Color(1f, 0.9f, 0.68f), 1.3f, rng, false, 0f, 0f);
            }
    }

    /// Вертикальная перегородка (вдоль Z) с проёмами. gapZ — центры проёмов
    /// по Z; стена строится от -hz до +hz, пропуская интервалы [g-gap, g+gap].
    private static void VerticalWall(Transform p, float x, float hz, float[] gapZ, float gap,
        float h, float th, Material mat, bool backrooms)
    {
        // Сортируем проёмы и идём по стене слева направо (от -hz).
        var list = new System.Collections.Generic.List<float>(gapZ);
        list.Sort();
        var z = -hz;
        for (var i = 0; i < list.Count; i++)
        {
            var gEnd = list[i] - gap;
            var segLen = gEnd - z;
            if (segLen > 0.2f)
                Props.InteriorWall(p, new Vector3(x, 0f, (z + gEnd) * 0.5f), segLen, h, th, true, mat, backrooms);
            z = list[i] + gap;
        }
        var last = hz - z;
        if (last > 0.2f)
            Props.InteriorWall(p, new Vector3(x, 0f, (z + hz) * 0.5f), last, h, th, true, mat, backrooms);
    }

    /// Горизонтальная перегородка (вдоль X) с проёмами по X.
    private static void HorizontalWall(Transform p, float z, float hx, float[] gapX, float gap,
        float h, float th, Material mat, bool backrooms)
    {
        var list = new System.Collections.Generic.List<float>(gapX);
        list.Sort();
        var x = -hx;
        for (var i = 0; i < list.Count; i++)
        {
            var gEnd = list[i] - gap;
            var segLen = gEnd - x;
            if (segLen > 0.2f)
                Props.InteriorWall(p, new Vector3((x + gEnd) * 0.5f, 0f, z), segLen, h, th, false, mat, backrooms);
            x = list[i] + gap;
        }
        var last = hx - x;
        if (last > 0.2f)
            Props.InteriorWall(p, new Vector3((x + hx) * 0.5f, 0f, z), last, h, th, false, mat, backrooms);
    }

    /// Комната 4 — «колоннада» по нижнему плану: прямоугольный зал, в котором
    /// сеткой стоят колонны.
    ///
    /// Колонны красятся материалом стен комнаты: в бэкрумсе — жёлтые обои,
    /// в реальной комнате — белая штукатурка. Раньше они были плоским серым
    /// цветом и выбивались из комнаты.
    private static void Colonnade(Transform p, float hx, float hz, float height, bool backrooms)
    {
        const float step = 4.5f;       // шаг сетки колонн
        const float side = 0.9f;       // сечение колонны

        var mat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();

        for (var x = -hx + step; x <= hx - step; x += step)
        {
            for (var z = -hz + step; z <= hz - step; z += step)
            {
                Props.AddPillar(p, new Vector3(x, 0f, z), height - 0.15f, side, mat);
            }
        }
    }

    /// Комната 5 — «спираль»: три вложенных квадратных кольца-стены, у каждого
    /// ровно один проём. Игрок стартует в центре; чтобы выбраться, он должен
    /// пройти кольца по кругу. Проёмы сдвинуты по сторонам (внутреннее кольцо
    /// открыто на восток, среднее — на север, внешнее — на запад), поэтому
    /// путь идёт против часовой стрелки наружу, к выходу в восточной стене.
    private static void Spiral(Transform p, float hx, float hz, float height, bool backrooms)
    {
        const float th = 0.3f;
        var wallMat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();

        // Кольца: 8, 16, 24 м. Проём (сторона): 2 — восток, 0 — север, 3 — запад.
        Ring(p, 8f, height, th, wallMat, backrooms, 2);
        Ring(p, 16f, height, th, wallMat, backrooms, 0);
        Ring(p, 24f, height, th, wallMat, backrooms, 3);

        // Свет по регионам: центр, средний и внешний обводы (без теней — их
        // даёт только центральная лампа комнаты).
        var lampCol = new Color(1f, 0.9f, 0.68f);
        PlaceLight(p, new Vector3(0f, height - 0.06f, 0f), height, lampCol, 2.0f, 14f);
        for (var s = 0; s < 4; s++)
        {
            var ang = Mathf.PI * 0.5f * s;
            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            PlaceLight(p, dir * 12f + new Vector3(0f, height - 0.06f, 0f), height, lampCol, 1.4f, 11f);
            PlaceLight(p, dir * 20f + new Vector3(0f, height - 0.06f, 0f), height, lampCol, 1.4f, 11f);
        }
    }

    private static void PlaceLight(Transform p, Vector3 pos, float height, Color c, float power, float range)
    {
        Greybox.Glow(p, "SpiralLamp", pos, new Vector3(1.1f, 0.05f, 1.1f), c, 2.0f);
        Greybox.PointLight(p, "SpiralLight", new Vector3(pos.x, height - 0.7f, pos.z), c, power, range);
    }

    /// Квадратное кольцо-стена радиуса r (сторона r от центра) с одним проёмом
    /// на стороне gapSide: 0 — север (Z=+r), 1 — юг (Z=−r), 2 — восток (X=+r),
    /// 3 — запад (X=−r). Стены до потолка, с плинтусами.
    private static void Ring(Transform p, float r, float height, float th, Material mat,
        bool backrooms, int gapSide)
    {
        const float gapHalf = 1.7f;    // полуширина проёма (3.4 м)
        for (var side = 0; side < 4; side++)
        {
            var alongZ = side == 2 || side == 3;      // восток/запад — вдоль Z
            var coord = (side == 0 || side == 2) ? r : -r;

            if (side == gapSide)
            {
                var seg = r - gapHalf;
                if (seg < 0.2f) continue;
                var off = gapHalf + seg * 0.5f;
                if (alongZ)
                {
                    Props.InteriorWall(p, new Vector3(coord, 0f, -off), seg, height, th, true, mat, backrooms);
                    Props.InteriorWall(p, new Vector3(coord, 0f, off), seg, height, th, true, mat, backrooms);
                }
                else
                {
                    Props.InteriorWall(p, new Vector3(-off, 0f, coord), seg, height, th, false, mat, backrooms);
                    Props.InteriorWall(p, new Vector3(off, 0f, coord), seg, height, th, false, mat, backrooms);
                }
            }
            else if (alongZ)
            {
                Props.InteriorWall(p, new Vector3(coord, 0f, 0f), r * 2f, height, th, true, mat, backrooms);
            }
            else
            {
                Props.InteriorWall(p, new Vector3(0f, 0f, coord), r * 2f, height, th, false, mat, backrooms);
            }
        }
    }

    // --- Планы комнат 6, 7 и 8 (по чертежам игрока) ------------------------
    //
    // Все три зала одинаковы по габаритам (44×18 м) и различаются только
    // расстановкой. Таблицы сняты с чертежей попиксельно: каждая запись —
    // прямоугольник в метрах от центра комнаты. Плита Slab задаётся левым
    // нижним углом (x, z) и размерами (w — вдоль X, d — вдоль Z); панель Tilt —
    // центром, длиной, толщиной и углом поворота вокруг вертикали.

    /// Прямоугольная перегородка плана: левый нижний угол и габариты в метрах.
    private struct Slab
    {
        public float X, Z, W, D;
        public Slab(float x, float z, float w, float d)
        {
            // В таблицах — целые метры от центра зала (0..44, 0..18), поэтому
            // переводим их в координаты комнаты: центр зала в нуле.
            X = x - RoomBuilder.PlanHalfX;
            Z = z - RoomBuilder.PlanHalfZ;
            W = w; D = d;
        }
    }

    /// Панель под углом: центр, длина, толщина, поворот вокруг Y.
    private struct Tilt
    {
        public float X, Z, L, T, Yaw;
        public Tilt(float x, float z, float l, float t, float yaw)
        {
            X = x; Z = z; L = l; T = t; Yaw = yaw;
        }
    }

    /// Ставит перегородку-плиту по описанию из таблицы плана.
    private static void SlabWall(Transform p, Slab s, float height, Material mat, bool backrooms)
    {
        var alongZ = s.D > s.W;
        var cx = s.X + s.W * 0.5f;
        var cz = s.Z + s.D * 0.5f;
        if (alongZ)
            Props.InteriorWall(p, new Vector3(cx, 0f, cz), s.D, height, s.W, true, mat, backrooms);
        else
            Props.InteriorWall(p, new Vector3(cx, 0f, cz), s.W, height, s.D, false, mat, backrooms);
    }

    /// Ставит панель под углом. InteriorWall умеет только оси X/Z, поэтому
    /// поворачиваем уже собранный объект вокруг своей оси Y — коллайдер
    /// поворачивается вместе с ним, проход остаётся честным.
    private static void TiltWall(Transform p, Tilt t, float height, Material mat, bool backrooms)
    {
        var before = p.childCount;
        Props.InteriorWall(p, new Vector3(t.X, 0f, t.Z), t.L, height, t.T, false, mat, backrooms);
        if (p.childCount > before)
        {
            var made = p.GetChild(p.childCount - 1);
            made.localRotation = Quaternion.Euler(0f, -t.Yaw, 0f);
        }
    }

    /// Комната 6 — «двор»: четыре Г-образных выступа по углам, крупный
    /// центральный блок и редко расставленные пилоны вокруг него.
    private static void Court(Transform p, float height, bool backrooms)
    {
        var mat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();
        var plan = new[]
        {
            new Slab( 4, 14,  2,  4), new Slab( 6, 12,  5,  6),
            new Slab(33, 14,  4,  4), new Slab(37, 16,  2,  2),
            new Slab(20, 15,  4,  2), new Slab(14, 13,  1,  3),
            new Slab(29, 13,  1,  3), new Slab(17, 13,  9,  1),
            new Slab(33, 13,  3,  1), new Slab(17, 11,  2,  2),
            new Slab(19,  4,  8,  9), new Slab(33,  7,  1,  4),
            new Slab( 9,  7,  1,  3), new Slab(17,  4,  2,  6),
            new Slab( 7,  5,  3,  1),
            new Slab( 6,  0,  5,  5), new Slab(33,  0,  4,  4),
            new Slab( 4,  0,  2,  3), new Slab(20,  1,  4,  1),
        };
        for (var i = 0; i < plan.Length; i++) SlabWall(p, plan[i], height, mat, backrooms);
        Lamps(p, height, -8f, 8f, 0f);
    }

    /// Комната 7 — тот же зал, но правая половина забита панелями под углом,
    /// между ними петляет проход.
    private static void Blocks(Transform p, float height, bool backrooms)
    {
        var mat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();
        var plan = new[]
        {
            new Slab( 0, 12,  5,  6), new Slab( 5, 16,  2,  2),
            new Slab(13, 13,  9,  5), new Slab(23, 15,  6,  2),
            new Slab( 2,  8,  6,  2), new Slab( 0,  0,  5,  5),
            new Slab(13,  0,  9,  5), new Slab(24,  1,  5,  2),
            new Slab(34,  1,  5,  2), new Slab( 5,  0,  2,  2),
        };
        for (var i = 0; i < plan.Length; i++) SlabWall(p, plan[i], height, mat, backrooms);

        var tilts = new[]
        {
            new Tilt(13.0f,  7.1f, 6.1f, 1.9f,   7f),
            new Tilt( 9.4f,  2.9f, 5.7f, 1.7f,  50f),
            new Tilt( 4.6f,  3.3f, 5.2f, 1.7f, 155f),
            new Tilt(16.9f,  3.7f, 6.5f, 1.9f,   9f),
            new Tilt(12.7f, -0.4f, 5.5f, 1.7f,   8f),
            new Tilt( 7.7f, -2.4f, 5.7f, 1.9f, 154f),
            new Tilt( 3.0f, -2.9f, 4.8f, 1.8f,  74f),
            new Tilt(17.9f, -3.0f, 5.5f, 1.8f,  51f),
        };
        for (var i = 0; i < tilts.Length; i++) TiltWall(p, tilts[i], height, mat, backrooms);

        Lamps(p, height, -6f, 6f, 4f);
    }

    /// Комната 8 — «змейка»: Г-образные перегородки образуют коридор от входа
    /// внизу по центру к выходу справа вверху.
    private static void Snake(Transform p, float height, bool backrooms)
    {
        var mat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();
        var plan = new[]
        {
            // Внешние стены зала (рамка 44×18) сюда НЕ входят: периметр
            // строит RoomBuilder. В чертеже они нарисованы, и при переносе
            // «как есть» дублировали стены, а на востоке перекрывали выход.
            new Slab( 0,  9,  3,  7), new Slab(26, 11,  3,  5),
            new Slab( 6, 11, 13,  3), new Slab(19, 13,  5,  1),
            new Slab(31,  2,  1, 12), new Slab(32, 13,  6,  1),
            new Slab( 6,  4,  3,  7), new Slab(16,  2,  3,  9),
            new Slab(22,  4,  7,  7), new Slab(34,  4,  6,  7),
            new Slab(11,  2,  3,  7), new Slab( 2,  4,  4,  3),
        };
        for (var i = 0; i < plan.Length; i++) SlabWall(p, plan[i], height, mat, backrooms);
        Lamps(p, height, -14f, 6f, 0f);
        Lamps(p, height, 14f, 6f, 0f);
    }


    /// Комната 9 — по схеме игрока. Координаты: +X — верх схемы (выход),
    /// -Z — лево схемы (маленькая комната с дверью и трещина), +Z — право
    /// схемы (тумбы и доски). Комнаты Гула нет: Гул на этой стадии не
    /// спавнится (см. Gul.Spawn).
    private static void Level9(Transform p, float height, bool backrooms)
    {
        var mat = backrooms ? RoomBuilder.BackWallMaterial() : RoomBuilder.RealWallMaterial();
        const float th = 0.3f;

        // Стартовая комната внизу схемы: перегородка с проёмом по центру.
        Props.InteriorWall(p, new Vector3(-14f, 0f, -9.5f), 7f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(-14f, 0f, 4.5f), 17f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(-17f, 0f, 2f), 6f, height, th, false, mat, backrooms);

        // Маленькая комната слева схемы (юг, -Z): стены по периметру,
        // дверь в её нижнем углу (проём X=-5 в стене Z=-7.5) и открытая
        // створка. Внутри — перегородка, как кабинки на схеме.
        Props.InteriorWall(p, new Vector3(-6f, 0f, -10.25f), 5.5f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(4f, 0f, -10.25f), 5.5f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(-5.9f, 0f, -7.5f), 0.2f, height, th, false, mat, backrooms);
        Props.InteriorWall(p, new Vector3(0.1f, 0f, -7.5f), 7.8f, height, th, false, mat, backrooms);
        Props.InteriorWall(p, new Vector3(-1f, 0f, -11f), 4f, height, th, true, mat, backrooms);
        // Створка двери, приоткрытая внутрь маленькой комнаты.
        var door = Greybox.BoxMat(p, "Level9Door", new Vector3(-4.55f, 1.05f, -8.15f),
            new Vector3(0.08f, 2.1f, 1.15f),
            Greybox.Mat(backrooms ? new Color(0.45f, 0.32f, 0.16f) : new Color(0.55f, 0.40f, 0.24f)));
        door.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);
        Greybox.BoxMat(p, "Level9DoorFrame", new Vector3(-5f, 2.25f, -7.5f),
            new Vector3(1.5f, 0.3f, 0.36f), mat, false);

        // Центральная комната со столами: П-образные перегородки с проёмами
        // снизу и сверху схемы (запад/восток по X).
        Props.InteriorWall(p, new Vector3(2f, 0f, -2.5f), 5f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(2f, 0f, 3.5f), 3f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(12f, 0f, -2.5f), 5f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(12f, 0f, 3.5f), 3f, height, th, true, mat, backrooms);
        Props.InteriorWall(p, new Vector3(7f, 0f, -5f), 10f, height, th, false, mat, backrooms);
        Props.InteriorWall(p, new Vector3(7f, 0f, 5f), 10f, height, th, false, mat, backrooms);
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 2; j++)
                Props.AddDesk(p, new Vector3(4.5f + i * 2.6f, 0f, -2.2f + j * 4.4f), 90f);

        // Тумбы сверху-слева схемы (северо-запад по плану: +X, -Z).
        Props.AddShelf(p, new Vector3(17.5f, 0f, -11f), 0f, 2.4f, 1.8f);
        Props.AddShelf(p, new Vector3(14.5f, 0f, -11.5f), 0f, 1.6f, 1.5f);
        Props.AddShelf(p, new Vector3(11.5f, 0f, -11.5f), 0f, 1.6f, 1.5f);

        // Тумбы и доски справа схемы (+Z).
        Props.AddShelf(p, new Vector3(15f, 0f, 11f), 0f, 2.2f, 1.8f);
        Props.AddShelf(p, new Vector3(11.5f, 0f, 11.5f), 0f, 1.8f, 1.6f);
        Props.AddShelf(p, new Vector3(8f, 0f, 11.5f), 0f, 1.8f, 1.6f);
        var boardMat = Greybox.Mat(new Color(0.52f, 0.38f, 0.22f));
        for (var i = 0; i < 6; i++)
        {
            var b = Greybox.BoxMat(p, "Level9Boards" + i,
                new Vector3(2f + (i % 3) * 3.2f, 0.12f + (i / 3) * 0.14f, 9.5f + (i % 2) * 1.6f),
                new Vector3(2.4f, 0.1f, 0.5f), boardMat);
            b.transform.localRotation = Quaternion.Euler(0f, 18f * i, 0f);
        }

        // Коридор к выходу наверху схемы (+X): стены по бокам проёма.
        Props.InteriorWall(p, new Vector3(16.5f, 0f, -3.2f), 7f, height, th, false, mat, backrooms);
        Props.InteriorWall(p, new Vector3(16.5f, 0f, 3.2f), 7f, height, th, false, mat, backrooms);

        // Г-образный коридор внизу-справа схемы (-X, +Z).
        Props.InteriorWall(p, new Vector3(-8f, 0f, 8f), 12f, height, th, false, mat, backrooms);
        Props.InteriorWall(p, new Vector3(-2f, 0f, 10.5f), 5f, height, th, true, mat, backrooms);

        // Листы бумаги: разбросаны по полу, столам и у двери маленькой
        // комнаты. Тонкие плитки без коллайдеров, часть — с каракулями
        // (тёмные полоски-строки поверх листа).
        PaperScatter(p, backrooms);

        Lamps(p, height, -12f, 14f, 0f);
        Lamps(p, height, -4f, 8f, -9f);
    }

    /// Листы бумаги на уровне 9: детерминированный разброс по полу
    /// (старт, центральная комната, коридоры, у двери) и на столах.
    private static void PaperScatter(Transform p, bool backrooms)
    {
        var rnd = new Props.Rand(809);
        var white = Greybox.Mat(backrooms ? new Color(0.82f, 0.78f, 0.62f) : new Color(0.92f, 0.91f, 0.86f));
        var yellow = Greybox.Mat(backrooms ? new Color(0.76f, 0.68f, 0.44f) : new Color(0.88f, 0.82f, 0.62f));
        var ink = Greybox.Mat(new Color(0.16f, 0.15f, 0.18f));

        // Центры зон разброса: старт, центр, маленькая комната, коридоры, выход.
        var zones = new[]
        {
            new Vector3(-16f, 0f, 0f), new Vector3(-10f, 0f, -4f),
            new Vector3(7f, 0f, 0f), new Vector3(-2f, 0f, -10f),
            new Vector3(-5f, 0f, -6f), new Vector3(14f, 0f, 0f),
            new Vector3(-8f, 0f, 10f), new Vector3(4f, 0f, 10f),
        };
        var n = 0;
        foreach (var z in zones)
            for (var i = 0; i < 7; i++)
                Paper(p, "Paper" + n++, z + new Vector3(rnd.Range(-2.6f, 2.6f), 0.012f + i * 0.0015f,
                    rnd.Range(-2.2f, 2.2f)), rnd.Range(0f, 360f),
                    rnd.RangeInt(0, 1) == 0 ? white : yellow, ink, rnd.RangeInt(0, 1) == 0);

        // Листы на столах центральной комнаты (столешница y=0.78).
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 2; j++)
                for (var k = 0; k < 3; k++)
                    Paper(p, "PaperDesk" + n++,
                        new Vector3(4.5f + i * 2.6f + rnd.Range(-0.25f, 0.25f),
                            0.792f + k * 0.002f, -2.2f + j * 4.4f + rnd.Range(-0.45f, 0.45f)),
                        rnd.Range(0f, 360f), rnd.RangeInt(0, 1) == 0 ? white : yellow, ink, k != 1);
    }

    /// Один лист A4 с необязательными каракулями-строками.
    private static void Paper(Transform p, string name, Vector3 pos, float yaw,
        Material mat, Material ink, bool scribbles)
    {
        var sheet = Greybox.BoxMat(p, name, pos, new Vector3(0.30f, 0.004f, 0.42f), mat, false);
        sheet.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        if (!scribbles) return;
        for (var i = 0; i < 5; i++)
        {
            var line = Greybox.BoxMat(sheet.transform, "Ink" + i,
                new Vector3(0f, 0.6f, -0.32f + i * 0.16f),
                new Vector3(0.72f, 0.4f, 0.05f), ink, false);
            line.transform.localRotation = Quaternion.identity;
        }
    }

    /// Комната 11 — «Water Hall»: полностью переделана под референс
    /// poolrooms. Сплошной кафельный зал, белые круглые колонны, вода почти
    /// по колено на ВСЁМ полу, тёмный проход к выходу и тёплые полосы света
    /// на плитке. Старые чаша- пропасть, трамплин, поручни и спасательный круг
    /// убраны: они делали комнату обычным бассейном, а не жутким залом.
    private static void Pool(Transform p, RoomBuilder.Layout lay, float height, bool backrooms)
    {
        var hx = lay.HalfX;
        var hz = lay.HalfZ;
        var px = lay.PoolHalfX;
        var pz = lay.PoolHalfZ;

        var tile = Greybox.Textured("pool_tiles", 1f, backrooms
            ? new Color(0.84f, 0.90f, 0.76f)
            : new Color(0.95f, 0.98f, 0.96f));
        // На цилиндре тот же рисунок, но с другим числом повторов по UV.
        var columnTex = Greybox.Textured("pool_tiles", 3f, backrooms
            ? new Color(0.86f, 0.91f, 0.78f)
            : new Color(0.97f, 0.99f, 0.98f));

        // --- Закрываем чашу: провала в воду больше нет, пол сплошной ---
        // Плита чаши остаётся снизу (заполнение и старая геометрия), но сверху
        // её накрывает кафельный пол на уровне y=0 — игрок идёт по water hall,
        // а не по краю ямы.
        Greybox.BoxMat(p, "PoolCover", new Vector3(0f, -0.06f, 0f),
            new Vector3(px * 2f, 0.12f, pz * 2f), tile);

        // --- Колоннады в белой плитке (референсы poolrooms) ---
        // Два ряда круглых колонн по бокам центрального прохода: он остаётся
        // свободным для тумбы и копий, как и требует механика уровня.
        // Второй ряд у стен даёт глубину и ритм пустого зала.
        var colXs = new[] { -14f, -8f, -2f, 4f };
        for (var i = 0; i < colXs.Length; i++)
        {
            TiledColumn(p, "PoolColumnS" + i, colXs[i], -6f, 1.05f, height, columnTex);
            TiledColumn(p, "PoolColumnN" + i, colXs[i], 6f, 1.05f, height, columnTex);
        }
        var colXs2 = new[] { -11f, -5f, 1f, 7f };
        for (var i = 0; i < colXs2.Length; i++)
        {
            TiledColumn(p, "PoolColumnWallS" + i, colXs2[i], -11f, 0.85f, height, columnTex);
            TiledColumn(p, "PoolColumnWallN" + i, colXs2[i], 11f, 0.85f, height, columnTex);
        }

        // Архитравы поверх колоннад и поперечные балки: в референсах потолок
        // не плоская плита, а ритм балок и проёмов между ними.
        for (var i = 0; i < 2; i++)
        {
            var z = (i == 0 ? -1f : 1f) * 6f;
            Greybox.BoxMat(p, "PoolArchitrave" + i,
                new Vector3(-5f, height - 0.45f, z),
                new Vector3(26f, 0.9f, 0.55f), tile, false);
        }
        for (var i = 0; i < colXs.Length; i++)
            Greybox.BoxMat(p, "PoolBeam" + i,
                new Vector3(colXs[i], height - 0.4f, 0f),
                new Vector3(0.55f, 0.8f, 12.6f), tile, false);

        // --- Балконы вдоль длинных стен ---
        // Плита на высоте 3.3 м, тонкие перила и стойки: второй ярус из
        // референса с волнообразными балконами, упрощённый до PS2-примитивов.
        for (var side = 0; side < 2; side++)
        {
            var sgn = side == 0 ? -1f : 1f;
            var bz = sgn * (hz - 1.15f);
            Greybox.BoxMat(p, "PoolBalcony" + side,
                new Vector3(-2f, 3.3f, bz),
                new Vector3(34f, 0.25f, 2.3f), tile, false);
            Greybox.BoxMat(p, "PoolBalconyRail" + side,
                new Vector3(-2f, 4.25f, bz - sgn * 1.05f),
                new Vector3(34f, 0.09f, 0.09f), tile, false);
            Greybox.BoxMat(p, "PoolBalconyRailLow" + side,
                new Vector3(-2f, 3.85f, bz - sgn * 1.05f),
                new Vector3(34f, 0.06f, 0.06f), tile, false);
            for (var i = 0; i < 12; i++)
                Greybox.BoxMat(p, "PoolBalconyPost" + side + "_" + i,
                    new Vector3(-18f + i * 2.9f, 3.82f, bz - sgn * 1.05f),
                    new Vector3(0.09f, 0.85f, 0.09f), tile, false);
        }

        // --- Арочные проёмы в боковых стенах (фальш-двери в никуда) ---
        // Тёмная ниша с плиточной рамкой и полукруглой перемычкой из трёх
        // сегментов: за ними нет комнат, как и положено лиминальному залу.
        var nicheMat = Greybox.Mat(backrooms
            ? new Color(0.10f, 0.14f, 0.10f)
            : new Color(0.16f, 0.28f, 0.27f));
        var archXs = new[] { -9.5f, -0.5f, 8.5f };
        for (var side = 0; side < 2; side++)
        {
            var sgn = side == 0 ? -1f : 1f;
            for (var i = 0; i < archXs.Length; i++)
            {
                var ax = archXs[i];
                var az = sgn * (hz - 0.12f);
                Greybox.BoxMat(p, "PoolArchNiche" + side + "_" + i,
                    new Vector3(ax, 1.55f, az),
                    new Vector3(2.3f, 3.1f, 0.15f), nicheMat, false);
                for (var j = 0; j < 2; j++)
                    Greybox.BoxMat(p, "PoolArchPost" + side + "_" + i + "_" + j,
                        new Vector3(ax + (j == 0 ? -1.3f : 1.3f), 1.55f, az - sgn * 0.06f),
                        new Vector3(0.3f, 3.1f, 0.22f), tile, false);
                Greybox.BoxMat(p, "PoolArchTop" + side + "_" + i,
                    new Vector3(ax, 3.25f, az - sgn * 0.06f),
                    new Vector3(2.9f, 0.35f, 0.22f), tile, false);
            }
        }

        // --- Подводные платформы и ступени ---
        // Низкие плиточные «острова» чуть выше воды по бокам прохода:
        // в референсах дно не ровное, а с уступами и мелководьем.
        // Без коллайдеров — геймплей и перенос тумбы не трогаем.
        var plat = new[]
        {
            new Vector3(-11f, 0f, -9.5f), new Vector3(-2f, 0f, 9.5f),
            new Vector3(5f, 0f, -9.5f), new Vector3(-14f, 0f, 9.5f),
        };
        for (var i = 0; i < plat.Length; i++)
        {
            Greybox.BoxMat(p, "PoolPlatform" + i,
                new Vector3(plat[i].x, 0.10f, plat[i].z),
                new Vector3(6f, 0.36f, 2.6f), tile, false);
            Greybox.BoxMat(p, "PoolPlatformStep" + i,
                new Vector3(plat[i].x, 0.02f, plat[i].z + (plat[i].z > 0f ? -1.9f : 1.9f)),
                new Vector3(6f, 0.20f, 1.2f), tile, false);
        }

        // --- Тёмный проход к восточному выходу ---
        // Две плиточные перегородки и низкий потолок собирают «тоннель»,
        // в конце которого светится проём. Проход 9 м — тумба проходит.
        var corridorStart = 10f;
        var corridorLen = hx - corridorStart - 0.2f;
        var corridorH = height * 0.78f;
        for (var i = 0; i < 2; i++)
        {
            var z = (i == 0 ? -1f : 1f) * 4.6f;
            Greybox.BoxMat(p, "PoolCorridorWall" + i,
                new Vector3(corridorStart + corridorLen * 0.5f, corridorH * 0.5f, z),
                new Vector3(corridorLen, corridorH, 0.3f), tile);
        }
        Greybox.BoxMat(p, "PoolCorridorCeiling",
            new Vector3(corridorStart + corridorLen * 0.5f, corridorH + 0.1f, 0f),
            new Vector3(corridorLen, 0.2f, 9.5f),
            Greybox.Mat(new Color(0.07f, 0.09f, 0.08f)), false);

        // --- Световые фонари потолка и окна ---
        // В референсах свет дневной, сверху и сбоку: яркие проёмы в потолке
        // и высокие окна в стенах. Эмиссивные панели + точки света ниже.
        var skyCol = backrooms ? new Color(0.92f, 1f, 0.82f) : new Color(0.85f, 1f, 0.98f);
        var skyXs = new[] { -12f, -4f, 4f };
        for (var i = 0; i < skyXs.Length; i++)
        {
            Greybox.Glow(p, "PoolSkylight" + i,
                new Vector3(skyXs[i], height - 0.04f, 0f),
                new Vector3(5.5f, 0.06f, 3.4f), skyCol, 0.18f);
            Greybox.BoxMat(p, "PoolSkylightFrame" + i,
                new Vector3(skyXs[i], height - 0.10f, 0f),
                new Vector3(6.1f, 0.12f, 0.35f), tile, false);
        }
        for (var side = 0; side < 2; side++)
        {
            var sgn = side == 0 ? -1f : 1f;
            for (var i = 0; i < skyXs.Length; i++)
                Greybox.Glow(p, "PoolWindow" + side + "_" + i,
                    new Vector3(skyXs[i] + 2f, 2.1f, sgn * (hz - 0.07f)),
                    new Vector3(1.7f, 3.6f, 0.05f),
                    backrooms ? new Color(1f, 0.94f, 0.72f) : new Color(0.92f, 1f, 0.96f),
                    0.13f);
        }

        // --- Тёплые полосы света на плитке ---
        // Источники света в комнатах гасит TuneRoomLights, поэтому «зайчики»
        // сделаны эмиссивными панелями — они дают нужные пятна и не требуют
        // дополнительных карт теней на телефоне.
        for (var i = 0; i < 3; i++)
        {
            var wx = Mathf.Lerp(-hx + 4f, hx - 5f, i / 2f);
            var warm = new Color(1f, 0.86f, 0.58f);
            Greybox.Glow(p, "WarmPatchS" + i,
                new Vector3(wx, height * 0.56f, -hz + 0.1f),
                new Vector3(3.2f, 1.2f, 0.04f), warm, 0.12f);
            Greybox.Glow(p, "WarmPatchN" + i,
                new Vector3(wx, height * 0.56f, hz - 0.1f),
                new Vector3(3.2f, 1.2f, 0.04f), warm, 0.12f);
        }
        // И полосы внутри тоннеля — они ведут взгляд к выходу.
        Greybox.Glow(p, "WarmPatchTunnel",
            new Vector3(hx - 1.2f, height * 0.5f, 0f),
            new Vector3(0.04f, 1.4f, 3.2f), new Color(1f, 0.82f, 0.5f), 0.3f);

        // --- Вода на ВСЁМ полу ---
        // Тонкий слой с рябью и отражением: сквозь него читается плитка,
        // а колонны дают изломанные тени, как на референсе.
        var waterMat = backrooms
            ? WaterMaterial(new Color(0.025f, 0.26f, 0.17f, 0.62f), new Color(0.005f, 0.045f, 0.03f))
            : WaterMaterial(new Color(0.02f, 0.28f, 0.22f, 0.60f), new Color(0.005f, 0.055f, 0.04f));
        // Вода — только визуал, без игровых эффектов: материал задаём сами
        // (WaterMaterial выше), компонент с собственным материалом сюда не
        // вешаем, иначе вода превращалась в чёрно-белые полосы.
        Greybox.BoxMat(p, "PoolWater", new Vector3(0f, 0.09f, 0f),
            new Vector3(hx * 2f - 0.2f, 0.18f, hz * 2f - 0.2f), waterMat, false);

        // --- Свет зала ---
        // Имена начинаются с PoolWarm — TuneRoomLights НЕ гасит такие источники
        // (обычные лампы декора он выключает). Тёплые точки по длинной оси
        // заливают колонны и плитку, зелёные снизу подсвечивают воду.
        for (var i = 0; i < 4; i++)
        {
            var lx = Mathf.Lerp(-hx + 4f, hx - 6f, i / 3f);
            Greybox.PointLight(p, "PoolWarm" + i, new Vector3(lx, height * 0.78f, 0f),
                backrooms ? new Color(1f, 0.92f, 0.70f) : new Color(0.84f, 0.99f, 0.96f),
                2.3f, 28f, false, 0f, 0f);
        }
        Greybox.PointLight(p, "PoolWarmGreenS", new Vector3(0f, 1.1f, -hz * 0.5f),
            new Color(0.38f, 1f, 0.72f), 1.2f, 20f, false, 0f, 0f);
        Greybox.PointLight(p, "PoolWarmGreenN", new Vector3(0f, 1.1f, hz * 0.5f),
            new Color(0.38f, 1f, 0.72f), 1.2f, 20f, false, 0f, 0f);
    }

    /// Колонна в кафеле: цилиндр с тем же рисунком, что и стены/пол.
    private static void TiledColumn(Transform p, string name, float x, float z,
        float radius, float height, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(p, false);
        go.transform.position = new Vector3(x, height * 0.5f, z);
        go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        var r = go.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = mat;
    }

    /// Дробная часть для детерминированного «случайного» разброса без Random.
    private static float Frac(float v) { return v - Mathf.Floor(v); }

    /// Спасательный круг на стене: тор, повешенный на гвоздь.
    private static void Ring(Transform p, Vector3 pos, bool backrooms)
    {
        var root = new GameObject("LifeRing").transform;
        root.SetParent(p, false);
        root.position = pos;

        const int segs = 12;
        var radius = 0.42f;
        var tube = 0.11f;
        var white = Greybox.Mat(new Color(0.93f, 0.93f, 0.90f));
        var red = Greybox.Mat(backrooms
            ? new Color(0.62f, 0.42f, 0.10f)
            : new Color(0.78f, 0.16f, 0.12f));

        for (var i = 0; i < segs; i++)
        {
            var a = i / (float)segs * Mathf.PI * 2f;
            var chunk = Greybox.BoxMat(root, "RingSeg" + i,
                new Vector3(0f, Mathf.Cos(a) * radius, Mathf.Sin(a) * radius),
                new Vector3(tube, radius * 0.62f, tube), (i % 3 == 0) ? red : white, false);
            chunk.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(
                Mathf.Cos(a), Mathf.Sin(a)) * Mathf.Rad2Deg + 90f, 0f, 0f);
        }
    }

    /// Материал воды. Используем PS2Liquid: он даёт рябь и полупрозрачность
    /// без буфера глубины, поэтому работает и на телефоне.
    private static Material WaterMaterial(Color tint, Color emission)
    {
        var shader = Shader.Find("Backrooms/PS2Liquid");
        var template = Resources.Load<Material>("PS2Liquid");
        if (template != null && template.shader != null) shader = template.shader;
        if (shader == null) shader = Greybox.StdShader();

        var m = new Material(shader);
        m.color = tint;
        if (m.HasProperty("_WaveScale")) m.SetFloat("_WaveScale", 1.6f);
        if (m.HasProperty("_WaveSpeed")) m.SetFloat("_WaveSpeed", 0.16f);
        if (m.HasProperty("_WaveStrength")) m.SetFloat("_WaveStrength", 0.13f);
        if (m.HasProperty("_Specular")) m.SetFloat("_Specular", 0.1f);
        if (m.HasProperty("_ReflectionStrength")) m.SetFloat("_ReflectionStrength", 0.12f);
        if (m.HasProperty("_FresnelPower")) m.SetFloat("_FresnelPower", 2.4f);
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
        return m;
    }

    /// Свет в зале плана: пара ламп по осям, чтобы длинный зал не оставался
    /// тёмным в дальнем конце (одна лампа в центре до краёв не достаёт).
    private static void Lamps(Transform p, float height, float x0, float x1, float z)
    {
        var col = new Color(1f, 0.9f, 0.68f);
        var steps = 3;
        for (var i = 0; i < steps; i++)
        {
            var t = steps == 1 ? 0.5f : i / (float)(steps - 1);
            var x = Mathf.Lerp(x0, x1, t);
            Greybox.Glow(p, "PlanLamp", new Vector3(x, height - 0.06f, z),
                new Vector3(1.0f, 0.05f, 1.0f), col, 2.0f);
            Greybox.PointLight(p, "PlanLight", new Vector3(x, height - 0.7f, z),
                col, 1.5f, 14f, false, 0f, 0f);
        }
    }

    // --- Профили обстановки -------------------------------------------------

    /// Обычная комната 10×10: немного хлама по углам.
    ///
    /// Стол, стул и коробки убраны: их «модели» игрок просил не ставить.
    private static void Square(Transform p, Props.Rand rnd, float hx, float hz, float height,
        bool backrooms, int variant)
    {
        // Комната 1: у северной стены — большой шкаф из импортированной
        // модели (Resources/Models/wardrobe). Выход в 1-й комнате западный,
        // спавн по центру — северная стена свободна и хорошо видна.
        if (variant == 0)
            Props.AddWardrobe(p, new Vector3(-3.2f, 0f, hz - 0.65f), 180f, 2.2f);

        // Стеллаж у стены (прижат к одной из боковых стен).
        if (rnd.Next() < 0.5f)
        {
            var x = rnd.Next() < 0.5f ? -hx + 0.3f : hx - 0.3f;
            var z = rnd.Range(-hz + 2f, hz - 2f);
            if (FreeSpot(x, z, hx, hz))
                Props.AddShelf(p, new Vector3(x, 0f, z), x < 0f ? 90f : -90f,
                    rnd.Range(1.6f, 2.4f), rnd.Range(1.2f, 1.8f));
        }

        Clutter(p, rnd, hx, hz, height);
    }

    /// Ищет свободное место внутри комнаты с отступом от стен. Перебираем
    /// несколько попыток — этого достаточно, чтобы обойти спавн, тумбы и выход.
    private static bool FindSpot(Props.Rand rnd, float hx, float hz, float margin, out Vector3 pos)
    {
        pos = Vector3.zero;
        for (var attempt = 0; attempt < 24; attempt++)
        {
            var x = rnd.Range(-hx + margin, hx - margin);
            var z = rnd.Range(-hz + margin, hz - margin);
            if (!FreeSpot(x, z, hx, hz)) continue;
            pos = new Vector3(x, 0f, z);
            return true;
        }
        return false;
    }

    /// Коридор 4×26: трубы под потолком, решётки, немного хлама у стен.
    private static void Corridor(Transform p, Props.Rand rnd, float hx, float hz, float height,
        bool backrooms)
    {
        // Трубы вдоль обеих стен: сразу задают перспективу коридора.
        var pipeY = height - 0.35f;
        Props.AddPipe(p, -hx + 0.35f, pipeY, -hz + 0.5f, hz - 0.5f, 0.11f);
        Props.AddPipe(p, hx - 0.35f, pipeY - 0.22f, -hz + 0.5f, hz - 0.5f, 0.08f);

        // Хлам у стен убран (коробки). Центр коридора и так свободен.

        // Светильники в корпусах по длине коридора.
        var lamps = Mathf.Max(1, Mathf.FloorToInt(hz / 6f));
        for (var i = 0; i < lamps; i++)
        {
            var z = Mathf.Lerp(-hz + 3f, hz - 3f, lamps == 1 ? 0.5f : i / (float)(lamps - 1));
            Props.AddLampHousing(p, new Vector3(0f, height - 0.06f, z), 0.9f);
        }

        Clutter(p, rnd, hx, hz, height);
    }

    /// Огромный зал 40×40: сетка колонн, дальше — «офисный» хлам островками.
    private static void Huge(Transform p, Props.Rand rnd, float hx, float hz, float height,
        bool backrooms, int variant)
    {
        // Колонны сеткой: дают масштаб и контактные тени. Ставим с шагом ~13 м,
        // пропуская центр (там ходят) и зону выхода.
        var step = hx * 0.62f;
        for (var ix = -1; ix <= 1; ix++)
        {
            for (var iz = -1; iz <= 1; iz++)
            {
                if (ix == 0 && iz == 0) continue;               // центр свободен
                var x = ix * step;
                var z = iz * step;
                if (!FreeSpot(x, z, hx, hz)) continue;
                Props.AddPillar(p, new Vector3(x, 0f, z), height - 0.1f, 0.55f);
                Props.AddLampHousing(p, new Vector3(x, height - 0.06f, z), 1.0f);
            }
        }

        // Островки обстановки: только стеллажи. Столы, стулья и коробки
        // убраны по просьбе игрока.
        var islands = rnd.RangeInt(3, 5);
        for (var i = 0; i < islands; i++)
        {
            var a = rnd.Range(0f, Mathf.PI * 2f);
            var r = rnd.Range(hx * 0.35f, hx * 0.8f);
            var x = Mathf.Cos(a) * r;
            var z = Mathf.Sin(a) * r;
            if (!FreeSpot(x, z, hx, hz)) continue;

            var yaw = rnd.Range(0f, 360f);
            Props.AddShelf(p, new Vector3(x - 1.8f, 0f, z - 1.2f), yaw + 90f, rnd.Range(1.8f, 2.6f), rnd.Range(1.4f, 2.0f));
        }

        Clutter(p, rnd, hx, hz, height, 2f);
    }

    /// Общее для всех типов: лужи, разводы, мусор, решётки.
    private static void Clutter(Transform p, Props.Rand rnd, float hx, float hz, float height,
        float density = 1f)
    {
        var puddles = Mathf.RoundToInt(rnd.Range(2f, 5f) * density);
        for (var i = 0; i < puddles; i++)
            Props.AddPuddle(p, rnd.Range(-hx + 1f, hx - 1f), rnd.Range(-hz + 1f, hz - 1f),
                rnd.Range(1.1f, 2.6f), rnd.Range(0f, 360f));

        // Разводы на стенах убраны: на белой штукатурке и жёлтых обоях они
        // читались не как грязь, а как тёмные квадраты, наклеенные на стену.
        // Решётки на стенах тоже убраны по просьбе игрока.

        var debris = Mathf.RoundToInt(rnd.Range(3f, 6f) * density);
        for (var i = 0; i < debris; i++)
            Props.AddDebris(p, rnd.Range(-hx + 0.8f, hx - 0.8f), rnd.Range(-hz + 0.8f, hz - 0.8f), rnd.Next());
    }

    /// Смещение вдоль стены с учётом габаритов предмета.
    ///
    /// Раньше тут было `t * hx * 1.5`, и при t = 0.75 пятно оказывалось на
    /// 1.125 * hx — то есть за стеной. В зале 40×40 это выглядело как
    /// парящие в воздухе панели.
    private static float Along(float t, float half, float itemWidth)
    {
        var limit = Mathf.Max(0f, half - itemWidth * 0.5f - 0.1f);
        return Mathf.Clamp(t, -1f, 1f) * limit;
    }

    /// Свободно ли место: не в центре (там ходят), не у выхода/спавна и не в
    /// точках, где появляются тумбы.
    ///
    /// Точки тумб обязательно исключать: они физические тела, и статичная
    /// коробка, появившаяся в той же точке, вытолкнет тумбу в момент старта.
    private static bool FreeSpot(float x, float z, float hx, float hz)
    {
        // Спавн игрока (примерно 0,3) и точка выхода у западной стены.
        if (new Vector2(x, z - 3f).magnitude < 2.6f) return false;
        if (new Vector2(x - (-hx + 0.4f), z).magnitude < 2.6f) return false;

        // Точки появления тумб: обычная комната и коридор.
        if (new Vector2(x - 2.5f, z - 3f).magnitude < 1.8f) return false;
        if (new Vector2(x - 3.8f, z - 1.9f).magnitude < 1.8f) return false;
        if (new Vector2(x - 0.6f, z - 6f).magnitude < 1.8f) return false;

        // Шип в коридоре.
        if (new Vector2(x, z + 1.5f).magnitude < 1.6f) return false;

        // Не загораживаем проход к выходу по оси X на уровне середины.
        if (Mathf.Abs(z) < 1.6f && Mathf.Abs(x) < hx - 0.5f) return false;

        // Центр комнаты держим пустым: игрок ставит тумбу, осматривается и
        // ходит туда-обратно, а мебель посреди комнаты мешает и читается
        // как «хрень в центре». Радиус растёт с комнатой, но не настолько,
        // чтобы вытеснить обстановку из маленьких комнат целиком.
        var clear = Mathf.Min(3.6f, Mathf.Min(hx, hz) * 0.45f);
        if (new Vector2(x, z).magnitude < clear) return false;

        return true;
    }
}
