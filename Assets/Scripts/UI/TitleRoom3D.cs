using UnityEngine;
using UnityEngine.UI;

/// Титульное меню-«локация» для телефона: настоящая 3D-комната по референсу
/// пользователя, а не плоская панель. Слева электрощиток с открытой дверцей
/// и тремя физическими кнопками («Начать игру» / «Настройки» / «Выйти»),
/// на кнопке старта рычажок-тумблер: при нажатии пимпочка сдвигается вправо
/// по дорожке, как активация, и только потом начинается игра. По центру
/// колонна с синей светящейся трещиной, сверху заголовок BEYOND ROOMS,
/// справа коридор бэкрумса с силуэтом Гула вдали.
///
/// Комната строится кодом из примитивов и текстур игры в стороне от игровых
/// комнат (высота +60), поэтому не пересекается с уровнем и физикой игрока.
/// На время титульного экрана камера игрока переносится в эту комнату
/// (с постобработкой, поэтому картинка в том же PS2-стиле), при уходе с
/// титула возвращается на голову игрока как была.
///
/// Нажатия — рейкаст из камеры по коллайдерам кнопок: палец и мышь идут
/// одним путём (touch эмулирует мышь), плоских UI-кнопок поверх нет.
public class TitleRoom3D : MonoBehaviour
{
    public System.Action OnStart;
    public System.Action OnSettings;
    public System.Action OnQuit;
    public System.Action OnEditor;

    private static readonly Vector3 RoomOrigin = new Vector3(0f, 60f, 0f);
    private static readonly Vector3 CamLocal = new Vector3(0.15f, 1.68f, -6.6f);
    private static readonly Vector3 LookLocal = new Vector3(0.05f, 1.48f, 1.5f);

    private GameObject _root;
    private bool _visible;
    private bool _animating;
    private float _phase;

    // Камера игрока на время титула и её исходное состояние.
    private Camera _cam;
    private Transform _camParent;
    private float _camFov;
    private GameObject _flashlight;

    private Transform _knob;
    private float _knobFromX;
    private Light _crackLight;
    private Light _shieldLight;
    private Transform _startBtn;
    private Transform _settingsBtn;
    private Transform _quitBtn;
    private Transform _editorBtn;

    /// Показать 3D-меню: построить комнату (один раз) и увести камеру в неё.
    public void Show()
    {
        if (_root == null) Build();
        _root.SetActive(true);
        _visible = true;
        _animating = false;
        if (_knob != null)
        {
            var p = _knob.localPosition;
            _knob.localPosition = new Vector3(_knobFromX, p.y, p.z);
        }
        if (_crackLight != null) _crackLight.intensity = 1.35f;
        if (_shieldLight != null) _shieldLight.intensity = 1.15f;
        HijackCamera();
    }

    /// Спрятать меню и вернуть камеру игроку.
    public void Hide()
    {
        _visible = false;
        RestoreCamera();
        if (_root != null) _root.SetActive(false);
    }

    private void OnDestroy()
    {
        RestoreCamera();
    }

    private void HijackCamera()
    {
        var b = GameBootstrap.I;
        var cam = b != null && b.Player != null ? b.Player.Cam : Camera.main;
        if (cam == null) return;
        if (_cam == cam && cam.transform.parent == null) return; // уже у нас
        _cam = cam;
        _camParent = cam.transform.parent;
        _camFov = cam.fieldOfView;
        // Фонарик игрока в меню не нужен: комната освещена своими лампами,
        // а луч из камеры выбеливал бы щиток.
        var fl = cam.transform.Find("Flashlight");
        _flashlight = fl != null ? fl.gameObject : null;
        if (_flashlight != null) _flashlight.SetActive(false);
        // Вьюмодель молотка/доски висит на камере и в меню не нужна.
        for (var i = 0; i < cam.transform.childCount; i++)
        {
            var child = cam.transform.GetChild(i);
            if (child.name.StartsWith("ViewModel_")) child.gameObject.SetActive(false);
        }
        cam.transform.SetParent(null, false);
        cam.fieldOfView = 58f;
        PlaceCamera(0f);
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
        else
        {
            // Родитель потерян — камера не должна остаться в лобби.
            var b = GameBootstrap.I;
            if (b != null && b.Player != null) b.Player.ForceCameraHome();
        }
        _cam.fieldOfView = _camFov > 1f ? _camFov : 78f;
        _cam = null;
        _camParent = null;
    }

    /// Камера в комнате меню с лёгким «дыханием»: медленный дрейф вбок и
    /// вверх-вниз, чтобы локация читалась объёмной, а не картинкой.
    /// Амплитуда маленькая — кнопки не уезжают из-под пальца.
    private void PlaceCamera(float t)
    {
        if (_cam == null) return;
        var sway = new Vector3(Mathf.Sin(t * 0.35f) * 0.14f,
                               Mathf.Sin(t * 0.23f + 1.3f) * 0.05f, 0f);
        _cam.transform.position = RoomOrigin + CamLocal + sway;
        _cam.transform.LookAt(RoomOrigin + LookLocal + sway * 0.4f);
    }

    private void Update()
    {
        if (!_visible) return;
        if (_cam != null)
            for (var i = 0; i < _cam.transform.childCount; i++)
            {
                var child = _cam.transform.GetChild(i);
                if (child.name.StartsWith("ViewModel_") && child.gameObject.activeSelf)
                    child.gameObject.SetActive(false);
            }
        _phase += Time.unscaledDeltaTime;
        PlaceCamera(_phase);

        // Трещина «дышит»: свет чуть пульсирует, как живой разлом.
        if (_crackLight != null && !_animating)
            _crackLight.intensity = 1.35f + Mathf.Sin(_phase * 2.1f) * 0.22f
                                    + Mathf.Sin(_phase * 7.7f) * 0.07f;

        if (_animating || _cam == null) return;
        if (!Input.GetMouseButtonDown(0)) return;

        var ray = _cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit hit;
        if (!Physics.Raycast(ray, out hit, 40f)) return;
        var n = hit.collider != null ? hit.collider.name : "";
        if (n == "MenuBtnStart") StartCoroutine(ActivateStart());
        else if (n == "MenuBtnSettings") { Press(_settingsBtn); if (OnSettings != null) OnSettings(); }
        else if (n == "MenuBtnQuit") { Press(_quitBtn); if (OnQuit != null) OnQuit(); }
        else if (n == "MenuBtnEditor") { Press(_editorBtn); if (OnEditor != null) OnEditor(); }
    }

    /// Короткое вдавливание кнопки при нажатии (обратная связь пальцу).
    private void Press(Transform btn)
    {
        if (btn != null) StartCoroutine(PressAnim(btn));
    }

    private System.Collections.IEnumerator PressAnim(Transform btn)
    {
        var from = btn.localPosition;
        var to = from + new Vector3(0f, 0f, 0.035f);
        var t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / 0.16f;
            var k = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
            if (btn != null) btn.localPosition = Vector3.Lerp(from, to, k);
            yield return null;
        }
        if (btn != null) btn.localPosition = from;
    }

    /// Нажатие «Начать игру»: пимпочка-рычажок сдвигается вправо по дорожке,
    /// свет щитка и трещины усиливается — и игра начинается. Время
    /// нескалированное: в меню timeScale = 0.
    private System.Collections.IEnumerator ActivateStart()
    {
        _animating = true;
        Press(_startBtn);
        const float duration = 0.55f;
        var t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / duration;
            var k = Mathf.Clamp01(t);
            var e = 1f - Mathf.Pow(1f - k, 3f); // резкий старт, мягкая остановка
            if (_knob != null)
            {
                var p = _knob.localPosition;
                _knob.localPosition = new Vector3(
                    Mathf.Lerp(_knobFromX, _knobFromX + 0.24f, e), p.y, p.z);
            }
            if (_crackLight != null) _crackLight.intensity = Mathf.Lerp(1.35f, 3.2f, e);
            if (_shieldLight != null) _shieldLight.intensity = Mathf.Lerp(1.15f, 2.2f, e);
            yield return null;
        }
        // Пауза в активированном положении, чтобы сдвиг пимпочки прочитался.
        yield return new WaitForSecondsRealtime(0.18f);
        _animating = false;
        if (OnStart != null) OnStart();
    }

    // --- Постройка комнаты ---------------------------------------------------

    private void Build()
    {
        _root = new GameObject("TitleRoom3D");
        _root.transform.position = RoomOrigin;
        var r = _root.transform;

        var carpet = Greybox.Textured("carpet", 1f, new Color(0.82f, 0.74f, 0.62f));
        var ceil = Greybox.Textured("ceiling_tiles", 1f, new Color(0.85f, 0.83f, 0.76f));
        var stucco = Greybox.Textured("stucco", 1f, new Color(0.88f, 0.84f, 0.74f));
        var stuccoDark = Greybox.Textured("stucco", 1f, new Color(0.62f, 0.59f, 0.52f));
        var wallpaper = Greybox.TexturedMatte("wallpaper", 1f, new Color(0.95f, 0.90f, 0.74f));

        // Пол и потолок.
        Uv(Greybox.BoxMat(r, "Floor", new Vector3(0f, -0.05f, 0.8f),
            new Vector3(15f, 0.1f, 14f), carpet, false), 3f);
        Uv(Greybox.BoxMat(r, "Ceiling", new Vector3(0f, 3.45f, 0.8f),
            new Vector3(15f, 0.1f, 14f), ceil, false), 1.2f);

        // Задняя стена с проёмом в коридор справа (x 2.1..3.5).
        Uv(Greybox.BoxMat(r, "BackWallL", new Vector3(-2.7f, 1.7f, 3.4f),
            new Vector3(9.6f, 3.4f, 0.2f), stucco, false), 2.4f);
        Uv(Greybox.BoxMat(r, "BackWallR", new Vector3(5.5f, 1.7f, 3.4f),
            new Vector3(4f, 3.4f, 0.2f), wallpaper, false), 2.4f);
        Uv(Greybox.BoxMat(r, "DoorLintel", new Vector3(2.8f, 2.98f, 3.4f),
            new Vector3(1.4f, 0.85f, 0.2f), wallpaper, false), 2.4f);
        // Боковые стены.
        Uv(Greybox.BoxMat(r, "LeftWall", new Vector3(-5.4f, 1.7f, 0.4f),
            new Vector3(0.2f, 3.4f, 12f), stuccoDark, false), 2.4f);
        Uv(Greybox.BoxMat(r, "RightWall", new Vector3(5.8f, 1.7f, 0.4f),
            new Vector3(0.2f, 3.4f, 12f), wallpaper, false), 2.4f);
        // Плинтусы.
        Greybox.Box(r, "SkirtBack", new Vector3(-2.7f, 0.07f, 3.28f),
            new Vector3(9.6f, 0.14f, 0.05f), new Color(0.55f, 0.50f, 0.40f), false);
        Greybox.Box(r, "SkirtRight", new Vector3(5.68f, 0.07f, 0.4f),
            new Vector3(0.05f, 0.14f, 12f), new Color(0.55f, 0.50f, 0.40f), false);

        // Коридор за проёмом: стены, дальняя стена, лампа и силуэт Гула.
        Uv(Greybox.BoxMat(r, "CorrWallL", new Vector3(2.05f, 1.7f, 6.2f),
            new Vector3(0.15f, 3.4f, 5.8f), wallpaper, false), 2.4f);
        Uv(Greybox.BoxMat(r, "CorrWallR", new Vector3(3.55f, 1.7f, 6.2f),
            new Vector3(0.15f, 3.4f, 5.8f), wallpaper, false), 2.4f);
        Uv(Greybox.BoxMat(r, "CorrEnd", new Vector3(2.8f, 1.7f, 9.1f),
            new Vector3(1.7f, 3.4f, 0.2f), stuccoDark, false), 2.4f);
        Greybox.Glow(r, "CorrLamp", new Vector3(2.8f, 3.37f, 5.4f),
            new Vector3(0.95f, 0.05f, 0.35f), new Color(0.95f, 0.96f, 0.88f), 1.5f);
        Greybox.PointLight(r, "CorrLight", new Vector3(2.8f, 2.9f, 5.4f),
            new Color(1f, 0.94f, 0.80f), 0.55f, 5.5f);
        var gul = new Color(0.03f, 0.03f, 0.035f);
        Cyl(r, "GulBody", new Vector3(2.95f, 0.85f, 8.3f), 0.21f, 1.7f, gul);
        Ball(r, "GulHead", new Vector3(2.95f, 1.86f, 8.3f), 0.17f, gul);

        // Потолочные лампы и свет комнаты.
        Greybox.Glow(r, "LampPanel1", new Vector3(-1.6f, 3.37f, 0.9f),
            new Vector3(1.5f, 0.05f, 0.45f), new Color(0.96f, 0.97f, 0.90f), 1.7f);
        Greybox.Glow(r, "LampPanel2", new Vector3(2.7f, 3.37f, -1.4f),
            new Vector3(1.5f, 0.05f, 0.45f), new Color(0.96f, 0.97f, 0.90f), 1.7f);
        Greybox.PointLight(r, "RoomLight1", new Vector3(-1.4f, 3.0f, 0.6f),
            new Color(1f, 0.93f, 0.78f), 1.05f, 10f);
        Greybox.PointLight(r, "RoomLight2", new Vector3(2.6f, 3.0f, -1.6f),
            new Color(1f, 0.95f, 0.84f), 0.85f, 9f);
        Greybox.PointLight(r, "FillLight", new Vector3(-0.6f, 2.2f, -4.6f),
            new Color(0.92f, 0.90f, 0.84f), 0.5f, 9f);

        // Листы бумаги и пятна на ковре.
        Paper(r, new Vector3(-1.7f, 0.012f, -2.4f), 24f);
        Paper(r, new Vector3(-2.3f, 0.012f, -3.4f), -12f);
        Paper(r, new Vector3(1.9f, 0.012f, -0.9f), 48f);
        Greybox.Box(r, "Stain1", new Vector3(1.2f, 0.006f, -2.8f),
            new Vector3(1.6f, 0.012f, 1.1f), new Color(0.16f, 0.12f, 0.08f), false);
        Greybox.Box(r, "Stain2", new Vector3(-3.4f, 0.006f, 0.9f),
            new Vector3(1.2f, 0.012f, 0.9f), new Color(0.18f, 0.14f, 0.09f), false);

        BuildPillar(r, wallpaper, stucco);
        BuildShield(r, stuccoDark);
        BuildEditorSign(r);
        BuildTitle(r);
    }

    /// Колонна по центру с синей светящейся трещиной.
    private void BuildPillar(Transform r, Material wallpaper, Material stucco)
    {
        var g = new GameObject("CrackPillar");
        g.transform.SetParent(r, false);
        g.transform.localPosition = new Vector3(0.62f, 0f, 0.35f);
        var p = g.transform;

        Uv(Greybox.BoxMat(p, "PillarBody", new Vector3(0f, 1.7f, 0f),
            new Vector3(0.58f, 3.4f, 0.58f), wallpaper, false), 2.4f);
        Greybox.Box(p, "PillarBase", new Vector3(0f, 0.09f, 0f),
            new Vector3(0.66f, 0.18f, 0.66f), new Color(0.55f, 0.50f, 0.40f), false);

        // Свечение разлома и ломаная трещина из наклонных сегментов.
        Greybox.Glow(p, "CrackGlowPanel", new Vector3(0f, 1.62f, -0.285f),
            new Vector3(0.22f, 1.6f, 0.03f), new Color(0.16f, 0.45f, 0.95f), 1.1f);
        var segY = new[] { 2.28f, 1.98f, 1.68f, 1.38f, 1.08f, 0.82f };
        var segX = new[] { -0.03f, 0.04f, -0.02f, 0.05f, -0.04f, 0.02f };
        var segR = new[] { 16f, -20f, 12f, -16f, 18f, -12f };
        for (var i = 0; i < segY.Length; i++)
        {
            var seg = Greybox.Glow(p, "CrackSeg" + i,
                new Vector3(segX[i], segY[i], -0.30f),
                new Vector3(0.075f, 0.36f, 0.035f), new Color(0.30f, 0.65f, 1f), 2.2f);
            seg.transform.localRotation = Quaternion.Euler(0f, 0f, segR[i]);
            var core = Greybox.Glow(p, "CrackCore" + i,
                new Vector3(segX[i], segY[i], -0.315f),
                new Vector3(0.032f, 0.34f, 0.035f), new Color(0.80f, 0.94f, 1f), 2.8f);
            core.transform.localRotation = Quaternion.Euler(0f, 0f, segR[i]);
        }
        // Сколы штукатурки над и под трещиной.
        var chipT = Greybox.BoxMat(p, "ChipTop", new Vector3(0f, 2.55f, -0.28f),
            new Vector3(0.30f, 0.22f, 0.05f), stucco, false);
        chipT.transform.localRotation = Quaternion.Euler(0f, 0f, 9f);
        var chipB = Greybox.BoxMat(p, "ChipBottom", new Vector3(0f, 0.62f, -0.28f),
            new Vector3(0.30f, 0.22f, 0.05f), stucco, false);
        chipB.transform.localRotation = Quaternion.Euler(0f, 0f, -11f);

        _crackLight = Greybox.PointLight(p, "CrackLight", new Vector3(0f, 1.62f, -0.65f),
            new Color(0.32f, 0.60f, 1f), 1.35f, 4.6f);
    }

    /// Электрощиток слева: корпус на выступающей стене, открытая дверца,
    /// трубы, знак молнии и три физические кнопки с рычажком на старте.
    private void BuildShield(Transform r, Material stuccoDark)
    {
        var g = new GameObject("Shield");
        g.transform.SetParent(r, false);
        g.transform.localPosition = new Vector3(-2.72f, 1.62f, -1.35f);
        // Лицевая сторона щитка смотрит на камеру и чуть вправо, как в референсе.
        g.transform.localRotation = Quaternion.Euler(0f, -26f, 0f);
        var s = g.transform;

        // Выступающая стена, на которой висит щиток (от пола до потолка).
        Uv(Greybox.BoxMat(s, "ShieldWall", new Vector3(-1.05f, 0.08f, 0.42f),
            new Vector3(3.1f, 3.4f, 0.28f), stuccoDark, false), 2.4f);

        var metal = new Color(0.43f, 0.44f, 0.41f);
        var metalLight = new Color(0.72f, 0.70f, 0.63f);
        var metalDark = new Color(0.26f, 0.26f, 0.25f);

        // Трубы сверху и снизу слева от корпуса.
        Cyl(s, "PipeTop1", new Vector3(-0.98f, 1.42f, 0.10f), 0.055f, 0.95f, metalDark);
        Cyl(s, "PipeTop2", new Vector3(-0.84f, 1.42f, 0.10f), 0.04f, 0.95f,
            new Color(0.34f, 0.34f, 0.35f));
        Cyl(s, "PipeBot1", new Vector3(-0.98f, -1.42f, 0.10f), 0.055f, 0.95f, metalDark);
        Cyl(s, "PipeBot2", new Vector3(-0.84f, -1.42f, 0.10f), 0.04f, 0.95f,
            new Color(0.34f, 0.34f, 0.35f));

        // Корпус и тёмная полость внутри.
        Greybox.Box(s, "ShieldBody", Vector3.zero, new Vector3(1.55f, 1.95f, 0.24f), metal, false);
        Greybox.Box(s, "ShieldCavity", new Vector3(0f, 0f, -0.125f),
            new Vector3(1.34f, 1.74f, 0.04f), new Color(0.06f, 0.055f, 0.05f), false);
        Frame3D(s, Vector3.zero, new Vector2(1.55f, 1.95f), -0.125f, 0.05f, metalDark);

        // Открытая дверца справа: петля на правом крае корпуса, панель
        // распахнута к камере, внутренняя сторона светлее, ручка у края.
        var hinge = new GameObject("DoorHinge");
        hinge.transform.SetParent(s, false);
        hinge.transform.localPosition = new Vector3(0.78f, 0f, -0.10f);
        hinge.transform.localRotation = Quaternion.Euler(0f, 68f, 0f);
        var h = hinge.transform;
        Greybox.Box(h, "ShieldDoor", new Vector3(0.66f, 0f, 0f),
            new Vector3(1.32f, 1.82f, 0.05f), metalLight, false);
        Greybox.Box(h, "DoorInner", new Vector3(0.66f, 0f, -0.035f),
            new Vector3(1.12f, 1.62f, 0.02f), new Color(0.50f, 0.49f, 0.44f), false);
        Greybox.Box(h, "DoorHandle", new Vector3(1.18f, 0f, -0.07f),
            new Vector3(0.05f, 0.26f, 0.05f), metalDark, false);
        Cyl(s, "HingeTop", new Vector3(0.79f, 0.62f, -0.10f), 0.035f, 0.24f, metalDark);
        Cyl(s, "HingeBottom", new Vector3(0.79f, -0.62f, -0.10f), 0.035f, 0.24f, metalDark);

        // Знак «молния»: жёлтый ромб и восклицательный знак.
        var warn = Greybox.Box(s, "Warning", new Vector3(-0.63f, 0.80f, -0.135f),
            new Vector3(0.17f, 0.17f, 0.02f), new Color(0.95f, 0.78f, 0.12f), false);
        warn.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        WorldText(s, "!", new Vector3(-0.63f, 0.80f, -0.155f), 0.0011f,
            new Vector2(90f, 90f), 64, new Color(0.10f, 0.09f, 0.05f));

        // Винты по углам корпуса.
        var screw = new Color(0.22f, 0.22f, 0.23f);
        CylZ(s, "Screw1", new Vector3(-0.70f, 0.90f, -0.13f), 0.028f, screw);
        CylZ(s, "Screw2", new Vector3(0.70f, 0.90f, -0.13f), 0.028f, screw);
        CylZ(s, "Screw3", new Vector3(-0.70f, -0.90f, -0.13f), 0.028f, screw);
        CylZ(s, "Screw4", new Vector3(0.70f, -0.90f, -0.13f), 0.028f, screw);

        // Тёплый свет внутри щитка: кнопки читаются, при старте усиливается.
        _shieldLight = Greybox.PointLight(s, "ShieldLight", new Vector3(0f, 0.25f, -0.75f),
            new Color(1f, 0.80f, 0.50f), 1.15f, 3.2f);

        // Три кнопки внутри щитка.
        _startBtn = ShieldButton(s, "MenuBtnStart", "Начать игру", 0.55f,
            new Color(0.14f, 0.10f, 0.03f), new Color(1f, 0.72f, 0.14f),
            new Color(1f, 0.84f, 0.38f), true);
        _settingsBtn = ShieldButton(s, "MenuBtnSettings", "Настройки", 0f,
            new Color(0.09f, 0.09f, 0.10f), new Color(0.55f, 0.57f, 0.60f),
            Color.white, false);
        _quitBtn = ShieldButton(s, "MenuBtnQuit", "Выйти", -0.55f,
            new Color(0.15f, 0.05f, 0.05f), new Color(0.88f, 0.22f, 0.18f),
            new Color(1f, 0.58f, 0.52f), false);
    }

    /// Физическая кнопка щитка: плашка с коллайдером (по ней бьёт рейкаст),
    /// светящаяся рамка, индикатор и подпись. У старта справа дорожка с
    /// пимпочкой-рычажком.
    private Transform ShieldButton(Transform s, string name, string caption, float y,
        Color bg, Color edge, Color labelColor, bool withKnob)
    {
        // Корень без масштаба: дети (рамка, подпись, рычажок) заданы в метрах,
        // а масштаб куба кнопки сплющивал их внутрь плашки (подписи не было видно).
        var root = new GameObject(name + "Root");
        root.transform.SetParent(s, false);
        root.transform.localPosition = new Vector3(0f, y, -0.17f);
        Greybox.Box(root.transform, name, Vector3.zero,
            new Vector3(1.18f, 0.44f, 0.09f), bg, true);
        var b = root.transform;

        // Светящаяся рамка по лицу кнопки.
        Greybox.Glow(b, "EdgeT", new Vector3(0f, 0.205f, -0.048f),
            new Vector3(1.18f, 0.03f, 0.012f), edge, 1.5f);
        Greybox.Glow(b, "EdgeB", new Vector3(0f, -0.205f, -0.048f),
            new Vector3(1.18f, 0.03f, 0.012f), edge, 1.5f);
        Greybox.Glow(b, "EdgeL", new Vector3(-0.575f, 0f, -0.048f),
            new Vector3(0.03f, 0.44f, 0.012f), edge, 1.5f);
        Greybox.Glow(b, "EdgeR", new Vector3(0.575f, 0f, -0.048f),
            new Vector3(0.03f, 0.44f, 0.012f), edge, 1.5f);
        // Индикаторная лампочка слева сверху.
        Greybox.Glow(b, "Led", new Vector3(-0.50f, 0.14f, -0.05f),
            new Vector3(0.045f, 0.045f, 0.015f), edge, 2.0f);

        if (withKnob)
        {
            // Подпись слева, справа дорожка тумблера с пимпочкой.
            WorldText(b, caption, new Vector3(-0.20f, 0f, -0.055f), 0.0019f,
                new Vector2(380f, 80f), 40, labelColor);
            Greybox.Box(b, "ToggleTrack", new Vector3(0.37f, 0f, -0.05f),
                new Vector3(0.36f, 0.12f, 0.025f), new Color(0.04f, 0.035f, 0.02f), false);
            Greybox.Glow(b, "TrackEdgeT", new Vector3(0.37f, 0.065f, -0.055f),
                new Vector3(0.36f, 0.014f, 0.01f), edge, 1.3f);
            Greybox.Glow(b, "TrackEdgeB", new Vector3(0.37f, -0.065f, -0.055f),
                new Vector3(0.36f, 0.014f, 0.01f), edge, 1.3f);

            var knob = Greybox.Box(b, "ToggleKnob", new Vector3(0.25f, 0f, -0.075f),
                new Vector3(0.13f, 0.20f, 0.06f), new Color(0.92f, 0.90f, 0.84f), false);
            _knob = knob.transform;
            _knobFromX = 0.25f;
            Greybox.Box(_knob, "KnobGrip1", new Vector3(-0.028f, 0f, -0.033f),
                new Vector3(0.018f, 0.13f, 0.008f), new Color(0.45f, 0.44f, 0.40f), false);
            Greybox.Box(_knob, "KnobGrip2", new Vector3(0.028f, 0f, -0.033f),
                new Vector3(0.018f, 0.13f, 0.008f), new Color(0.45f, 0.44f, 0.40f), false);
            Greybox.Glow(_knob, "KnobLight", new Vector3(0f, 0.07f, -0.033f),
                new Vector3(0.045f, 0.03f, 0.01f), new Color(1f, 0.45f, 0.10f), 2.2f);
        }
        else
        {
            WorldText(b, caption, new Vector3(0f, 0f, -0.055f), 0.0022f,
                new Vector2(450f, 80f), 46, labelColor);
        }
        return b;
    }

    /// Кнопка редактора сбоку меню: отдельная табличка на стойке справа,
    /// как просил пользователь («в меню сбоку просто»). Не в щитке, чтобы
    /// не спорить с тремя главными кнопками, но читается сразу.
    private void BuildEditorSign(Transform r)
    {
        var g = new GameObject("EditorSign");
        g.transform.SetParent(r, false);
        g.transform.localPosition = new Vector3(4.15f, 1.5f, -0.55f);
        g.transform.localRotation = Quaternion.Euler(0f, 24f, 0f);
        var s = g.transform;

        // Стойка до пола и табличка.
        Cyl(s, "SignPost", new Vector3(0f, -0.95f, 0.06f), 0.045f, 1.15f,
            new Color(0.30f, 0.30f, 0.31f));
        Greybox.Box(s, "SignBase", new Vector3(0f, -1.47f, 0.06f),
            new Vector3(0.55f, 0.07f, 0.4f), new Color(0.26f, 0.26f, 0.25f), false);

        var root = new GameObject("MenuBtnEditorRoot");
        root.transform.SetParent(s, false);
        root.transform.localPosition = Vector3.zero;
        Greybox.Box(root.transform, "MenuBtnEditor", Vector3.zero,
            new Vector3(1.25f, 0.52f, 0.09f), new Color(0.10f, 0.09f, 0.04f), true);
        _editorBtn = root.transform;
        var edge = new Color(1f, 0.85f, 0.25f);
        Greybox.Glow(_editorBtn, "EdgeT", new Vector3(0f, 0.245f, -0.048f),
            new Vector3(1.25f, 0.03f, 0.012f), edge, 1.6f);
        Greybox.Glow(_editorBtn, "EdgeB", new Vector3(0f, -0.245f, -0.048f),
            new Vector3(1.25f, 0.03f, 0.012f), edge, 1.6f);
        Greybox.Glow(_editorBtn, "EdgeL", new Vector3(-0.61f, 0f, -0.048f),
            new Vector3(0.03f, 0.52f, 0.012f), edge, 1.6f);
        Greybox.Glow(_editorBtn, "EdgeR", new Vector3(0.61f, 0f, -0.048f),
            new Vector3(0.03f, 0.52f, 0.012f), edge, 1.6f);
        // Гаечный ключ — жёлтый ромб с вырезом, читается как инструмент.
        var wrench = Greybox.Glow(_editorBtn, "Wrench", new Vector3(-0.42f, 0.02f, -0.055f),
            new Vector3(0.16f, 0.16f, 0.02f), edge, 1.8f);
        wrench.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        WorldText(_editorBtn, "РЕДАКТОР", new Vector3(0.13f, 0f, -0.055f), 0.0021f,
            new Vector2(430f, 80f), 44, new Color(1f, 0.92f, 0.55f));
        Greybox.PointLight(s, "SignLight", new Vector3(0f, 0.3f, -0.7f),
            new Color(1f, 0.85f, 0.45f), 0.7f, 2.6f);
    }

    /// Заголовок сверху: светящийся пиксельный текст с тенью, как вывеска.
    private void BuildTitle(Transform r)
    {
        WorldText(r, "BEYOND ROOMS", new Vector3(0.44f, 3.02f, -0.15f), 0.0024f,
            new Vector2(1700f, 190f), 118, new Color(0.45f, 0.32f, 0.05f, 0.9f));
        WorldText(r, "BEYOND ROOMS", new Vector3(0.40f, 3.06f, -0.20f), 0.0024f,
            new Vector2(1700f, 190f), 118, new Color(1f, 0.95f, 0.64f));
    }

    // --- Мелкие помощники ----------------------------------------------------

    private static GameObject Uv(GameObject go, float metersPerTile)
    {
        return Greybox.ApplyBoxUV(go, metersPerTile);
    }

    /// Рамка из четырёх планок на плоскости z = z вокруг центра.
    private static void Frame3D(Transform parent, Vector3 center, Vector2 size,
        float z, float thick, Color color)
    {
        Greybox.Box(parent, "FrameT", new Vector3(center.x, center.y + size.y * 0.5f - thick * 0.5f, z),
            new Vector3(size.x, thick, 0.03f), color, false);
        Greybox.Box(parent, "FrameB", new Vector3(center.x, center.y - size.y * 0.5f + thick * 0.5f, z),
            new Vector3(size.x, thick, 0.03f), color, false);
        Greybox.Box(parent, "FrameL", new Vector3(center.x - size.x * 0.5f + thick * 0.5f, center.y, z),
            new Vector3(thick, size.y, 0.03f), color, false);
        Greybox.Box(parent, "FrameR", new Vector3(center.x + size.x * 0.5f - thick * 0.5f, center.y, z),
            new Vector3(thick, size.y, 0.03f), color, false);
    }

    private static void Paper(Transform r, Vector3 pos, float yaw)
    {
        var p = Greybox.Box(r, "Paper", pos, new Vector3(0.24f, 0.008f, 0.32f),
            new Color(0.82f, 0.80f, 0.74f), false);
        p.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private static void Cyl(Transform parent, string name, Vector3 pos,
        float radius, float height, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        go.GetComponent<MeshRenderer>().sharedMaterial = Greybox.Mat(color);
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
    }

    /// Короткий цилиндр осью к зрителю (винт).
    private static void CylZ(Transform parent, string name, Vector3 pos,
        float radius, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
        go.GetComponent<MeshRenderer>().sharedMaterial = Greybox.Mat(color);
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
    }

    private static void Ball(Transform parent, string name, Vector3 pos,
        float radius, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = Vector3.one * radius * 2f;
        go.GetComponent<MeshRenderer>().sharedMaterial = Greybox.Mat(color);
        var col = go.GetComponent<Collider>();
        if (col != null) Object.Destroy(col);
    }

    /// Текст в мире: world-space Canvas с пиксельным шрифтом игры.
    /// Камера меню стоит со стороны -Z, и лицевая сторона world-space
    /// канваса смотрит именно туда без разворота (разворот на 180° давал
    /// зеркальный текст — проверено скриншотом vc23). Рейкаст не перехватывает.
    private static void WorldText(Transform parent, string text, Vector3 pos,
        float scale, Vector2 size, int fontSize, Color color)
    {
        var go = new GameObject("Text_" + text, typeof(RectTransform), typeof(Canvas));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one * scale;
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = size;

        var tgo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        tgo.transform.SetParent(go.transform, false);
        var trt = tgo.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        var t = tgo.GetComponent<Text>();
        t.text = text;
        t.font = GuiStyles.PixelFont();
        t.fontSize = fontSize;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
    }
}
