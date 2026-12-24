using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// Редактор своей карты (кнопка «РЕДАКТОР» сбоку 3D-меню).
///
/// Отдельная комната-«песочница» в стороне от уровней (высота +120):
/// летаешь камерой (джойстик слева, ВВЕРХ/ВНИЗ справа, свайп — обзор),
/// тапом по полу/стене ставишь выбранный в нижней палитре предмет по сетке
/// 1 м: стена, пол, шкаф, доска, трещина, свет. Сверху «Сохранить»,
/// «Играть» (пешком по своей карте) и «Выход» в меню.
///
/// Карта сохраняется в PlayerPrefs + файл в persistentDataPath и
/// подгружается при следующем входе. Первый вход — стартовая карта как
/// на концепте, её тоже можно перестраивать и стирать.
///
/// Камера игрока на время редактора отцепляется от головы (как в
/// TitleRoom3D), игрок заморожен, мобильный ввод игры выключен через
/// PauseMenuController.IsPaused. В режиме «Играть» камера возвращается
/// игроку, а он телепортируется внутрь своей карты.
public class MapEditor : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    /// Прогулка по своей карте («Играть»): здесь игровые мобильные
    /// кнопки нужны, в отличие от режима редактирования.
    public static bool IsPlaying { get; private set; }

    private System.Action _onExit;

    private static readonly Vector3 Origin = new Vector3(0f, 120f, 0f);
    private const float Half = 8f;          // комната 16x16 м
    private const float WallH = 3.2f;
    private const string SaveKey = "custom_map_v1";

    private static readonly string[] Types =
        { "wall", "floor", "cabinet", "board", "crack", "light" };
    private static readonly string[] Captions =
        { "Стена", "Пол", "Шкаф", "Доска", "Трещина", "Свет" };
    private static readonly Color[] IconColors =
    {
        new Color(0.85f, 0.78f, 0.42f), new Color(0.45f, 0.28f, 0.18f),
        new Color(0.35f, 0.22f, 0.13f), new Color(0.55f, 0.38f, 0.22f),
        new Color(0.30f, 0.65f, 1f),    new Color(0.96f, 0.97f, 0.90f),
    };

    private class Placed
    {
        public string Type;
        public Vector3 Pos;      // локально от Origin
        public float RotY;
        public GameObject Go;
    }

    [System.Serializable]
    private class ItemData
    {
        public string t;
        public float x, y, z, r;
    }

    [System.Serializable]
    private class SaveData
    {
        public int version = 1;
        public string name = "custom-map";
        public List<ItemData> items = new List<ItemData>();
    }

    private GameObject _root;
    private Transform _itemsRoot;
    private readonly List<Placed> _items = new List<Placed>();
    private bool _built;
    private bool _playing;
    private int _selected;
    private bool _erase;

    // Камера и игрок.
    private Camera _cam;
    private Transform _camParent;
    private float _camFov;
    private GameObject _flashlight;
    private Vector3 _flyPos;
    private float _yaw = 42f;
    private float _pitch = 16f;

    // UI.
    private Canvas _canvas;
    private GameObject _editUi;
    private GameObject _playUi;
    private Image[] _slotFrames;
    private Text _eraseLabel;
    private Image _eraseBg;
    private Text _toast;
    private float _toastUntil;
    private GameObject _jsonPanel;
    private InputField _jsonInput;
    private Text _jsonTitle;
    private RectTransform _joyKnob;
    private Vector2 _joyVec;
    private int _joyFinger = -999;
    private int _upFinger = -999;
    private int _downFinger = -999;
    private bool _upHeld, _downHeld;
    private GameObject _ghost;

    // Указатели обзора/тапа: id -> старт и время.
    private class Ptr
    {
        public Vector2 Start, Last;
        public float At;
        public bool Moved;
    }
    private readonly Dictionary<int, Ptr> _ptrs = new Dictionary<int, Ptr>();

    // --- Открытие / закрытие -------------------------------------------------

    public void Open(System.Action onExit)
    {
        _onExit = onExit;
        if (!_built) BuildWorld();
        _root.SetActive(true);
        IsOpen = true;
        _playing = false; IsPlaying = false;
        _erase = false;
        RefreshErase();
        Select(0);
        PauseMenuController.IsPaused = true;
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        var b = GameBootstrap.I;
        if (b != null && b.Player != null) b.Player.Freeze();

        _flyPos = Origin + new Vector3(-6.9f, 2.7f, -6.9f);
        _yaw = 45f;
        _pitch = 15f;
        HijackCamera();
        if (_canvas != null) _canvas.gameObject.SetActive(true);
        _editUi.SetActive(true);
        _playUi.SetActive(false);
        Toast("Тап по полу — поставить, свайп — обзор");
    }

    /// Выход в главное меню: карта автосохраняется, игрок возвращается
    /// на свой спавн, иначе «Начать игру» стартовала бы внутри редактора.
    public void ExitToMenu()
    {
        Save(silent: true);
        RestoreCamera();
        var b = GameBootstrap.I;
        if (b != null && b.Player != null)
        {
            b.Player.Teleport(b.Player.SpawnPos, b.Player.SpawnYaw);
            b.Player.Unfreeze();
        }
        IsOpen = false;
        _playing = false; IsPlaying = false;
        if (_canvas != null) _canvas.gameObject.SetActive(false);
        if (_root != null) _root.SetActive(false);
        if (_onExit != null) _onExit();
    }

    /// «Играть»: пешком по своей карте. Камера возвращается на голову,
    /// игрок ставится у входа песочницы.
    private void PlayMap()
    {
        Save(silent: true);
        _playing = true; IsPlaying = true;
        _editUi.SetActive(false);
        _playUi.SetActive(true);
        if (_ghost != null) _ghost.SetActive(false);
        RestoreCamera();
        PauseMenuController.IsPaused = false;
        var b = GameBootstrap.I;
        if (b != null && b.Player != null)
        {
            b.Player.Teleport(Origin + new Vector3(-6.5f, 0.2f, -6.5f), 45f);
            b.Player.Unfreeze();
            b.Player.Capture(true);
        }
        Toast("Твоя карта. Кнопка сверху — назад в редактор");
    }

    /// Обратно из прогулки в полёт редактора.
    private void BackToEdit()
    {
        _playing = false; IsPlaying = false;
        _editUi.SetActive(true);
        _playUi.SetActive(false);
        PauseMenuController.IsPaused = true;
        var b = GameBootstrap.I;
        if (b != null && b.Player != null) b.Player.Freeze();
        HijackCamera();
    }

    private void HijackCamera()
    {
        var b = GameBootstrap.I;
        var cam = b != null && b.Player != null ? b.Player.Cam : Camera.main;
        if (cam == null) return;
        if (_cam == cam && cam.transform.parent == null) { PlaceCamera(); return; }
        _cam = cam;
        _camParent = cam.transform.parent;
        _camFov = cam.fieldOfView;
        var fl = cam.transform.Find("Flashlight");
        _flashlight = fl != null ? fl.gameObject : null;
        if (_flashlight != null) _flashlight.SetActive(false);
        for (var i = 0; i < cam.transform.childCount; i++)
        {
            var child = cam.transform.GetChild(i);
            if (child.name.StartsWith("ViewModel_")) child.gameObject.SetActive(false);
        }
        cam.transform.SetParent(null, false);
        cam.fieldOfView = 62f;
        PlaceCamera();
    }

    private void RestoreCamera()
    {
        if (_cam == null) return;
        if (_flashlight != null) _flashlight.SetActive(true);
        _flashlight = null;
        for (var i = 0; i < _cam.transform.childCount; i++)
        {
            var child = _cam.transform.GetChild(i);
            if (child.name.StartsWith("ViewModel_")) child.gameObject.SetActive(true);
        }
        if (_camParent != null)
        {
            _cam.transform.SetParent(_camParent, false);
            _cam.transform.localPosition = Vector3.zero;
            _cam.transform.localRotation = Quaternion.identity;
        }
        _cam.fieldOfView = _camFov > 1f ? _camFov : 78f;
        _cam = null;
        _camParent = null;
    }

    private void PlaceCamera()
    {
        if (_cam == null) return;
        _cam.transform.position = _flyPos;
        _cam.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
    }

    // --- Мир песочницы --------------------------------------------------------

    private void BuildWorld()
    {
        _built = true;
        _root = new GameObject("MapEditorRoom");
        _root.transform.position = Origin;
        var r = _root.transform;

        var wallpaper = Greybox.TexturedMatte("wallpaper", 1f, new Color(0.95f, 0.90f, 0.74f));
        var ceil = Greybox.Textured("ceiling_tiles", 1f, new Color(0.85f, 0.83f, 0.76f));
        var floorMat = Greybox.Textured("pool_tiles", 1f, new Color(0.62f, 0.44f, 0.34f));

        // Пол с коллайдером (по нему ходит игрок в режиме «Играть») и сетка.
        var floor = Greybox.BoxMat(r, "EditorFloor", new Vector3(0f, -0.1f, 0f),
            new Vector3(Half * 2f, 0.2f, Half * 2f), floorMat, true);
        Greybox.ApplyBoxUV(floor, 1f);
        var gridCol = new Color(0.92f, 0.90f, 0.82f);
        for (var i = -8; i <= 8; i++)
        {
            Greybox.Box(r, "GridX", new Vector3(i, 0.006f, 0f),
                new Vector3(0.025f, 0.012f, Half * 2f), gridCol, false);
            Greybox.Box(r, "GridZ", new Vector3(0f, 0.006f, i),
                new Vector3(Half * 2f, 0.012f, 0.025f), gridCol, false);
        }

        // Потолок и периметр: комната замкнута, как на концепте.
        var ceiling = Greybox.BoxMat(r, "EditorCeiling", new Vector3(0f, WallH + 0.1f, 0f),
            new Vector3(Half * 2f, 0.2f, Half * 2f), ceil, true);
        Greybox.ApplyBoxUV(ceiling, 1.2f);
        PerimeterWall(r, wallpaper, new Vector3(0f, WallH / 2f, Half), new Vector3(Half * 2f, WallH, 0.2f));
        PerimeterWall(r, wallpaper, new Vector3(0f, WallH / 2f, -Half), new Vector3(Half * 2f, WallH, 0.2f));
        PerimeterWall(r, wallpaper, new Vector3(Half, WallH / 2f, 0f), new Vector3(0.2f, WallH, Half * 2f));
        PerimeterWall(r, wallpaper, new Vector3(-Half, WallH / 2f, 0f), new Vector3(0.2f, WallH, Half * 2f));

        // Базовый свет, чтобы пустая карта не была чёрной.
        Greybox.PointLight(r, "EditorBaseLight1", new Vector3(-4f, 2.9f, -4f),
            new Color(1f, 0.94f, 0.80f), 0.85f, 13f);
        Greybox.PointLight(r, "EditorBaseLight2", new Vector3(4f, 2.9f, 4f),
            new Color(1f, 0.94f, 0.80f), 0.85f, 13f);

        var itemsGo = new GameObject("PlacedItems");
        itemsGo.transform.SetParent(r, false);
        _itemsRoot = itemsGo.transform;

        BuildUi();
        if (!Load()) StarterMap();
        _root.SetActive(false);
    }

    private static void PerimeterWall(Transform r, Material mat, Vector3 pos, Vector3 size)
    {
        var w = Greybox.BoxMat(r, "EditorPerimeter", pos, size, mat, true);
        Greybox.ApplyBoxUV(w, 2.4f);
    }

    /// Стартовая карта как на концепте: перегородки с проёмами, шкаф,
    /// доски, трещина и лампы. Всё это обычные предметы — можно стирать.
    private void StarterMap()
    {
        // Перегородка слева с проёмом (стены по клеткам, дырка на z=-0.5).
        for (var z = -3.5f; z <= 3.5f; z += 1f)
            if (Mathf.Abs(z + 0.5f) > 0.1f) AddItem("wall", new Vector3(-2.5f, WallH / 2f, z), 90f);
        // Короткая перегородка справа с проёмом.
        for (var z = -0.5f; z <= 3.5f; z += 1f)
            if (Mathf.Abs(z - 1.5f) > 0.1f) AddItem("wall", new Vector3(1.5f, WallH / 2f, z), 90f);
        AddItem("wall", new Vector3(0.5f, WallH / 2f, 3.5f), 0f);
        AddItem("wall", new Vector3(-0.5f, WallH / 2f, 3.5f), 0f);
        AddItem("cabinet", new Vector3(5.5f, 0.55f, 6.5f), 180f);
        AddItem("cabinet", new Vector3(6.5f, 0.55f, 6.5f), 180f);
        AddItem("board", new Vector3(2.5f, 0.05f, -1.5f), 30f);
        AddItem("board", new Vector3(3.5f, 0.05f, -0.5f), -35f);
        AddItem("crack", new Vector3(4.5f, WallH / 2f, 5.5f), 180f);
        AddItem("light", new Vector3(-4.5f, WallH - 0.05f, -2.5f), 0f);
        AddItem("light", new Vector3(2.5f, WallH - 0.05f, 1.5f), 0f);
        AddItem("light", new Vector3(5.5f, WallH - 0.05f, -4.5f), 0f);
    }

    // --- Предметы -------------------------------------------------------------

    private Placed AddItem(string type, Vector3 localPos, float rotY)
    {
        var go = new GameObject("Placed_" + type);
        go.transform.SetParent(_itemsRoot, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
        var t = go.transform;

        var wallpaper = Greybox.TexturedMatte("wallpaper", 1f, new Color(0.95f, 0.90f, 0.74f));
        var wood = Greybox.Textured("wood", 1f, new Color(0.72f, 0.55f, 0.38f));

        switch (type)
        {
            case "wall":
            {
                var w = Greybox.BoxMat(t, "WallBody", Vector3.zero,
                    new Vector3(1f, WallH, 0.18f), wallpaper, true);
                Greybox.ApplyBoxUV(w, 2.4f);
                Greybox.Box(t, "WallSkirt", new Vector3(0f, -WallH / 2f + 0.07f, 0f),
                    new Vector3(1f, 0.14f, 0.22f), new Color(0.55f, 0.50f, 0.40f), false);
                break;
            }
            case "floor":
            {
                var f = Greybox.BoxMat(t, "FloorTile", Vector3.zero,
                    new Vector3(1f, 0.1f, 1f),
                    Greybox.Textured("pool_tiles", 1f, new Color(0.62f, 0.44f, 0.34f)), true);
                Greybox.ApplyBoxUV(f, 1f);
                break;
            }
            case "cabinet":
            {
                var body = Greybox.BoxMat(t, "CabinetBody", Vector3.zero,
                    new Vector3(1.15f, 1.1f, 0.55f), wood, true);
                Greybox.ApplyBoxUV(body, 1f);
                Greybox.Box(t, "CabinetTop", new Vector3(0f, 0.58f, 0f),
                    new Vector3(1.22f, 0.06f, 0.62f), new Color(0.30f, 0.20f, 0.12f), false);
                // Дверцы спереди (-Z — лицо предмета) и ручки.
                Greybox.Box(t, "DoorL", new Vector3(-0.28f, 0f, -0.285f),
                    new Vector3(0.5f, 0.92f, 0.03f), new Color(0.26f, 0.17f, 0.10f), false);
                Greybox.Box(t, "DoorR", new Vector3(0.28f, 0f, -0.285f),
                    new Vector3(0.5f, 0.92f, 0.03f), new Color(0.26f, 0.17f, 0.10f), false);
                Greybox.Box(t, "HandleL", new Vector3(-0.06f, 0f, -0.31f),
                    new Vector3(0.035f, 0.22f, 0.03f), new Color(0.75f, 0.73f, 0.68f), false);
                Greybox.Box(t, "HandleR", new Vector3(0.06f, 0f, -0.31f),
                    new Vector3(0.035f, 0.22f, 0.03f), new Color(0.75f, 0.73f, 0.68f), false);
                break;
            }
            case "board":
            {
                var b = Greybox.BoxMat(t, "BoardBody", Vector3.zero,
                    new Vector3(1.7f, 0.07f, 0.3f), wood, true);
                Greybox.ApplyBoxUV(b, 1f);
                break;
            }
            case "crack":
            {
                var p = Greybox.BoxMat(t, "CrackPillar", Vector3.zero,
                    new Vector3(0.55f, WallH, 0.55f), wallpaper, true);
                Greybox.ApplyBoxUV(p, 2.4f);
                Greybox.Glow(t, "CrackGlow", new Vector3(0f, 0f, -0.285f),
                    new Vector3(0.2f, 1.9f, 0.03f), new Color(0.16f, 0.45f, 0.95f), 1.2f);
                var segY = new[] { 0.75f, 0.38f, 0f, -0.38f, -0.72f };
                var segR = new[] { 16f, -20f, 12f, -16f, 18f };
                for (var i = 0; i < segY.Length; i++)
                {
                    var seg = Greybox.Glow(t, "CrackSeg" + i,
                        new Vector3(0f, segY[i], -0.30f),
                        new Vector3(0.07f, 0.42f, 0.035f), new Color(0.35f, 0.70f, 1f), 2.4f);
                    seg.transform.localRotation = Quaternion.Euler(0f, 0f, segR[i]);
                }
                Greybox.PointLight(t, "CrackLight", new Vector3(0f, 0f, -0.7f),
                    new Color(0.32f, 0.60f, 1f), 1.2f, 4.5f);
                break;
            }
            case "light":
            {
                Greybox.Box(t, "LampHousing", new Vector3(0f, 0.05f, 0f),
                    new Vector3(1.3f, 0.07f, 0.4f), new Color(0.55f, 0.55f, 0.52f), false);
                Greybox.Glow(t, "LampPanel", new Vector3(0f, 0f, 0f),
                    new Vector3(1.2f, 0.05f, 0.32f), new Color(0.97f, 0.98f, 0.92f), 2.0f);
                Greybox.PointLight(t, "LampLight", new Vector3(0f, -0.35f, 0f),
                    new Color(1f, 0.94f, 0.80f), 1.0f, 9f);
                break;
            }
        }

        var placed = new Placed { Type = type, Pos = localPos, RotY = rotY, Go = go };
        _items.Add(placed);
        return placed;
    }

    private bool Occupied(string type, Vector3 pos)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it.Type != type) continue;
            if (Mathf.Abs(it.Pos.x - pos.x) < 0.4f && Mathf.Abs(it.Pos.z - pos.z) < 0.4f
                && Mathf.Abs(it.Pos.y - pos.y) < 0.4f)
                return true;
        }
        return false;
    }

    private int CountType(string type)
    {
        var n = 0;
        for (var i = 0; i < _items.Count; i++) if (_items[i].Type == type) n++;
        return n;
    }

    /// Поставить выбранный предмет в точку тапа (мировая). Снап по сетке 1 м,
    /// ориентация — от направления камеры, округлённая до 90° (доска до 45°).
    private void PlaceAt(Vector2 screenPos)
    {
        if (_cam == null) return;
        var ray = _cam.ScreenPointToRay(screenPos);
        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 60f, ~0, QueryTriggerInteraction.Ignore)) return;
        var local = hit.point - Origin;
        if (Mathf.Abs(local.x) > Half || Mathf.Abs(local.z) > Half
            || local.y < -0.5f || local.y > WallH + 0.5f) return;

        if (_erase)
        {
            EraseAt(hit);
            return;
        }

        var type = Types[_selected];
        var cx = Mathf.Clamp(Mathf.Floor(local.x) + 0.5f, -Half + 0.5f, Half - 0.5f);
        var cz = Mathf.Clamp(Mathf.Floor(local.z) + 0.5f, -Half + 0.5f, Half - 0.5f);
        var faceYaw = Mathf.Round(_yaw / 90f) * 90f;
        Vector3 pos;
        float rot;
        switch (type)
        {
            case "wall":
                pos = new Vector3(cx, WallH / 2f, cz);
                rot = Mathf.Abs(Mathf.Sin(_yaw * Mathf.Deg2Rad)) > 0.707f ? 90f : 0f;
                break;
            case "floor":
            {
                var lvl = Mathf.Clamp(Mathf.Round(local.y * 2f) / 2f, 0f, 2.5f);
                pos = new Vector3(cx, lvl + 0.05f, cz);
                rot = 0f;
                break;
            }
            case "cabinet":
                pos = new Vector3(cx, 0.55f, cz);
                rot = faceYaw + 180f;
                break;
            case "board":
                pos = new Vector3(cx, Mathf.Clamp(local.y, 0f, 2.8f) + 0.05f, cz);
                rot = Mathf.Round(_yaw / 45f) * 45f;
                break;
            case "crack":
                pos = new Vector3(cx, WallH / 2f, cz);
                rot = faceYaw + 180f;
                break;
            default: // light — всегда на потолке над клеткой
                pos = new Vector3(cx, WallH - 0.05f, cz);
                rot = faceYaw;
                break;
        }

        if (type == "light" && CountType("light") >= 14)
        {
            Toast("Ламп уже много — телефон не потянет");
            return;
        }
        if (Occupied(type, pos))
        {
            Toast("Здесь уже стоит: " + Captions[_selected]);
            return;
        }
        AddItem(type, pos, rot);
        Toast(Captions[_selected] + " поставлена");
    }

    private void EraseAt(RaycastHit hit)
    {
        var tr = hit.collider != null ? hit.collider.transform : null;
        while (tr != null && !tr.name.StartsWith("Placed_")) tr = tr.parent;
        if (tr == null)
        {
            Toast("Это стереть нельзя — только свои предметы");
            return;
        }
        for (var i = 0; i < _items.Count; i++)
        {
            if (_items[i].Go != tr.gameObject) continue;
            Toast("Стерто: " + Captions[System.Array.IndexOf(Types, _items[i].Type)]);
            Destroy(_items[i].Go);
            _items.RemoveAt(i);
            return;
        }
    }

    // --- Сохранение -------------------------------------------------------------

    private string SerializeMap(bool pretty)
    {
        var data = new SaveData();
        for (var i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            data.items.Add(new ItemData
            {
                t = it.Type, x = it.Pos.x, y = it.Pos.y, z = it.Pos.z, r = it.RotY
            });
        }
        return JsonUtility.ToJson(data, pretty);
    }

    private void Save(bool silent = false)
    {
        var json = SerializeMap(false);
        PlayerPrefs.SetString(SaveKey, json);
        PlayerPrefs.Save();
        try
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.persistentDataPath, "custom-map.json"), json);
        }
        catch { /* PlayerPrefs уже сохранил — файл только копия */ }
        if (!silent) Toast("Карта сохранена (" + _items.Count + " предметов)");
    }

    private bool Load()
    {
        var json = PlayerPrefs.GetString(SaveKey, "");
        if (string.IsNullOrEmpty(json)) return false;
        return ApplyJson(json, false) >= 0;
    }

    private void ClearItems()
    {
        for (var i = 0; i < _items.Count; i++)
            if (_items[i].Go != null) Destroy(_items[i].Go);
        _items.Clear();
    }

    /// Импорт карты из JSON (тот же формат, что пишет «Сохранить»/экспорт).
    /// Возвращает число предметов или -1, если JSON битый: текущая карта
    /// при ошибке не трогается. Координаты клампятся в песочницу.
    private int ApplyJson(string json, bool saveAfter)
    {
        if (string.IsNullOrEmpty(json)) return -1;
        SaveData data;
        try { data = JsonUtility.FromJson<SaveData>(json.Trim()); }
        catch { return -1; }
        if (data == null || data.items == null) return -1;

        var valid = new List<ItemData>();
        for (var i = 0; i < data.items.Count && valid.Count < 2000; i++)
        {
            var d = data.items[i];
            if (d == null || System.Array.IndexOf(Types, d.t) < 0) continue;
            if (float.IsNaN(d.x) || float.IsNaN(d.y) || float.IsNaN(d.z) || float.IsNaN(d.r)) continue;
            d.x = Mathf.Clamp(d.x, -Half + 0.5f, Half - 0.5f);
            d.z = Mathf.Clamp(d.z, -Half + 0.5f, Half - 0.5f);
            d.y = Mathf.Clamp(d.y, 0f, WallH);
            valid.Add(d);
        }
        ClearItems();
        for (var i = 0; i < valid.Count; i++)
        {
            var d = valid[i];
            AddItem(d.t, new Vector3(d.x, d.y, d.z), d.r);
        }
        if (saveAfter) Save(silent: true);
        return valid.Count;
    }

    /// Куда экспорт пишет файл и откуда импорт его ищет: рядом с exe
    /// (на ПК удобно пересылать), persistentDataPath и Загрузки.
    private List<string> JsonFileCandidates()
    {
        var paths = new List<string>();
        try
        {
            var exeDir = System.IO.Path.GetDirectoryName(Application.dataPath);
            if (!string.IsNullOrEmpty(exeDir))
            {
                paths.Add(System.IO.Path.Combine(exeDir, "BeyondRooms-map.json"));
                paths.Add(System.IO.Path.Combine(exeDir, "custom-map.json"));
            }
        }
        catch { }
        paths.Add(System.IO.Path.Combine(Application.persistentDataPath, "BeyondRooms-map.json"));
        paths.Add(System.IO.Path.Combine(Application.persistentDataPath, "custom-map.json"));
        try
        {
            var home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
            {
                paths.Add(System.IO.Path.Combine(home, "Downloads", "BeyondRooms-map.json"));
                paths.Add(System.IO.Path.Combine(home, "Downloads", "custom-map.json"));
            }
        }
        catch { }
        return paths;
    }

    /// Экспорт: JSON в буфер обмена + файл BeyondRooms-map.json рядом с
    /// игрой, и панель, где JSON виден и его можно скопировать вручную.
    private void ExportJson()
    {
        Save(silent: true);
        var json = SerializeMap(true);
        var written = "";
        var candidates = JsonFileCandidates();
        for (var i = 0; i < candidates.Count; i++)
        {
            try
            {
                System.IO.File.WriteAllText(candidates[i], json);
                written = candidates[i];
                break;
            }
            catch { }
        }
        try { GUIUtility.systemCopyBuffer = json; } catch { }
        OpenJsonPanel("ЭКСПОРТ JSON",
            written.Length > 0
                ? "Файл: " + written + " · JSON уже в буфере обмена"
                : "JSON в буфере обмена — вставь его куда нужно",
            json);
        Toast("Экспорт JSON: " + _items.Count + " предметов");
    }

    /// Импорт: панель с полем — вставь JSON (Ctrl+V) и нажми
    /// «Импортировать», либо подтяни из буфера/файла кнопкой ниже.
    private void ImportJson()
    {
        OpenJsonPanel("ИМПОРТ JSON",
            "Вставь JSON карты в поле и нажми «Импортировать». " +
            "Или положи BeyondRooms-map.json рядом с игрой / в Загрузки.",
            "");
    }

    private void FillJsonFromClipboardOrFile()
    {
        var clip = "";
        try { clip = GUIUtility.systemCopyBuffer; } catch { }
        if (!string.IsNullOrEmpty(clip) && clip.Contains("\"items\""))
        {
            _jsonInput.text = clip;
            Toast("JSON взят из буфера обмена");
            return;
        }
        var candidates = JsonFileCandidates();
        for (var i = 0; i < candidates.Count; i++)
        {
            try
            {
                if (!System.IO.File.Exists(candidates[i])) continue;
                _jsonInput.text = System.IO.File.ReadAllText(candidates[i]);
                Toast("JSON взят из файла: " + candidates[i]);
                return;
            }
            catch { }
        }
        Toast("Не нашёл JSON ни в буфере, ни в файле BeyondRooms-map.json");
    }

    private void DoImportJson()
    {
        var n = ApplyJson(_jsonInput != null ? _jsonInput.text : "", true);
        if (n < 0)
        {
            Toast("JSON не понят — проверь, что вставлена вся карта");
            return;
        }
        CloseJsonPanel();
        Toast("Импортировано предметов: " + n);
    }

    private void OpenJsonPanel(string title, string hint, string text)
    {
        if (_jsonPanel == null) return;
        _jsonTitle.text = title;
        var hintLabel = _jsonPanel.transform.Find("JsonHint");
        if (hintLabel != null) hintLabel.GetComponent<Text>().text = hint;
        _jsonInput.text = text;
        _jsonPanel.SetActive(true);
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void CloseJsonPanel()
    {
        if (_jsonPanel != null) _jsonPanel.SetActive(false);
    }

    private bool JsonPanelOpen
    {
        get { return _jsonPanel != null && _jsonPanel.activeSelf; }
    }

    // --- Ввод и полёт -----------------------------------------------------------

    private void Update()
    {
        if (!IsOpen) return;
        if (_toast != null && Time.unscaledTime > _toastUntil && _toast.gameObject.activeSelf)
            _toast.gameObject.SetActive(false);
        if (_playing)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) BackToEdit();
            return;
        }
        if (JsonPanelOpen)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) CloseJsonPanel();
            return;
        }
        if (Input.GetKeyDown(KeyCode.Escape)) { ExitToMenu(); return; }
        if (!Application.isMobilePlatform)
        {
            for (var i = 0; i < Types.Length; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Select(i);
            if (Input.GetMouseButtonDown(1) && !OverUi(-1))
            {
                var ray = _cam != null ? _cam.ScreenPointToRay(Input.mousePosition) : new Ray();
                RaycastHit hit;
                if (_cam != null && Physics.Raycast(ray, out hit, 60f, ~0,
                        QueryTriggerInteraction.Ignore))
                    EraseAt(hit);
            }
        }

        ReadPointers();
        Fly(Time.unscaledDeltaTime);
        PlaceCamera();
        UpdateGhost();
    }

    private void Fly(float dt)
    {
        var ix = _joyVec.x;
        var iz = _joyVec.y;
        var up = (_upHeld ? 1f : 0f) - (_downHeld ? 1f : 0f);
        if (!Application.isMobilePlatform)
        {
            if (Input.GetKey(KeyCode.W)) iz += 1f;
            if (Input.GetKey(KeyCode.S)) iz -= 1f;
            if (Input.GetKey(KeyCode.D)) ix += 1f;
            if (Input.GetKey(KeyCode.A)) ix -= 1f;
            if (Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.E)) up += 1f;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.Q)) up -= 1f;
        }
        var fwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
        var right = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
        var dir = right * ix + fwd * iz + Vector3.up * up;
        if (dir.sqrMagnitude > 1f) dir.Normalize();
        _flyPos += dir * 6.5f * dt;
        // Не улетаем из песочницы далеко.
        var local = _flyPos - Origin;
        local.x = Mathf.Clamp(local.x, -Half - 3f, Half + 3f);
        local.z = Mathf.Clamp(local.z, -Half - 3f, Half + 3f);
        local.y = Mathf.Clamp(local.y, 0.35f, WallH + 2.5f);
        _flyPos = Origin + local;
    }

    /// Тачи и мышь одним путём: джойстик и ВВЕРХ/ВНИЗ ловятся по своим
    /// зонам, кнопки uGUI — через EventSystem, остальное — обзор свайпом,
    /// короткий тап без сдвига — поставить/стереть.
    private void ReadPointers()
    {
        for (var i = 0; i < Input.touchCount; i++)
        {
            var t = Input.GetTouch(i);
            Pointer(t.fingerId, t.position, t.phase);
        }
        if (!Application.isMobilePlatform && Input.touchCount == 0)
        {
            if (Input.GetMouseButtonDown(0)) Pointer(-1, Input.mousePosition, TouchPhase.Began);
            else if (Input.GetMouseButtonUp(0)) Pointer(-1, Input.mousePosition, TouchPhase.Ended);
            else if (Input.GetMouseButton(0)) Pointer(-1, Input.mousePosition, TouchPhase.Moved);
        }
    }

    private void Pointer(int id, Vector2 pos, TouchPhase phase)
    {
        if (phase == TouchPhase.Began)
        {
            if (OverUi(id)) return;
            if (InJoyZone(pos)) { _joyFinger = id; UpdateJoy(pos); return; }
            if (InRect(pos, UpRect())) { _upFinger = id; _upHeld = true; return; }
            if (InRect(pos, DownRect())) { _downFinger = id; _downHeld = true; return; }
            _ptrs[id] = new Ptr { Start = pos, Last = pos, At = Time.unscaledTime };
        }
        else if (phase == TouchPhase.Moved || phase == TouchPhase.Stationary)
        {
            if (id == _joyFinger) { UpdateJoy(pos); return; }
            Ptr p;
            if (!_ptrs.TryGetValue(id, out p)) return;
            var d = pos - p.Last;
            p.Last = pos;
            if (Vector2.Distance(pos, p.Start) > 14f) p.Moved = true;
            if (p.Moved)
            {
                _yaw += d.x * 0.22f;
                _pitch = Mathf.Clamp(_pitch - d.y * 0.22f, -75f, 75f);
            }
        }
        else if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
        {
            if (id == _joyFinger) { _joyFinger = -999; _joyVec = Vector2.zero; ResetJoyKnob(); }
            if (id == _upFinger) { _upFinger = -999; _upHeld = false; }
            if (id == _downFinger) { _downFinger = -999; _downHeld = false; }
            Ptr p;
            if (_ptrs.TryGetValue(id, out p))
            {
                _ptrs.Remove(id);
                var tap = !p.Moved && Time.unscaledTime - p.At < 0.4f
                          && phase == TouchPhase.Ended;
                if (tap) PlaceAt(pos);
            }
        }
    }

    private bool OverUi(int fingerId)
    {
        var es = EventSystem.current;
        if (es == null) return false;
        return fingerId >= 0 ? es.IsPointerOverGameObject(fingerId)
                             : es.IsPointerOverGameObject();
    }

    // Зоны джойстика и кнопок высоты в экранных пикселях (начало снизу).
    private Vector2 JoyCenter()
    {
        return new Vector2(Screen.height * 0.20f, Screen.height * 0.30f);
    }

    private bool InJoyZone(Vector2 pos)
    {
        return Vector2.Distance(pos, JoyCenter()) < Screen.height * 0.20f;
    }

    private Rect UpRect()
    {
        var s = Screen.height * 0.20f;
        return new Rect(Screen.width * 0.9325f - s / 2f,
            Screen.height * 0.494f - s / 2f, s, s);
    }

    private Rect DownRect()
    {
        var s = Screen.height * 0.20f;
        return new Rect(Screen.width * 0.9325f - s / 2f,
            Screen.height * 0.272f - s / 2f, s, s);
    }

    private static bool InRect(Vector2 pos, Rect r)
    {
        return r.Contains(pos);
    }

    private void UpdateJoy(Vector2 pos)
    {
        var c = JoyCenter();
        var v = (pos - c) / (Screen.height * 0.13f);
        if (v.magnitude > 1f) v.Normalize();
        if (v.magnitude < 0.12f) v = Vector2.zero;
        _joyVec = v;
        if (_joyKnob != null)
            _joyKnob.anchoredPosition = v * 52f;
    }

    private void ResetJoyKnob()
    {
        if (_joyKnob != null) _joyKnob.anchoredPosition = Vector2.zero;
    }

    /// Рамка-подсказка на клетке под центром экрана: куда встанет предмет.
    private void UpdateGhost()
    {
        if (_cam == null) return;
        if (_ghost == null)
        {
            _ghost = new GameObject("EditorGhost");
            var col = new Color(1f, 0.85f, 0.25f);
            Greybox.Glow(_ghost.transform, "G1", new Vector3(0f, 0f, 0.5f),
                new Vector3(1f, 0.03f, 0.04f), col, 1.6f);
            Greybox.Glow(_ghost.transform, "G2", new Vector3(0f, 0f, -0.5f),
                new Vector3(1f, 0.03f, 0.04f), col, 1.6f);
            Greybox.Glow(_ghost.transform, "G3", new Vector3(0.5f, 0f, 0f),
                new Vector3(0.04f, 0.03f, 1f), col, 1.6f);
            Greybox.Glow(_ghost.transform, "G4", new Vector3(-0.5f, 0f, 0f),
                new Vector3(0.04f, 0.03f, 1f), col, 1.6f);
        }
        var ray = _cam.ScreenPointToRay(new Vector3(Screen.width / 2f, Screen.height / 2f, 0f));
        RaycastHit hit;
        var ok = Physics.Raycast(ray, out hit, 60f, ~0, QueryTriggerInteraction.Ignore)
                 && Mathf.Abs(hit.point.x - Origin.x) <= Half
                 && Mathf.Abs(hit.point.z - Origin.z) <= Half;
        _ghost.SetActive(ok && !_playing);
        if (!ok) return;
        var local = hit.point - Origin;
        var cx = Mathf.Clamp(Mathf.Floor(local.x) + 0.5f, -Half + 0.5f, Half - 0.5f);
        var cz = Mathf.Clamp(Mathf.Floor(local.z) + 0.5f, -Half + 0.5f, Half - 0.5f);
        _ghost.transform.position = Origin + new Vector3(cx, Mathf.Max(0.03f, local.y + 0.03f), cz);
    }

    // --- Интерфейс как на концепте --------------------------------------------

    private void BuildUi()
    {
        var go = new GameObject("MapEditorCanvas");
        _canvas = go.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 110;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 720f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        go.AddComponent<GraphicRaycaster>();

        _editUi = new GameObject("EditorUi");
        _editUi.transform.SetParent(go.transform, false);
        Full(_editUi);
        var e = _editUi.transform;

        // Слева сверху: плашка РЕДАКТОР и под ней тумблер стирания.
        Chip(e, "РЕДАКТОР", new Vector2(0f, 1f), new Vector2(24f, -22f),
            new Vector2(300f, 64f), new Color(1f, 0.85f, 0.25f), 30, null);
        var eraseBtn = Chip(e, "Стереть", new Vector2(0f, 1f), new Vector2(24f, -98f),
            new Vector2(220f, 52f), new Color(0.75f, 0.77f, 0.80f), 24,
            () => { _erase = !_erase; RefreshErase(); });
        _eraseBg = eraseBtn.GetComponent<Image>();
        _eraseLabel = eraseBtn.GetComponentInChildren<Text>();

        // Под стиранием: экспорт/импорт карты в JSON.
        Chip(e, "Экспорт JSON", new Vector2(0f, 1f), new Vector2(24f, -162f),
            new Vector2(280f, 52f), new Color(0.40f, 0.75f, 1f), 22, ExportJson);
        Chip(e, "Импорт JSON", new Vector2(0f, 1f), new Vector2(24f, -226f),
            new Vector2(280f, 52f), new Color(0.75f, 0.55f, 1f), 22, ImportJson);

        // Справа сверху: Сохранить / Играть / Выход.
        Chip(e, "Сохранить", new Vector2(1f, 1f), new Vector2(-548f, -22f),
            new Vector2(270f, 64f), new Color(0.45f, 0.95f, 0.55f), 26,
            () => Save());
        Chip(e, "Играть", new Vector2(1f, 1f), new Vector2(-260f, -22f),
            new Vector2(240f, 64f), new Color(1f, 0.85f, 0.25f), 26, PlayMap);
        Chip(e, "Выход", new Vector2(1f, 1f), new Vector2(-24f, -22f),
            new Vector2(220f, 64f), new Color(1f, 0.45f, 0.40f), 26, ExitToMenu);

        // Подсказка над палитрой.
        var hint = Label(e, Application.isMobilePlatform
            ? "Тап — поставить · свайп — обзор · джойстик — лететь"
            : "ЛКМ — поставить · ПКМ — стереть · WASD+Space/Q — лететь · 1-6 — предмет · тяни мышь — обзор",
            new Vector2(0.5f, 0f), new Vector2(0f, 196f), new Vector2(1100f, 36f), 22,
            new Color(1f, 1f, 1f, 0.75f));
        hint.alignment = TextAnchor.MiddleCenter;

        BuildPalette(e);
        BuildStickAndHeight(e);

        // Прицел-скобки по центру, как на концепте.
        var cross = Label(e, "[   ]", new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(120f, 50f), 34, new Color(1f, 1f, 1f, 0.8f));
        cross.alignment = TextAnchor.MiddleCenter;

        // Режим «Играть»: только кнопка назад в редактор.
        _playUi = new GameObject("EditorPlayUi");
        _playUi.transform.SetParent(go.transform, false);
        Full(_playUi);
        Chip(_playUi.transform, "В редактор", new Vector2(0f, 1f),
            new Vector2(24f, -22f), new Vector2(300f, 64f),
            new Color(1f, 0.85f, 0.25f), 26, BackToEdit);
        _playUi.SetActive(false);

        BuildJsonPanel(go.transform);

        // Тост по центру сверху.
        _toast = Label(go.transform, "", new Vector2(0.5f, 1f),
            new Vector2(0f, -104f), new Vector2(1200f, 44f), 26,
            new Color(1f, 0.95f, 0.70f));
        _toast.alignment = TextAnchor.MiddleCenter;
        _toast.gameObject.SetActive(false);

        go.SetActive(false);
    }


    /// Панель JSON: поле с текстом карты и кнопки импорта/закрытия.
    /// Поверх редактора, полёт и постановка на время панели выключены.
    private void BuildJsonPanel(Transform parent)
    {
        _jsonPanel = new GameObject("JsonPanel", typeof(RectTransform), typeof(Image));
        _jsonPanel.transform.SetParent(parent, false);
        var rt = _jsonPanel.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(980f, 560f);
        var bg = _jsonPanel.GetComponent<Image>();
        bg.color = new Color(0.03f, 0.03f, 0.04f, 0.94f);
        Frame(_jsonPanel.transform, rt.sizeDelta, new Color(0.40f, 0.75f, 1f));

        _jsonTitle = Label(_jsonPanel.transform, "JSON", new Vector2(0.5f, 0.5f),
            new Vector2(0f, 238f), new Vector2(900f, 44f), 30,
            new Color(1f, 0.85f, 0.25f));
        _jsonTitle.alignment = TextAnchor.MiddleCenter;

        var hint = Label(_jsonPanel.transform, "", new Vector2(0.5f, 0.5f),
            new Vector2(0f, 192f), new Vector2(920f, 64f), 19,
            new Color(1f, 1f, 1f, 0.85f));
        hint.gameObject.name = "JsonHint";
        hint.alignment = TextAnchor.MiddleCenter;

        // Поле ввода JSON: обычный шрифт, пиксельный тут нечитаем.
        var fieldGo = new GameObject("JsonInput",
            typeof(RectTransform), typeof(Image), typeof(InputField));
        fieldGo.transform.SetParent(_jsonPanel.transform, false);
        var frt = fieldGo.GetComponent<RectTransform>();
        frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0.5f);
        frt.pivot = new Vector2(0.5f, 0.5f);
        frt.anchoredPosition = new Vector2(0f, -8f);
        frt.sizeDelta = new Vector2(920f, 300f);
        fieldGo.GetComponent<Image>().color = new Color(0.10f, 0.10f, 0.12f, 1f);

        var mono = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(fieldGo.transform, false);
        var trt = textGo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(12f, 8f);
        trt.offsetMax = new Vector2(-12f, -8f);
        var text = textGo.GetComponent<Text>();
        text.font = mono;
        text.fontSize = 17;
        text.color = new Color(0.85f, 0.95f, 0.85f);
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;

        var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(Text));
        phGo.transform.SetParent(fieldGo.transform, false);
        var prt = phGo.GetComponent<RectTransform>();
        prt.anchorMin = Vector2.zero;
        prt.anchorMax = Vector2.one;
        prt.offsetMin = new Vector2(12f, 8f);
        prt.offsetMax = new Vector2(-12f, -8f);
        var ph = phGo.GetComponent<Text>();
        ph.font = mono;
        ph.fontSize = 17;
        ph.color = new Color(1f, 1f, 1f, 0.35f);
        ph.text = "{ \"version\": 1, \"items\": [ ... ] }";

        _jsonInput = fieldGo.GetComponent<InputField>();
        _jsonInput.textComponent = text;
        _jsonInput.placeholder = ph;
        _jsonInput.lineType = InputField.LineType.MultiLineNewline;
        _jsonInput.characterLimit = 0;

        Chip(_jsonPanel.transform, "Импортировать", new Vector2(0.5f, 0.5f),
            new Vector2(-320f, -222f), new Vector2(320f, 58f),
            new Color(0.45f, 0.95f, 0.55f), 23, DoImportJson);
        Chip(_jsonPanel.transform, "Из буфера/файла", new Vector2(0.5f, 0.5f),
            new Vector2(0f, -222f), new Vector2(320f, 58f),
            new Color(0.40f, 0.75f, 1f), 23, FillJsonFromClipboardOrFile);
        Chip(_jsonPanel.transform, "Закрыть", new Vector2(0.5f, 0.5f),
            new Vector2(320f, -222f), new Vector2(260f, 58f),
            new Color(1f, 0.45f, 0.40f), 23, CloseJsonPanel);

        _jsonPanel.SetActive(false);
    }

    private void BuildPalette(Transform e)
    {
        var panel = new GameObject("Palette", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(e, false);
        var rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 18f);
        rt.sizeDelta = new Vector2(1060f, 168f);
        var img = panel.GetComponent<Image>();
        img.color = new Color(0.04f, 0.04f, 0.05f, 0.72f);
        img.raycastTarget = true;

        _slotFrames = new Image[Types.Length];
        for (var i = 0; i < Types.Length; i++)
        {
            var idx = i;
            var slot = new GameObject("Slot_" + Types[i],
                typeof(RectTransform), typeof(Image), typeof(Button));
            slot.transform.SetParent(panel.transform, false);
            var srt = slot.GetComponent<RectTransform>();
            srt.anchorMin = srt.anchorMax = new Vector2(0f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = new Vector2(96f + i * 174f, 0f);
            srt.sizeDelta = new Vector2(164f, 152f);
            var frame = slot.GetComponent<Image>();
            frame.color = new Color(1f, 1f, 1f, 0.10f);
            _slotFrames[i] = frame;
            var btn = slot.GetComponent<Button>();
            btn.targetGraphic = frame;
            btn.onClick.AddListener(() => Select(idx));

            // Иконка предмета: цветной блок + подпись под ним.
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(slot.transform, false);
            var irt = icon.GetComponent<RectTransform>();
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(0.5f, 0.5f);
            irt.anchoredPosition = new Vector2(0f, 26f);
            irt.sizeDelta = IconSize(Types[i]);
            var iimg = icon.GetComponent<Image>();
            iimg.color = IconColors[i];
            iimg.raycastTarget = false;
            if (Types[i] == "crack")
            {
                var core = new GameObject("CrackCore", typeof(RectTransform), typeof(Image));
                core.transform.SetParent(icon.transform, false);
                var crt = core.GetComponent<RectTransform>();
                crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
                crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = Vector2.zero;
                crt.sizeDelta = new Vector2(10f, 72f);
                var cimg = core.GetComponent<Image>();
                cimg.color = new Color(0.85f, 0.95f, 1f);
                cimg.raycastTarget = false;
            }

            var cap = Label(slot.transform, Captions[i], new Vector2(0.5f, 0.5f),
                new Vector2(0f, -52f), new Vector2(164f, 36f), 24, Color.white);
            cap.alignment = TextAnchor.MiddleCenter;
        }
    }

    private static Vector2 IconSize(string type)
    {
        switch (type)
        {
            case "wall": return new Vector2(84f, 84f);
            case "floor": return new Vector2(96f, 34f);
            case "cabinet": return new Vector2(76f, 76f);
            case "board": return new Vector2(104f, 26f);
            case "crack": return new Vector2(38f, 88f);
            default: return new Vector2(104f, 20f); // light
        }
    }

    /// Джойстик слева и круглые ВВЕРХ/ВНИЗ справа. Рисуем uGUI, а касания
    /// ловим сами в Pointer() по экранным зонам — так удержание работает
    /// без EventTrigger на каждый палец.
    private void BuildStickAndHeight(Transform e)
    {
        var baseGo = Circle(e, new Vector2(0f, 0f), new Vector2(150f, 196f), 208f,
            new Color(0f, 0f, 0f, 0.35f));
        Circle(baseGo.transform, new Vector2(0.5f, 0.5f), Vector2.zero, 196f,
            new Color(1f, 1f, 1f, 0.28f));
        var knob = Circle(baseGo.transform, new Vector2(0.5f, 0.5f), Vector2.zero, 88f,
            new Color(1f, 1f, 1f, 0.55f));
        _joyKnob = knob.GetComponent<RectTransform>();

        HeightButton(e, "▲", "ВВЕРХ", 356f);
        HeightButton(e, "▼", "ВНИЗ", 196f);
    }

    private void HeightButton(Transform e, string glyph, string caption, float y)
    {
        var go = Circle(e, new Vector2(1f, 0f), new Vector2(-108f, y), 132f,
            new Color(0f, 0f, 0f, 0.45f));
        Circle(go.transform, new Vector2(0.5f, 0.5f), Vector2.zero, 120f,
            new Color(1f, 1f, 1f, 0.30f));
        var g = Label(go.transform, glyph, new Vector2(0.5f, 0.5f),
            new Vector2(0f, 8f), new Vector2(132f, 60f), 44, Color.white);
        g.alignment = TextAnchor.MiddleCenter;
        var c = Label(e, caption, new Vector2(1f, 0f), new Vector2(-108f, y - 84f),
            new Vector2(180f, 34f), 22, Color.white);
        c.alignment = TextAnchor.MiddleCenter;
    }

    private void Select(int idx)
    {
        _selected = idx;
        _erase = false;
        RefreshErase();
        if (_slotFrames == null) return;
        for (var i = 0; i < _slotFrames.Length; i++)
            if (_slotFrames[i] != null)
                _slotFrames[i].color = i == idx
                    ? new Color(1f, 0.85f, 0.25f, 0.85f)
                    : new Color(1f, 1f, 1f, 0.10f);
    }

    private void RefreshErase()
    {
        if (_eraseBg != null)
            _eraseBg.color = _erase
                ? new Color(0.55f, 0.16f, 0.14f, 0.85f)
                : new Color(0.05f, 0.05f, 0.06f, 0.72f);
        if (_eraseLabel != null)
            _eraseLabel.text = _erase ? "Стираю…" : "Стереть";
    }

    private void Toast(string text)
    {
        if (_toast == null) return;
        _toast.text = text;
        _toast.gameObject.SetActive(true);
        _toastUntil = Time.unscaledTime + 2.2f;
    }

    // --- Мелкие UI-помощники ----------------------------------------------------

    private static void Full(GameObject go)
    {
        var rt = go.GetComponent<RectTransform>();
        if (rt == null) rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    /// Плашка-кнопка с цветной рамкой, как верхние кнопки концепта.
    /// anchor — угол экрана; pos — сдвиг от него (для правого верха x
    /// отрицательный от правого края до центра кнопки).
    private Button Chip(Transform parent, string text, Vector2 anchor, Vector2 pos,
        Vector2 size, Color edge, int fontSize, System.Action onClick)
    {
        var go = new GameObject("Chip_" + text,
            typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(anchor.x < 0.5f ? 0f : anchor.x > 0.5f ? 1f : 0.5f,
            anchor.y > 0.5f ? 1f : anchor.y < 0.5f ? 0f : 0.5f);
        // pos задаётся от угла до ближнего края кнопки.
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = new Color(0.05f, 0.05f, 0.06f, 0.78f);

        // Цветная рамка четырьмя полосками поверх фона.
        Frame(go.transform, size, edge);

        var label = Label(go.transform, text, new Vector2(0.5f, 0.5f),
            Vector2.zero, size, fontSize, Color.white);
        label.alignment = TextAnchor.MiddleCenter;

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(() => onClick());
        else img.raycastTarget = false;
        return btn;
    }

    private static void Frame(Transform parent, Vector2 size, Color edge)
    {
        const float t = 3f;
        Strip(parent, new Vector2(0f, size.y / 2f - t / 2f), new Vector2(size.x, t), edge);
        Strip(parent, new Vector2(0f, -size.y / 2f + t / 2f), new Vector2(size.x, t), edge);
        Strip(parent, new Vector2(-size.x / 2f + t / 2f, 0f), new Vector2(t, size.y), edge);
        Strip(parent, new Vector2(size.x / 2f - t / 2f, 0f), new Vector2(t, size.y), edge);
    }

    private static void Strip(Transform parent, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject("Strip", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private GameObject Circle(Transform parent, Vector2 anchor, Vector2 pos,
        float diameter, Color color)
    {
        var go = new GameObject("Circle", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(diameter, diameter);
        var img = go.GetComponent<Image>();
        img.sprite = UISprites.Knob(Color.white);
        img.color = color;
        img.raycastTarget = false;
        return go;
    }

    private Text Label(Transform parent, string text, Vector2 anchor, Vector2 pos,
        Vector2 size, int fontSize, Color color)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var t = go.GetComponent<Text>();
        t.text = text;
        t.font = GuiStyles.PixelFont();
        t.fontSize = fontSize;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = TextAnchor.MiddleLeft;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }
}
