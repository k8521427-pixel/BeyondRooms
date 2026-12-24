using UnityEngine;

/// Строит комнаты кодом из стандартных кубов.
///
/// Все «пары» комнат строятся в ОДНИХ И ТЕХ ЖЕ координатах (центр в нуле):
/// бэкрумс и «реальная» комната — два наложенных мира. Активна всегда ровно
/// одна комната пары. Поэтому переключение и копирование блоков не требуют
/// никаких преобразований координат: игрок остаётся на месте, а копия встаёт
/// ровно в те же X/Z (и Y), что и оригинал.
///
/// Вход-дверь в комнате убран совсем: комната замкнута, а единственный путь
/// дальше — высокий проём-выход в западной стене.
public static class RoomBuilder
{
    public const float Size = 10f;          // сторона комнаты 1-4 в метрах
    public const float HugeSize = 40f;      // сторона комнат 5-10 (огромные)

    /// Толщина плиты пола. См. комментарий в Build: тонкий пол «протыкается»
    /// на просевшем кадре, и солвер выталкивает игрока вниз.
    public const float FloorThickness = 12f;
    public const float RealHeight = 5.5f;    // обычная комната — потолок как в бэкрумсе
    public const float BackHeight = 5.5f;    // бэкрумс — высота потолка
    public const float WallThickness = 0.2f;
    public const float Half = Size * 0.5f;

    // Как делится яркость лампы комнаты между прожектором (тень, пол) и
    // omni-источником (стены). Раньше всё уходило в прожектор, и стены выше
    // лампы не освещались вообще. Сумма подобрана близкой к прежней яркости
    // пола: 0.6 + 0.5 = 1.1 от прежней мощности лампы.
    //
    // WallShare держим маленьким, а range omni растягиваем в 1.6 раза
    // (см. TuneRoomLights): точечный свет с квадратичным затуханием на стене
    // рисует круглое пятно — чем ближе к лампе, тем ярче. Слабый свет на
    // большой дальности затухает плавно и пятно не читается.
    public const float SpotShare = 0.6f;
    public const float WallShare = 0.25f;

    // ВЫХОД — проём в западной стене бэкрумса, высоко над полом.
    // Высота подбирается под стадию: где-то нужен один блок, где-то два.
    public const float ExitZHalf = 1.4f;              // половина ширины проёма (2.8 м)

    public const float ExitRadius = 1.5f;

    /// Габариты комнаты. Обычная комната — квадрат 10×10, но некоторые
    /// стадии (например, третья) строятся как длинный узкий коридор.
    /// Всё, что зависит от формы комнаты (пол, стены, выход, отметка
    /// прохождения), считается отсюда, а не от константы Size.
    public struct Layout
    {
        public float HalfX;                 // половина ширины (по X)
        public float HalfZ;                 // половина длины (по Z)
        public bool Corridor;

        /// Спавн игрока в этой комнате (в локальных координатах комнаты).
        /// Для обычных комнат считается автоматически, для авторских — задаётся.
        public bool CustomSpawn;
        public float SpawnX;
        public float SpawnZ;
        public float SpawnYaw;

        /// Выход в восточной стене вместо западной (авторские уровни).
        public bool ExitEast;

        /// Полуразмер чаши бассейна по X и Z. Ноль — бассейна в комнате нет.
        /// Пол режется только там, где есть чаша: иначе посреди зала была бы
        /// дыра.
        public float PoolHalfX;
        public float PoolHalfZ;

        /// Глубина чаши от уровня пола (м).
        public float PoolDepth;

        /// Есть ли в комнате бассейн.
        public bool HasPool { get { return PoolHalfX > 0f && PoolHalfZ > 0f; } }

        /// Длина стены вдоль Z с учётом толщины.
        public float LengthZ { get { return HalfZ * 2f + WallThickness * 2f; } }

        /// Длина стены вдоль X с учётом толщины.
        public float LengthX { get { return HalfX * 2f + WallThickness * 2f; } }

        /// Куда встать блоку, чтобы копия оказалась вплотную к стене под
        /// выходом (как в квадратной комнате: 0.4 м от стены выхода).
        public Vector3 ExitGoal
        {
            get { return ExitEast
                ? new Vector3(HalfX - 0.4f, 0f, 0f)
                : new Vector3(0.4f - HalfX, 0f, 0f); }
        }

        /// Отметка X, за которой стадия считается пройденной: игрок должен
        /// дойти до конца тамбура за проёмом.
        public float AdvanceX
        {
            get
            {
                var inner = ExitEast ? HalfX + WallThickness + 1.3f
                                     : -(HalfX + WallThickness) - 1.3f;
                return inner;
            }
        }
    }

    /// Габаритная комната 10×10 — комнаты 1, 2 и 4.
    public static Layout SquareLayout()
    {
        return new Layout { HalfX = Size * 0.5f, HalfZ = Size * 0.5f, Corridor = false };
    }

    /// Огромная комната 40×40 — комнаты с 5-й по 10-ю.
    public static Layout HugeLayout()
    {
        return new Layout { HalfX = HugeSize * 0.5f, HalfZ = HugeSize * 0.5f, Corridor = false };
    }

    /// Длинный коридор 4×26 — третья комната.
    public static Layout CorridorLayout()
    {
        return new Layout { HalfX = 2.0f, HalfZ = 13.0f, Corridor = true };
    }

    /// Габариты комнаты по её номеру (0..9):
    ///   0,1 — обычные 10×10;  2 — авторская (лабиринт, план сверху);
    ///   3 — авторская (колоннада, план снизу);
    ///   4 — спираль;  5 — «двор» (план для 6-й комнаты);
    ///   6 — зал с наклонными панелями (план 7-й);
    ///   7 — «змейка» (план 8-й);  8,9 — огромные 40×40;  10 — бассейн.
    public static Layout LayoutFor(int variant)
    {
        var v = ((variant % StageCount) + StageCount) % StageCount;
        if (v == 2) return LabyrinthLayout();
        if (v == 3) return ColonnadeLayout();
        if (v == 4) return SpiralLayout();
        if (v == 5) return CourtLayout();
        if (v == 6) return BlocksLayout();
        if (v == 7) return SnakeLayout();
        if (v == 8) return Level9Layout();
        if (v == 10) return PoolLayout();
        return v >= 8 ? HugeLayout() : SquareLayout();
    }

    // Общие габариты трёх залов по планам игрока: 44 м по X и 18 м по Z.
    // Чертежи нарисованы в одном масштабе, поэтому все три комнаты одинаковы
    // по размеру и различаются только расстановкой перегородок.
    public const float PlanHalfX = 22f;
    public const float PlanHalfZ = 9f;

    /// Комната 6 — «двор»: открытый зал, по углам четыре Г-образных выступа,
    /// в центре крупный квадрат-блок, вокруг — редко расставленные пилоны.
    public static Layout CourtLayout()
    {
        return new Layout
        {
            HalfX = PlanHalfX,
            HalfZ = PlanHalfZ,
            Corridor = false,
            ExitEast = true,               // вход слева, выход справа
            CustomSpawn = true,
            SpawnX = -20f,
            SpawnZ = 0f,
            SpawnYaw = 90f,
        };
    }

    /// Комната 7 — тот же зал, но правая половина забита панелями под углом:
    /// проход петляет между наклонными перегородками.
    public static Layout BlocksLayout()
    {
        return new Layout
        {
            HalfX = PlanHalfX,
            HalfZ = PlanHalfZ,
            Corridor = false,
            ExitEast = true,
            CustomSpawn = true,
            SpawnX = -20f,
            SpawnZ = -2.5f,                // у западной стены есть проём только здесь
            SpawnYaw = 90f,
        };
    }

    /// Комната 8 — «змейка»: периметр и Г-образные перегородки образуют
    /// коридор от входа внизу по центру к выходу справа вверху.
    public static Layout SnakeLayout()
    {
        return new Layout
        {
            HalfX = PlanHalfX,
            HalfZ = PlanHalfZ,
            Corridor = false,
            ExitEast = true,
            CustomSpawn = true,
            SpawnX = -7f,                  // вход внизу по центру
            SpawnZ = -8.4f,                // с отступом от нижней перегородки
            SpawnYaw = 0f,                 // смотрим на север, вглубь змейки
        };
    }

    /// Комната 11 — «бассейн»: зал с чашей воды по центру. Выход на восток,
    /// спавн слева у западной стены, путь идёт вдоль длинных сторон чаши.
    ///
    /// Это единственная комната с вырезом в полу: чаша опускается на
    /// PoolDepth, и дно комнаты обходит её прямоугольником.
    public static Layout PoolLayout()
    {
        return new Layout
        {
            HalfX = 20f,
            HalfZ = 14f,
            Corridor = false,
            ExitEast = true,
            CustomSpawn = true,
            SpawnX = -17f,
            SpawnZ = 0f,
            SpawnYaw = 90f,

            PoolHalfX = 9f,
            PoolHalfZ = 6f,
            PoolDepth = 1.8f,
        };
    }

    /// Комната 9 — по схеме игрока (план сверху): старт в маленькой комнате
    /// внизу, выход наверху, трещина слева-центр, маленькая комната с дверью
    /// слева, тумбы сверху-слева и справа, центральная комната со столами.
    /// В координатах игры «верх схемы» — восток (+X, там выход), «лево
    /// схемы» — юг (-Z): так выход остаётся в восточной стене, как умеет
    /// механика, а план читается тем же при камере сверху.
    public static Layout Level9Layout()
    {
        return new Layout
        {
            HalfX = 20f,
            HalfZ = 13f,
            Corridor = false,
            ExitEast = true,
            CustomSpawn = true,
            SpawnX = -17.5f,               // стартовая комната внизу схемы
            SpawnZ = -3f,
            SpawnYaw = 90f,                // смотрим на восток, к выходу
        };
    }

    /// Материал стен РЕАЛЬНОЙ комнаты: белая штукатурка (stucco).
    ///
    /// Один источник правды для стен комнат, перегородок лабиринта и колец
    /// спирали. Раньше этот материал с тоном был скопирован в трёх местах, и
    /// при правке они разъезжались.
    ///
    /// Тон почти нейтральный, лишь чуть холодный. Прежний материал
    /// (painted_wall) красился сильным синим множителем (0.97, 1.02, 2.0):
    /// он был нужен, чтобы нейтрализовать ЖЁЛТУЮ текстуру painted_wall
    /// (средний цвет ≈139,134,70). Штукатурка уже белая (≈215,211,208), и тот
    /// же множитель сделал бы стены откровенно синими.
    public static Material RealWallMaterial()
    {
        return Greybox.Textured("stucco", 1f, new Color(0.96f, 0.97f, 1.0f));
    }

    /// Материал стен бэкрумса — жёлтые обои. Тоже один источник правды.
    public static Material BackWallMaterial()
    {
        return Greybox.TexturedMatte("wallpaper", 1f, new Color(1.35f, 1.08f, 0.42f));
    }

    /// Обои бэкрумса комнаты 10: жёлто-оливковые стрелки с картинки игрока.
    /// Тайл текстуры — 12 колонок стрелок на 12 рядов, физически 2.52×2.67 м,
    /// поэтому повтор считается от размера конкретной стены: узор не тянется
    /// и не двоится на длинных стенах огромной комнаты.
    public static Material Room10BackWallMaterial(float length, float height)
    {
        var scale = new Vector2(Mathf.Max(0.01f, length) / 2.52f,
                                Mathf.Max(0.01f, height) / 2.67f);
        return Greybox.TexturedMatteScaled("wallpaper_room10", scale, Color.white);
    }

    /// Материал стен зала бассейна: влажная оливково-зелёная штукатурка.
    /// Оттенок взят с референсов — там стены уходят в тёмный мох, особенно
    /// вверху, а не в жёлтый бэкрумс.
    public static Material PoolWallMaterial(bool backrooms)
    {
        // Белая кафельная плитка, как в референсе poolrooms. Лёгкий зелёный
        // оттенок остаётся только в бэкрумсе — от воды и старого жёлтого света.
        return backrooms
            ? Greybox.Textured("pool_tiles", 1f, new Color(0.84f, 0.90f, 0.76f))
            : Greybox.Textured("pool_tiles", 1f, new Color(0.95f, 0.98f, 0.96f));
    }

    /// Перекрашивает уже собранную комнату в набор текстур «эталонного»
    /// третьего уровня: ковролин на полу, плитка на потолке, обои (бэкрумс) /
    /// покрашенная стена (реальность), плитка в тамбуре выхода.
    ///
    /// Нужно потому, что комнаты 1,2,4–10 лежат в сцене, запечённые СТАРЫМИ
    /// материалами (сохранены ассетами Assets/Rooms/Materials). Здесь мы
    /// приводим их к единому виду, не пересобирая сцену.
    public static void ReskinRoom(Transform room, bool backrooms, int stageIndex = -1)
    {
        if (room == null) return;

        var floorMat = Greybox.Textured("carpet", 1f);
        var ceilMat = Greybox.Textured("ceiling_tiles", 1f);
        var wallMat = backrooms ? BackWallMaterial() : RealWallMaterial();
        var exitMat = Greybox.Textured("pool_tiles", 1f, Color.white);

        // Зал бассейна — не бэкрумс: в обеих версиях комнаты он выглядит как
        // бассейн из референсов. Стены влажные оливково-зелёные, пол — светлая
        // плитка вместо ковролина, потолок — тот же плиточный, но холоднее.
        var poolRoom = room.Find("FloorEast") != null;
        if (poolRoom)
        {
            floorMat = Greybox.Textured("pool_tiles", 1f, new Color(0.88f, 0.96f, 0.93f));
            // Потолок светлый плиточный: в референсах poolrooms зал залит
            // дневным светом сверху, тёмная пустота над головой не нужна.
            ceilMat = Greybox.Textured("pool_tiles", 1f, new Color(0.80f, 0.90f, 0.88f));
            wallMat = PoolWallMaterial(backrooms);
        }

        var renderers = room.GetComponentsInChildren<MeshRenderer>(true);
        for (var i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            var n = r.name;
            Material m;
            if (n == "Floor") m = floorMat;
            else if (n == "Ceiling") m = ceilMat;
            else if (n == "ExitFloor" || n == "ExitCeil" || n == "Exit_N" || n == "Exit_S") m = exitMat;
            else if (n == "WallWest" || n == "WallEast" || n == "WallSouth" || n == "WallNorth"
                     || n.StartsWith("West_") || n.StartsWith("East_"))
            {
                // Комната 10, бэкрумс: свои обои со стрелками, повтор от
                // размера стены (куб единичный, масштаб = размер в метрах).
                if (backrooms && stageIndex == 9)
                {
                    var sc = r.transform.lossyScale;
                    m = Room10BackWallMaterial(
                        Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.z)), Mathf.Abs(sc.y));
                }
                else m = wallMat;
            }
            else if (poolRoom && n.StartsWith("Floor")) m = floorMat;
            else continue;

            if (m != null) r.sharedMaterial = m;
        }
    }

    /// Комната 3 — «лабиринт» по верхнему плану игрока: огромный зал 52×44,
    /// разбитый перегородками на девять комнат-сеткой 3×3. Спавн — на
    /// «галочке» у западной стены (смотрим на восток), выход — на «ножницах»
    /// в восточной стене. Путь от спавна к выходу идёт зигзагом через проёмы.
    public static Layout LabyrinthLayout()
    {
        return new Layout
        {
            HalfX = 26f,
            HalfZ = 22f,
            Corridor = false,
            ExitEast = true,               // ножницы — выход справа
            CustomSpawn = true,
            SpawnX = -23f,                  // галочка — спавн слева
            SpawnZ = -4f,
            SpawnYaw = 90f,                 // смотрим на восток, к выходу
        };
    }

    /// Комната 4 — «колоннада» по нижнему плану: прямоугольный зал с сеткой
    /// чёрных квадратов — это колонны (Props.AddPillar). Выход по-старому, в
    /// западной стене, спавн по центру. Зал увеличен в 5 раз (90×70 м).
    public static Layout ColonnadeLayout()
    {
        return new Layout
        {
            HalfX = 45f,
            HalfZ = 35f,
            Corridor = false,
            ExitEast = false,
            CustomSpawn = true,
            SpawnX = 0f,
            SpawnZ = 8f,
            SpawnYaw = 180f,
        };
    }

    /// Комната 5 — «спираль»: зал 60×60 с тремя вложенными квадратными
    /// кольцами-стенами. Игрок стартует в центре и по спирали выбирается
    /// наружу к выходу в восточной стене (проёмы колец сдвинуты по сторонам).
    public static Layout SpiralLayout()
    {
        return new Layout
        {
            HalfX = 30f,
            HalfZ = 30f,
            Corridor = false,
            ExitEast = true,
            CustomSpawn = true,
            SpawnX = 0f,
            SpawnZ = 0f,
            SpawnYaw = 90f,                 // из центра смотрим на восток
        };
    }

    // --- Стадии -------------------------------------------------------------
    // Общие данные для игры и для генератора сцены, чтобы они не расходились.

    public static readonly string[] StageNames =
    {
        "КОМНАТА 1", "КОМНАТА 2", "КОМНАТА 3", "КОМНАТА 4", "КОМНАТА 5",
        "КОМНАТА 6", "КОМНАТА 7", "КОМНАТА 8", "КОМНАТА 9", "КОМНАТА 10",
        "БАССЕЙН"
    };

    /// Низ проёма-выхода. В комнате 2 выход выше — нужно сложить два блока.
    public static readonly float[] StageExitBottoms =
    {
        1.9f, 2.8f, 1.9f, 1.9f, 1.9f, 1.9f, 1.9f, 1.9f, 1.9f, 1.9f, 1.9f
    };

    /// Сколько блоков создавать, если комнаты строятся кодом (без сцены).
    public static readonly int[] StageBlockCounts =
    {
        1, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1
    };

    public const float ExitOpeningHeight = 2.3f;   // высота проёма над низом

    public static int StageCount { get { return StageNames.Length; } }

    // Высота блока, которую игрок может «достать» от вершины блока.
    public const float ReachFromTop = 1.0f;

    // Цвета из задания.
    public static readonly Color BackWall = Hex("C8A84B");
    public static readonly Color BackFloor = Hex("8B7A3A");
    public static readonly Color BackCeil = Hex("A89860");
    public static readonly Color RealWall = Hex("808080");
    public static readonly Color RealFloor = Hex("6B4F2A");
    public static readonly Color RealCeil = Hex("E0E0E0");
    public static readonly Color Dark = new Color(0.09f, 0.09f, 0.08f);

    private static Color Hex(string hex)
    {
        Color c;
        return ColorUtility.TryParseHtmlString("#" + hex, out c) ? c : Color.magenta;
    }

    /// Есть ли у материала реальная текстура, а не только цвет. Учитываем и
    /// normal-карту: белые стены делаются как однородная заливка + рельеф,
    /// и без этого проверка списала бы такой материал в «пустые».
    private static bool HasTex(Material m)
    {
        if (m == null) return false;
        if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null) return true;
        return m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null;
    }

    /// Слегка меняет цвет по номеру комнаты, чтобы десять пар не выглядели
    /// одинаково. Первые четыре значения совпадают со старой формулой — первые
    /// комнаты должны выглядеть ровно как раньше.
    private static Color Tint(Color c, int variant)
    {
        switch (((variant % 10) + 10) % 10)
        {
            case 1: return new Color(c.r * 1.05f, c.g * 0.95f, c.b * 0.88f);
            case 2: return new Color(c.r * 0.88f, c.g * 1.00f, c.b * 0.96f);
            case 3: return new Color(c.r * 0.94f, c.g * 0.94f, c.b * 1.06f);
            case 4: return new Color(c.r * 1.03f, c.g * 0.97f, c.b * 0.94f);
            case 5: return new Color(c.r * 0.95f, c.g * 1.04f, c.b * 0.90f);
            case 6: return new Color(c.r * 1.06f, c.g * 0.93f, c.b * 1.00f);
            case 7: return new Color(c.r * 0.90f, c.g * 0.98f, c.b * 1.05f);
            case 8: return new Color(c.r * 1.00f, c.g * 1.05f, c.b * 0.93f);
            case 9: return new Color(c.r * 0.97f, c.g * 0.91f, c.b * 1.03f);
            default: return c;
        }
    }

    /// Строит комнату пары. backrooms = true — жёлтый бэкрумс с выходом в стене.
    /// exitBottom/exitTop — низ и верх проёма-выхода (в метрах).
    /// Габариты берутся по номеру комнаты: третья — длинный коридор.
    public static Transform Build(bool backrooms, float exitBottom, float exitTop, int variant)
    {
        return Build(backrooms, exitBottom, exitTop, variant, LayoutFor(variant));
    }

    /// То же самое, но с явно заданными габаритами.
    public static Transform Build(bool backrooms, float exitBottom, float exitTop, int variant, Layout lay)
    {
        var root = new GameObject((backrooms ? "Back_" : "Real_") + variant).transform;

        var wall = Tint(backrooms ? BackWall : RealWall, variant);
        var floorCol = Tint(backrooms ? BackFloor : RealFloor, variant);
        var ceilCol = Tint(backrooms ? BackCeil : RealCeil, variant);
        var height = backrooms ? BackHeight : RealHeight;
        var hx = lay.HalfX;
        var hz = lay.HalfZ;
        var lenX = lay.LengthX;
        var lenZ = lay.LengthZ;

        // Текстуры PBR из Resources/Textures. Пол/потолок лишь слегка
        // тонируются по номеру комнаты; стены берутся из общих хелперов —
        // в бэкрумсе жёлтые обои, в реальной комнате белая штукатурка.
        var vTint = Tint(Color.white, variant);
        var floorMat = Greybox.Textured("carpet", 1f, vTint);
        var ceilMat = Greybox.Textured("ceiling_tiles", 1f, vTint);
        var wallMat = backrooms ? BackWallMaterial() : RealWallMaterial();
        var exitMat = Greybox.Textured("pool_tiles", 1f, Color.white);

        // Если текстуры почему-то не нашлись — падаем на прежние цвета.
        if (!HasTex(floorMat)) floorMat = Greybox.Mat(floorCol);
        if (!HasTex(ceilMat)) ceilMat = Greybox.Mat(ceilCol);
        if (!HasTex(wallMat)) wallMat = Greybox.Mat(wall);

        // Метров на один повтор текстуры (UV пересчитываются в метрах).
        const float tileFloor = 2f;
        const float tileWall = 1.6f;
        const float tileCeil = 2f;

        // Пол: толстая плита, верх на y = 0.
        //
        // Толщина здесь не косметика, а защита от провала. Если кадр просел
        // (на телефоне это обычное дело), CharacterController за один шаг
        // успевает проникнуть в плиту. В тонкой плите он оказывается ближе к
        // нижней грани, и солвер выталкивает его ВНИЗ — игрок проваливается
        // сквозь пол или застревает наполовину в нём. Поэтому делаем плиту
        // толщиной FloorThickness: тогда точка входа всегда ближе к верхней
        // грани и выталкивание идёт наверх, на поверхность.
        var floor = lay.HasPool
            ? BuildPoolFloor(root, lay, floorMat, tileFloor)
            : Greybox.BoxMat(root, "Floor", new Vector3(0f, -FloorThickness * 0.5f, 0f),
                new Vector3(lenX, FloorThickness, lenZ), floorMat);
        if (!lay.HasPool) Greybox.ApplyBoxUV(floor, tileFloor);

        // Потолок.
        var ceil = Greybox.BoxMat(root, "Ceiling", new Vector3(0f, height + WallThickness * 0.5f, 0f),
            new Vector3(lenX, WallThickness, lenZ), ceilMat);
        Greybox.ApplyBoxUV(ceil, tileCeil);

        // Стены. Сторона выхода задана комнатой (по умолчанию — западная).
        if (backrooms) BuildExit(root, wallMat, exitMat, height, exitBottom, exitTop, hx, hz, lay.ExitEast);
        else
        {
            // Сплошная стена с выбранной стороны (без проёма).
            var sx = lay.ExitEast ? hx + WallThickness * 0.5f : -hx - WallThickness * 0.5f;
            var w = Greybox.BoxMat(root, lay.ExitEast ? "WallEast" : "WallWest",
                new Vector3(sx, height * 0.5f, 0f),
                new Vector3(WallThickness, height, lenZ), wallMat);
            Greybox.ApplyBoxUV(w, tileWall);
        }

        // Стена, ПРОТИВОПОЛОЖНАЯ выходу. Выходную сторону уже собрали выше
        // (BuildExit в бэкрумсе или сплошная стена в реальной комнате).
        // Раньше здесь всегда строилась восточная стена: с выходом на восток
        // обе стороны оказывались восточными, а западная пропадала совсем.
        {
            var ox = lay.ExitEast ? -hx - WallThickness * 0.5f : hx + WallThickness * 0.5f;
            var ow = Greybox.BoxMat(root, lay.ExitEast ? "WallWest" : "WallEast",
                new Vector3(ox, height * 0.5f, 0f),
                new Vector3(WallThickness, height, lenZ), wallMat);
            Greybox.ApplyBoxUV(ow, tileWall);
        }

        var ws = Greybox.BoxMat(root, "WallSouth", new Vector3(0f, height * 0.5f, -hz - WallThickness * 0.5f),
            new Vector3(lenX, height, WallThickness), wallMat);
        Greybox.ApplyBoxUV(ws, tileWall);

        // Северная стена сплошная: вход-дверь убран.
        var wn = Greybox.BoxMat(root, "WallNorth", new Vector3(0f, height * 0.5f, hz + WallThickness * 0.5f),
            new Vector3(lenX, height, WallThickness), wallMat);
        Greybox.ApplyBoxUV(wn, tileWall);

        // Свет. Бэкрумс — тёплый «гудящий» флуоресцент с лёгким мерцанием и
        // холодным заполняющим, чтобы тени не были чёрными. Реальная комната —
        // яркий нейтральный свет (она «правильная», резкая).
        var warm = new Color(1f, 0.86f, 0.52f);
        var cool = new Color(0.80f, 0.90f, 1f);
        var main = backrooms ? warm : cool;
        // Бэкрумс был ровно вдвое темнее обычной комнаты (1.15 против 2.4), и
        // это читалось как «свет не доходит». Подтягиваем к сопоставимому
        // уровню: бэкрумс остаётся чуть мрачнее, но не чёрным.
        var power = backrooms ? 1.7f : 2.4f;
        // Мерцание в бэкрумсе убрано: пульсирующая лампа на стенах 40×40
        // читалась как «дышащая» поверхность, а не как настроение. Обычная
        // комната оставляет едва слышное мерцание — там оно не мешает.
        var flicker = backrooms ? 0f : 0.02f;
        var warmShift = 0f;

        // Дальность света — по габаритам комнаты: на 10×10 хватает 15 м,
        // а для огромной 40×40 нужна почти вдвое большая.
        var range = Mathf.Max(15f, hx * 2.4f);

        Greybox.Glow(root, "LampPanel", new Vector3(0f, height - 0.06f, 0f),
            new Vector3(0.8f, 0.05f, 0.8f), main, backrooms ? 2.6f : 3.4f);
        Greybox.PointLight(root, "Lamp", new Vector3(0f, height - 0.6f, 0f),
            main, power * SpotShare, range, true, flicker, warmShift);

        // Вторая лампа в ТОЙ ЖЕ точке, без тени, для стен.
        //
        // Создаётся, потому что комнаты в сцене запечены с ней, но в рантайме
        // выключается (TuneRoomLights): точечный свет с квадратичным затуханием
        // рисует на стене круглое пятно, а ровную засветку стен и потолка даёт
        // ambient — он не зависит от расстояния и не даёт пятен.
        Greybox.PointLight(root, "Lamp_Omni", new Vector3(0f, height - 0.6f, 0f),
            main, power * WallShare, range, false, 0f, 0f);

        // В огромной комнате одной лампы в центре мало: до угла 40×40 почти
        // 28 м. Добавляем по источнику в каждой четверти. Тени им не даём —
        // это была бы вторая карта теней на всю комнату.
        if (hx > 8f)
        {
            var d = hx * 0.5f;
            var corner = power * 0.8f;
            Greybox.PointLight(root, "Lamp_SW", new Vector3(-d, height - 0.6f, -d), main, corner, range, false, flicker, warmShift);
            Greybox.PointLight(root, "Lamp_SE", new Vector3(-d, height - 0.6f, d), main, corner, range, false, flicker, warmShift);
            Greybox.PointLight(root, "Lamp_NW", new Vector3(d, height - 0.6f, -d), main, corner, range, false, flicker, warmShift);
            Greybox.PointLight(root, "Lamp_NE", new Vector3(d, height - 0.6f, d), main, corner, range, false, flicker, warmShift);
        }

        if (backrooms)
        {
            // Заполняющий — имитирует отражение от жёлтых стен, убирает чёрноту.
            // Ставим его в центр на середину высоты: раньше он висел низко
            // (y≈1.2) у южной стены, и внизу стен/на полу получалось яркое пятно.
            Greybox.PointLight(root, "Fill", new Vector3(0f, height * 0.55f, 0f),
                new Color(0.95f, 0.86f, 0.66f), 0.25f, range);
        }

        return root;
    }

    /// Пол зала с вырезом под чашу бассейна: четыре плиты по периметру чаши,
/// плюс отдельное дно на глубине PoolDepth.
    ///
    /// Вырез нужен, потому что чаша глубже пола: сплошная плита просто
    /// перекрыла бы её сверху, и вода оказалась бы замурована. Все плиты
    /// сохраняют полную толщину FloorThickness — это защита от провала
    /// CharacterController на просевшем кадре (см. комментарий у FloorThickness).
    private static GameObject BuildPoolFloor(Transform root, Layout lay, Material floorMat, float tileFloor)
    {
        var px = lay.PoolHalfX;
        var pz = lay.PoolHalfZ;
        var hx = lay.HalfX;
        var hz = lay.HalfZ;
        var y = -FloorThickness * 0.5f;

        // Ширина/длина плит вокруг чаши. Центр комнаты — это центр чаши,
        // поэтому боковые плиты идут от стены до края чаши.
        var sideW = hx - px;
        var frontD = hz - pz;

        // Плиты по краям: возвращаем "главную" (западную) — ThickenFloors
        // и Reskin ищут объект с именем Floor.
        var west = Greybox.BoxMat(root, "Floor", new Vector3(-(px + hx) * 0.5f, y, 0f),
            new Vector3(sideW, FloorThickness, lay.LengthZ), floorMat);
        Greybox.BoxMat(root, "FloorEast", new Vector3((px + hx) * 0.5f, y, 0f),
            new Vector3(sideW, FloorThickness, lay.LengthZ), floorMat);

        // Плиты спереди и сзади — только на ширину чаши.
        Greybox.BoxMat(root, "FloorSouth", new Vector3(0f, y, -(pz + hz) * 0.5f),
            new Vector3(px * 2f, FloorThickness, frontD), floorMat);
        Greybox.BoxMat(root, "FloorNorth", new Vector3(0f, y, (pz + hz) * 0.5f),
            new Vector3(px * 2f, FloorThickness, frontD), floorMat);

        var parts = root.GetComponentsInChildren<MeshRenderer>(false);
        for (var i = 0; i < parts.Length; i++)
        {
            var n = parts[i].name;
            if (n == "Floor" || n == "FloorEast" || n == "FloorSouth" || n == "FloorNorth")
                Greybox.ApplyBoxUV(parts[i].gameObject, tileFloor);
        }

        // Дно чаши. Толщина та же: игрок стоит на нём, и оно должно так же
        // надёжно держать CharacterController.
        var bed = Greybox.BoxMat(root, "PoolBed", new Vector3(0f, -lay.PoolDepth - FloorThickness * 0.5f, 0f),
            new Vector3(px * 2f, FloorThickness, pz * 2f), Greybox.Textured("pool_tiles", 1f, Color.white));
        Greybox.ApplyBoxUV(bed, 2f);

        return west;
    }

    /// Стена с проёмом-выходом с выбранной стороны: снизу подоконник, сверху
    /// перемычка, по бокам два куска стены. За проёмом — короткий освещённый
    /// тамбур. east=true — проём в восточной стене, иначе в западной.
    private static void BuildExit(Transform root, Material wall, Material exitMat, float height,
        float exitBottom, float exitTop, float hx, float hz, bool east)
    {
        // s = -1 (запад) или +1 (восток): отражает всю конструкцию.
        var s = east ? 1f : -1f;
        var x = s * (hx + WallThickness * 0.5f);
        var len = hz * 2f + WallThickness * 2f;
        var outer = hz + WallThickness;
        var tag = east ? "East" : "West";

        const float tileWall = 1.6f;
        const float tileExit = 1.2f;

        Greybox.ApplyBoxUV(Greybox.BoxMat(root, tag + "_Below", new Vector3(x, exitBottom * 0.5f, 0f),
            new Vector3(WallThickness, exitBottom, len), wall), tileWall);
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, tag + "_Above", new Vector3(x, (exitTop + height) * 0.5f, 0f),
            new Vector3(WallThickness, height - exitTop, len), wall), tileWall);
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, tag + "_N", new Vector3(x, (exitBottom + exitTop) * 0.5f, (ExitZHalf + outer) * 0.5f),
            new Vector3(WallThickness, exitTop - exitBottom, outer - ExitZHalf), wall), tileWall);
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, tag + "_S", new Vector3(x, (exitBottom + exitTop) * 0.5f, (-ExitZHalf - outer) * 0.5f),
            new Vector3(WallThickness, exitTop - exitBottom, outer - ExitZHalf), wall), tileWall);

        // Тамбур за проёмом: пол на высоте проёма, потолок, бока и торец.
        var x0 = s * (hx + WallThickness);
        var x1 = x0 + s * 3.0f;
        var cx = (x0 + x1) * 0.5f;
        var depth = System.Math.Abs(x0 - x1);
        // Полуразмер тамбура по Z: чуть шире самого проёма, чтобы стык был
        // герметичным. (hz — половина длины комнаты, её не путаем.)
        var vest = ExitZHalf + WallThickness;
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, "ExitFloor", new Vector3(cx, exitBottom - FloorThickness * 0.5f, 0f),
            new Vector3(depth, FloorThickness, vest * 2f), exitMat), tileExit);
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, "ExitCeil", new Vector3(cx, exitTop + WallThickness * 0.5f, 0f),
            new Vector3(depth, WallThickness, vest * 2f), exitMat), tileExit);
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, "Exit_N", new Vector3(cx, (exitBottom + exitTop) * 0.5f, vest),
            new Vector3(depth, exitTop - exitBottom, WallThickness), exitMat), tileExit);
        Greybox.ApplyBoxUV(Greybox.BoxMat(root, "Exit_S", new Vector3(cx, (exitBottom + exitTop) * 0.5f, -vest),
            new Vector3(depth, exitTop - exitBottom, WallThickness), exitMat), tileExit);
        Greybox.Glow(root, "Exit_End", new Vector3(x1, (exitBottom + exitTop) * 0.5f, 0f),
            new Vector3(WallThickness, exitTop - exitBottom, vest * 2f),
            new Color(1f, 1f, 0.92f), 1.6f);
        Greybox.PointLight(root, "ExitLamp", new Vector3(x0 + s * 0.6f, (exitBottom + exitTop) * 0.5f, 0f),
            new Color(1f, 1f, 0.9f), 1.7f, 6f);
    }
}
