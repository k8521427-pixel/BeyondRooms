using UnityEngine;

/// First-person контроллер: движение, мышь, прыжок.
/// CharacterController + плавное ускорение/замедление, инерция, реалистичный
/// прыжок с мягким приземлением, покачивание головы и лёгкая тряска камеры.
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public const float EyeHeight = 1.62f;
    public const float WalkSpeed = 2.7f;
    public const float RunSpeed = 4.4f;
    public const float Gravity = 19f;
    public const float JumpVelocity = 4.4f;

    /// Минимальная скорость падения, с которой слышен удар при приземлении.
    /// Высота прыжка даёт удар примерно 4.4–5.2 м/с, поэтому порог ниже этого,
    /// но выше «спуска на ступеньку». Слишком высокий порог глушил звук совсем.
    private const float LandSoundSpeed = 2.2f;

    /// Скорость падения, при которой удар приземления считается максимальным.
    /// Порог высокий намеренно: маленький прыжок (≈4.5 м/с) попадает в
    /// начало шкалы и звучит почти тихо, громко становится только при
    /// падении с реальной высоты.
    private const float LandSoundFull = 21f;
    public const float MouseSens = 0.0022f;

    /// Ключ сохранения чувствительности обзора.
    private const string KeySens = "mouse_sens";

    /// Множитель чувствительности мыши (1 — исходная скорость обзора).
    /// Меняется из настроек, хранится в PlayerPrefs.
    public static float MouseSensitivity
    {
        get
        {
            if (!PlayerPrefs.HasKey(KeySens)) PlayerPrefs.SetFloat(KeySens, 1f);
            return Mathf.Clamp(PlayerPrefs.GetFloat(KeySens, 1f), 0.2f, 4f);
        }
    }

    /// Применить новую чувствительность (из SettingsUI).
    public static void SetMouseSensitivity(float v)
    {
        PlayerPrefs.SetFloat(KeySens, Mathf.Clamp(v, 0.2f, 4f));
        PlayerPrefs.Save();
    }

    // Приседание (Shift). Ниже глаз, ниже рост и медленнее шаг.
    public const float CrouchEyeHeight = 0.95f;
    public const float CrouchSpeed = 1.3f;
    public const float CrouchHeight = 1.1f;      // высота CharacterController в приседе

    // Плавность движения.
    private const float GroundAccel = 24f;   // ускорение на земле
    private const float AirAccel = 6f;       // ускорение в воздухе (меньше)
    private const float Friction = 14f;      // гашение при отпускании клавиш

    /// Время «прощения» после схода с края: если игрок шагнул с бортика и
    /// нажал прыжок в этот короткий промежуток, прыжок всё равно сработает.
    /// Без этого прыжок у края «съедался»: ноги уже не на земле, и нажатие
    /// пропадало впустую.
    private const float CoyoteTime = 0.12f;

    /// Прыжок, нажатый чуть раньше касания земли, не теряется — он сработает
    /// в течение этого окна. Иначе при быстром беге нажатие перед посадкой
    /// просто игнорировалось.
    private const float JumpBufferTime = 0.15f;

    // Тряска камеры.
    private const float CameraShakeAmp = 0.015f;   // амплитуда вертикальной тряски
    private const float StrafeShake = 0.010f;      // боковой сдвиг при беге/повороте
    private const float RollShake = 0.8f;          // крен от бега и поворотов (градусы)

    public bool LookEnabled = true;
    public bool MoveEnabled = true;
    public bool Captured = true;

    /// Множитель скорости (админ-меню). 1 — обычная скорость.
    public float SpeedMultiplier = 1f;

    /// Флай-мод (админ): свободный полёт сквозь стены — коллизия отключена,
    /// камера летит туда, куда смотришь (Space — вверх, Ctrl — вниз).
    public bool FlyMode;            // состояние
    private bool _flyApplied;      // коллайдер уже отключён под флай

    /// Тестовый прогон: водит вперёд без нажатий. Ставится только из автотеста.
    public bool DriveForward;

    /// Точка возврата, если игрок всё же провалился сквозь пол.
    public Vector3 SpawnPos = new Vector3(0f, 0.2f, 3.5f);
    public float SpawnYaw = 180f;

    /// Камера игрока.
    public Camera Cam
    {
        get { return _cam; }
    }

    private CharacterController _cc;
    private Transform _head;
    private Camera _cam;
    private Vector3 _vel;
    private float _yaw;
    private float _pitch;
    private float _bob;            // фаза покачивания головы
    private float _shakePhase;     // фаза тряски
    private float _lastSpeed;      // скорость прошлого кадра (для прыжка из бега)
    private bool _mouseAxesOk = true;
    private bool _grounded;
    private MobileInput _mi;
    private bool _wasGrounded = true;
    private float _stepTimer = 0.1f;   // таймер шага
    private float _landKick;       // отдача камеры при приземлении
    private float _fallSpeed;     // пик скорости падения за время полёта
    private float _roll;           // плавный крен камеры (ходьба/бег)
    private bool _crouch;          // Shift зажат — присед
    private float _crouchT;        // 0..1 сглаженный переход в присед
    private float _coyoteTimer;    // сколько ещё разрешён прыжок после схода с края
    private float _jumpBuffer;     // сколько ещё живёт нажатие прыжка

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();
        _cc.height = 1.8f;
        _cc.radius = 0.34f;
        _cc.center = new Vector3(0f, 0.9f, 0f);
        _cc.slopeLimit = 50f;
        _cc.stepOffset = 0.45f;
        _cc.skinWidth = 0.03f;
        _yaw = transform.eulerAngles.y;
        BuildRig();
    }

    private void BuildRig()
    {
        var headGo = new GameObject("Head");
        headGo.transform.SetParent(transform, false);
        headGo.transform.localPosition = new Vector3(0f, EyeHeight, 0f);
        _head = headGo.transform;

        var camGo = new GameObject("Camera");
        camGo.transform.SetParent(_head, false);
        camGo.tag = "MainCamera";
        _cam = camGo.AddComponent<Camera>();
        _cam.fieldOfView = 78f;
        _cam.nearClipPlane = 0.05f;
        _cam.farClipPlane = 300f;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        // Цвет фона совпадает с цветом тумана: дальние проёмы и щели
        // растворяются в темноте, а не светятся серым.
        _cam.backgroundColor = new Color(0.045f, 0.048f, 0.06f);
        // HDR: без него яркие лампы «срезаются» в белый и bloom-эффект на будущее
        // невозможен. На мобильном GLES3 HDR-буфер поддерживается.
        _cam.allowHDR = true;
        _cam.allowMSAA = true;

        // Слушатель звука — на камере игрока: 3D-звуки (гул Гула, шаги,
        // броски) должны считаться от головы, а не от начала координат.
        camGo.AddComponent<AudioListener>();

        // Постобработка (пикселизация/квантование/виньетка).
        camGo.AddComponent<PostFX>();

        // Фонарик в руках: узкий тёплый луч, направленный туда, куда смотрит
        // игрок. Освещение комнат намеренно тёмное, и именно фонарик
        // выхватывает из темноты стены, мебель и монстра; комнатные лампы
        // дают лишь тусклые пятна-ориентиры. Луч сдвинут чуть вправо-вниз,
        // как настоящий фонарь в руке, но направлен параллельно взгляду.
        var fl = new GameObject("Flashlight");
        fl.transform.SetParent(camGo.transform, false);
        fl.transform.localPosition = new Vector3(0.14f, -0.12f, 0.12f);
        fl.transform.localRotation = Quaternion.identity;
        var fll = fl.AddComponent<Light>();
        fll.type = LightType.Spot;
        fll.color = new Color(1f, 0.93f, 0.78f);
        // Широкий внешний конус и узкое ядро: центр пятна яркий, а к краям
        // свет плавно рассеивается в темноту, без резкой границы луча.
        // innerSpotAngle намеренно малый: чем уже ядро полной яркости, тем
        // шире зона спада между ядром и краем конуса — пятно на стене
        // затухает градиентом, а не обрывается кольцом. Внешний угол шире,
        // чтобы край луча уходил в темноту постепенно.
        fll.intensity = 0.62f;
        fll.range = 26f;
        fll.spotAngle = 96f;
        fll.innerSpotAngle = 18f;
        fll.shadows = LightShadows.Hard;
        fll.shadowStrength = 0.85f;
        fll.shadowResolution = UnityEngine.Rendering.LightShadowResolution.Medium;
        fll.shadowBias = 0.02f;
        fll.shadowNormalBias = 0.35f;
        fll.shadowNearPlane = 0.05f;
        fll.renderMode = LightRenderMode.ForcePixel;
        fl.AddComponent<Flashlight>();
    }

    private void OnEnable()
    {
        Capture(true);
    }

    public void Capture(bool on)
    {
        Captured = on;

        // В мобильном режиме курсор всегда свободен: им тянут джойстик и жмут
        // экранные кнопки. Иначе мышь нужно запереть (обзор от движения мыши).
        if (UseMobile)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }

        Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !on;
    }

    private void Update()
    {
        ReadMouse();
        ApplyLook();
        // Ограничиваем шаг симуляции. На телефоне первый кадр после загрузки
        // и просадки бывают очень длинными: при dt = 0.05 и падении на
        // предельных 25 м/с игрок за один шаг проваливался бы на 1.25 м —
        // этого хватало, чтобы проскочить середину тонкой плиты пола.
        // 0.033 с даёт максимум ~0.8 м, а пол теперь ещё и толстый.
        Move(Mathf.Min(Time.deltaTime, 0.033f));
    }

    /// Мышь: оси "Mouse X/Y" из дефолтного InputManager (чувствительность 0.1),
    /// поэтому делим на 0.1, чтобы снова получить пиксели.
    private void ReadMouse()
    {
        if (!LookEnabled || !Captured) return;

        // Мобильный режим (тач или тестовый показ на ПК): обзор идёт из
        // MobileInput, обычную мышь не читаем.
        if (UseMobile)
        {
            if (_mi.LookDX != 0f || _mi.LookDY != 0f)
                MouseLook(_mi.LookDX, _mi.LookDY);
            return;
        }

        if (!_mouseAxesOk) return;
        float mx;
        float my;
        try
        {
            mx = Input.GetAxis("Mouse X") / 0.1f;
            my = Input.GetAxis("Mouse Y") / 0.1f;
        }
        catch (System.Exception)
        {
            _mouseAxesOk = false;
            return;
        }
        MouseLook(mx, my);
    }

    /// Активен ли мобильный слой ввода. Компонент ищем лениво: он добавляется
    /// после PlayerController, поэтому в Awake его ещё нет.
    private bool UseMobile
    {
        get
        {
            if (_mi == null) _mi = GetComponent<MobileInput>();
            return _mi != null && _mi.Active;
        }
    }

    private void ApplyLook()
    {
        transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        if (_head != null) _head.localRotation = Quaternion.Euler(_pitch + _roll * 0.4f, 0f, _roll);
    }

    /// Принудительно задаёт направление взгляда.
    ///
    /// Нужно для отладочных снимков: посмотреть на верх стены или в потолок,
    /// не трогая мышь. Обычный LookEnabled здесь не годится — он выключает
    /// обработку ввода целиком, но не даёт задать угол.
    public void SetView(float yaw, float pitch)
    {
        _yaw = yaw;
        _pitch = Mathf.Clamp(pitch, -88f, 88f);
        ApplyLook();
    }

    private void Move(float dt)
    {
        if (FlyMode)
        {
            FlyMove(dt);
            return;
        }
        if (_flyApplied)   // вышли из флай-мода — вернуть коллизию
        {
            _cc.enabled = true;
            _flyApplied = false;
        }

        _grounded = CheckGround();

        // Таймеры прыжка: сход с края и нажатие чуть раньше посадки.
        if (_grounded) _coyoteTimer = CoyoteTime;
        else _coyoteTimer -= dt;

        // --- Гравитация и прыжок ---
        if (!_grounded)
        {
            _vel.y -= Gravity * dt;
            if (_vel.y < -25f) _vel.y = -25f;   // предел скорости падения
            // Запоминаем пик скорости падения ПОКА летим: ниже, при касании
            // земли, вертикальная скорость уже прижата к -2 и настоящей
            // скорости удара не показывает.
            if (-_vel.y > _fallSpeed) _fallSpeed = -_vel.y;
        }
        else if (_vel.y < 0f)
        {
            _vel.y = -2f;   // прижимаем к земле
        }

        // Присед (Shift). Удерживая — рост и глаза ниже, шаг медленнее.
        // Прыгать в приседе нельзя, пока не встанешь.
        var mobileCrouch = _mi != null && _mi.Active && _mi.Crouch;
        var wantCrouch = MoveEnabled && (UseMobile ? mobileCrouch
            : Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl));
        // Встать можно только если над головой есть место: иначе рост
        // CharacterController вырастал внутрь потолка или перегородки, и
        // игрока выталкивало вверх или заклинивало в геометрии.
        if (!wantCrouch && !CanStandUp()) wantCrouch = true;
        _crouch = wantCrouch;
        _crouchT = Mathf.MoveTowards(_crouchT, _crouch ? 1f : 0f, dt * 6f);

        // Коллайдер тоже ниже в приседе (низ на полу, центр — половина роста).
        var h = Mathf.Lerp(1.8f, CrouchHeight, _crouchT);
        _cc.height = h;
        _cc.center = new Vector3(0f, h * 0.5f, 0f);

        // Прыжок: чем быстрее бежишь, тем выше и дальше (инерция сохраняется).
        // Нажатие запоминается на короткое время: если игрок жмёт чуть раньше
        // касания земли, прыжок не теряется.
        if (MoveEnabled && (UseMobile ? _mi.Jump : Input.GetKeyDown(KeyCode.Space)))
            _jumpBuffer = JumpBufferTime;
        else
            _jumpBuffer -= dt;

        // Прыжок разрешён и сразу после схода с края (CoyoteTime), поэтому у
        // бортика он не «съедается» тем, что ноги уже не на земле.
        if (_jumpBuffer > 0f && _coyoteTimer > 0f && !_crouch)
        {
            _vel.y = JumpVelocity * (1f + 0.18f * (_lastSpeed / RunSpeed));
            _jumpBuffer = 0f;
            _coyoteTimer = 0f;      // второй прыжок в воздухе невозможен
            _grounded = false;
            // Звука на отталкивании нет — он только на приземлении.
        }

        var ix = 0f;
        var iz = DriveForward ? 1f : 0f;
        if (MoveEnabled)
        {
            if (UseMobile)
            {
                // Мобильное управление: джойстик уже даёт готовые оси.
                ix = _mi.MoveX;
                iz = _mi.MoveZ;
            }
            else
            {
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) iz += 1f;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) iz -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) ix += 1f;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) ix -= 1f;
            }
        }

        var wish = transform.right * ix + transform.forward * iz;
        wish.y = 0f;
        var mag = wish.magnitude;
        if (mag > 0.001f) wish /= mag;
        var running = UseMobile ? (_mi != null && _mi.Sprint)
            : (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        // Присед замедляет шаг и отменяет бег.
        var speed = _crouch ? CrouchSpeed
            : (running ? RunSpeed : WalkSpeed);
        speed *= Mathf.Max(0.1f, SpeedMultiplier);
        var target = wish * speed;

        var hv = new Vector3(_vel.x, 0f, _vel.z);
        var accel = _grounded ? GroundAccel : AirAccel;
        hv = Vector3.MoveTowards(hv, target, accel * dt);
        if (mag < 0.001f && _grounded)
            hv = Vector3.MoveTowards(hv, Vector3.zero, Friction * dt);
        _vel.x = hv.x;
        _vel.z = hv.z;
        _lastSpeed = hv.magnitude;

        _cc.Move(_vel * dt);

        // Страховка: если всё-таки улетели ниже мира — возвращаем на спавн.
        if (transform.position.y < -8f)
        {
            Teleport(SpawnPos, SpawnYaw);
            return;
        }

        // --- Прыжок/приземление: отдача камеры ---
        var justLanded = _grounded && !_wasGrounded && _vel.y <= 0f;
        if (justLanded)
            _landKick = Mathf.Clamp01(_fallSpeed / 8f);   // падали — отдача
        else if (_grounded)
            _landKick = Mathf.Lerp(_landKick, 0f, dt * 7f);
        _wasGrounded = _grounded;

        // Звук приземления — только при настоящем падении, и громкость зависит от
        // высоты: короткий прыжок — тихий щелчок, падение с края — глухой удар.
        if (justLanded)
        {
            if (_fallSpeed > LandSoundSpeed && Sfx.I != null)
                Sfx.I.Jump(Mathf.InverseLerp(LandSoundSpeed, LandSoundFull, _fallSpeed));
            _fallSpeed = 0f;
        }

        UpdateFootsteps(dt);
        UpdateHead(dt, hv.magnitude);
    }

    /// Флай-мод: свободный полёт в направлении взгляда сквозь стены.
    /// CharacterController отключается, позиция задаётся напрямую.
    private void FlyMove(float dt)
    {
        if (!_flyApplied)
        {
            _cc.enabled = false;
            _flyApplied = true;
            _vel = Vector3.zero;
        }

        var ix = 0f;
        var iz = 0f;
        var up = 0f;
        if (MoveEnabled)
        {
            if (UseMobile)
            {
                ix = _mi.MoveX;
                iz = _mi.MoveZ;
            }
            else
            {
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) iz += 1f;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) iz -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) ix += 1f;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) ix -= 1f;
                if (Input.GetKey(KeyCode.Space)) up += 1f;
                // В полёте Ctrl — вниз (та же клавиша, что присед), Shift — ускорение.
                if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) up -= 1f;
            }
        }

        var cam = _cam != null ? _cam.transform : transform;
        // Летим туда, куда смотрим (с учётом наклона вверх/вниз).
        var fwd = cam.forward;
        var right = cam.right;
        var dir = right * ix + fwd * iz + Vector3.up * up;
        if (dir.sqrMagnitude > 0.001f) dir.Normalize();

        var running = UseMobile ? (_mi != null && _mi.Sprint)
            : (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        var baseSpeed = running ? RunSpeed : WalkSpeed;
        var speed = baseSpeed * Mathf.Max(0.1f, SpeedMultiplier) * 2.2f;   // полёт чуть быстрее

        transform.position += dir * speed * dt;
        _lastSpeed = 0f;
    }

    /// Шаги: интервал зависит от скорости — при беге они чаще.
    private void UpdateFootsteps(float dt)
    {
        if (!_grounded || _lastSpeed < 0.7f)
        {
            _stepTimer = 0.1f;                 // первый шаг почти сразу после старта
            // Стоим — текущий шаг должен тут же смолкнуть, иначе «звук идёт
            // дальше», хотя игрок уже стоит.
            if (Sfx.I != null) Sfx.I.StopStep();
            return;
        }

        _stepTimer -= dt;
        if (_stepTimer > 0f) return;

        _stepTimer = Mathf.Lerp(0.58f, 0.34f, Mathf.InverseLerp(1.5f, RunSpeed, _lastSpeed));
        if (Sfx.I != null) Sfx.I.Step();
    }

    /// Покачивание головы + лёгкая тряска камеры при ходьбе/беге.
    private void UpdateHead(float dt, float planar)
    {
        if (_head == null) return;

        // Базовая позиция головы (с амплитудой шага).
        var moving = _grounded && planar > 0.4f;
        float heightJitter = 0f;
        float sideJitter = 0f;
        float roll = 0f;

        if (moving)
        {
            _bob += dt * planar * 2.2f;
            // Продольное покачивание (шаги) + поперечное (раскачка плеч).
            heightJitter = Mathf.Sin(_bob * 2f) * 0.016f;
            sideJitter = Mathf.Sin(_bob) * 0.012f;
            // Крен корпуса при ходьбе и беге.
            var speedNorm = Mathf.Clamp01(planar / RunSpeed);
            roll = Mathf.Sin(_bob) * RollShake * (0.4f + 0.6f * speedNorm);
        }
        else
        {
            _bob = Mathf.Lerp(_bob, 0f, dt * 5f);
        }

        // Тряска: случайный белый шум + медленная волна. Сильнее при беге.
        var amp = CameraShakeAmp * (0.5f + 0.5f * Mathf.Clamp01(planar / RunSpeed));
        _shakePhase += dt * (9f + planar * 1.6f);
        var noise = Mathf.PerlinNoise(_shakePhase, 0f) * 2f - 1f;
        var heightShake = noise * amp + heightJitter;
        var sideShake = (Mathf.PerlinNoise(_shakePhase + 7f, 0f) * 2f - 1f) * amp * 0.7f + sideJitter;

        // Отдача при приземлении.
        heightShake -= _landKick * 0.05f;

        var p = _head.localPosition;
        var eye = Mathf.Lerp(EyeHeight, CrouchEyeHeight, _crouchT);
        var targetY = eye + heightShake;
        var targetX = sideShake * (planar > 0.4f ? 1f : 0f);
        _head.localPosition = Vector3.Lerp(
            new Vector3(p.x, p.y, p.z),
            new Vector3(targetX, targetY, 0f),
            Mathf.Min(1f, dt * 10f));

        // Крен камеры ходьбы/бега, плавно.
        _roll = Mathf.Lerp(_roll, roll, dt * 8f);
    }

    /// Надёжная проверка земли. Одного CharacterController.isGrounded мало:
    /// при очень высоком FPS (в batch-режиме) шаг вниз получается меньше
    /// skinWidth, и флаг начинает мигать. Поэтому дополнительно светим луч вниз.
    private bool CheckGround()
    {
        if (_cc.isGrounded) return true;
        var origin = transform.position + Vector3.up * 0.15f;
        return Physics.Raycast(origin, Vector3.down, 0.25f, ~0, QueryTriggerInteraction.Ignore);
    }

    /// Есть ли над игроком место, чтобы встать в полный рост.
    ///
    /// Проверяем коробом от макушки приседа до макушки стоя: если он во что-то
    /// упирается (перегородка, потолок, полка), вставать нельзя — иначе
    /// CharacterController вырастает внутрь геометрии.
    private bool CanStandUp()
    {
        if (_cc == null) return true;
        var foot = _cc.center.y - _cc.height * 0.5f;      // низ капсулы в локальных координатах
        var standTop = foot + 1.8f;                        // макушка в полный рост
        var crouchTop = foot + CrouchHeight;               // текущая макушка
        var grow = standTop - crouchTop;
        if (grow <= 0.01f) return true;

        var center = transform.position
            + Vector3.up * (crouchTop + grow * 0.5f);
        var half = new Vector3(_cc.radius * 0.95f, grow * 0.5f, _cc.radius * 0.95f);
        var n = Physics.OverlapBoxNonAlloc(center, half, _standHits, Quaternion.identity,
            ~0, QueryTriggerInteraction.Ignore);
        for (var i = 0; i < n; i++)
        {
            var c = _standHits[i];
            if (c == null || c.isTrigger) continue;
            if (c.transform == transform) continue;         // собственный контроллер
            return false;
        }
        return true;
    }

    private static readonly Collider[] _standHits = new Collider[8];

    // --- Внешнее управление ------------------------------------------------

    public void Freeze()
    {
        MoveEnabled = false;
        LookEnabled = false;
        _vel = Vector3.zero;
    }

    public void Unfreeze()
    {
        MoveEnabled = true;
        LookEnabled = true;
    }

    /// Камера гарантированно на голове игрока. Меню/редактор уводят её
    /// в свою локацию; если исходный родитель потерян, без этого игрок
    /// «спавнился в лобби»: тело в комнате, а вид из меню.
    public void ForceCameraHome()
    {
        if (_cam == null || _head == null) return;
        _cam.transform.SetParent(_head, false);
        _cam.transform.localPosition = Vector3.zero;
        _cam.transform.localRotation = Quaternion.identity;
        if (_cam.fieldOfView < 60f) _cam.fieldOfView = 78f;
    }

    public void Teleport(Vector3 pos, float yaw)
    {
        if (_cc != null) _cc.enabled = false;
        transform.position = pos;
        if (_cc != null) _cc.enabled = true;
        _vel = Vector3.zero;
        _yaw = yaw;
        _pitch = 0f;
        _landKick = 0f;
        _coyoteTimer = 0f;      // после переноса прыжок только с земли
        _jumpBuffer = 0f;
        ApplyLook();
    }

    public void MouseLook(float mxPixels, float myPixels)
    {
if (!LookEnabled || !Captured) return;
        // Чувствительность из настроек — умножаем базовую.
        var sens = MouseSens * MouseSensitivity;
        // Unity: ось X — вправо, ось Y — вверх.
        _yaw += mxPixels * sens * Mathf.Rad2Deg;
        _pitch = Mathf.Clamp(_pitch - myPixels * sens * Mathf.Rad2Deg, -88f, 88f);
    }

    /// true, если игрок стоит на поверхности.
    public bool Grounded
    {
        get { return _grounded; }
    }
}
