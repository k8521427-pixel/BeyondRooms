using System.Collections;
using UnityEngine;

// BeyondRooms rebuild, part 1. One scene, everything built in code.
// Simple architecture on purpose: menu -> guaranteed spawn in room 0.
public class Game : MonoBehaviour
{
    enum State { Menu, Settings, Play }
    State state = State.Menu;
    CharacterController cc;
    Camera cam;
    float yaw, pitch, sens = 2.2f;
    bool inBackrooms, adminOpen, running;
    Vector2 joy; int joyId = -1, lookId = -1; Vector2 joyBase, lookLast;
    string shotMode;
    GUIStyle big, mid, btn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Game");
        go.AddComponent<Game>();
    }

    Material Mat(Color c, float emit = 0f)
    {
        var m = new Material(Shader.Find("Standard"));
        m.color = c;
        if (emit > 0) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * emit); }
        return m;
    }
    Material TexMat(string tex)
    {
        var m = new Material(Shader.Find("Standard"));
        var t = Resources.Load<Texture2D>("Textures/" + tex);
        if (t != null) { t.wrapMode = TextureWrapMode.Repeat; m.mainTexture = t; }
        return m;
    }
    void Box(string n, Vector3 p, Vector3 s, Material m, Transform parent)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = n; g.transform.SetParent(parent); g.transform.position = p; g.transform.localScale = s;
        var mm = new Material(m);
        // tile by physical size: one texture repeat per ~2.5 m, no stretching
        float u = Mathf.Max(s.x, s.z) / 2.5f;
        float v = (s.y > 1f ? s.y : Mathf.Min(s.x, s.z)) / 2.5f;
        mm.mainTextureScale = new Vector2(Mathf.Max(1f, u), Mathf.Max(1f, v));
        g.GetComponent<Renderer>().material = mm;
    }
    void Room(Vector3 o, bool back)
    {
        var root = new GameObject(back ? "Room0Backrooms" : "Room0Real").transform;
        var wall = TexMat(back ? "wallpaper_back" : "wall_real");
        var floor = TexMat(back ? "floor_back" : "floor_real");
        var ceil = TexMat(back ? "ceil_back" : "ceil_real");
        Box("floor", o + new Vector3(0,-.1f,0), new Vector3(10,.2f,10), floor, root);
        Box("ceil", o + new Vector3(0,3.1f,0), new Vector3(10,.2f,10), ceil, root);
        Box("wallN", o + new Vector3(0,1.5f,5), new Vector3(10,3,.2f), wall, root);
        Box("wallS", o + new Vector3(0,1.5f,-5), new Vector3(10,3,.2f), wall, root);
        Box("wallW", o + new Vector3(-5,1.5f,0), new Vector3(.2f,3,10), wall, root);
        Box("wallE", o + new Vector3(5,1.5f,0), new Vector3(.2f,3,10), wall, root);
        // cabinet + table silhouettes
        Box("cabinet", o + new Vector3(-3.6f,1f,3.8f), new Vector3(1.2f,2f,.7f), Mat(new Color(.35f,.25f,.18f)), root);
        Box("table", o + new Vector3(2.8f,.45f,-2.5f), new Vector3(1.8f,.9f,1f), Mat(new Color(.4f,.32f,.24f)), root);
        // crack: glowing vertical slit on north wall
        var crack = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crack.name = back ? "CrackBack" : "CrackReal";
        crack.transform.SetParent(root);
        crack.transform.position = o + new Vector3(0,1.5f,4.85f);
        crack.transform.localScale = new Vector3(.28f,2.6f,.06f);
        crack.GetComponent<Renderer>().material = Mat(new Color(.2f,.8f,1f), 2.5f);
        Destroy(crack.GetComponent<Collider>());
        var l = new GameObject("lamp").AddComponent<Light>();
        l.transform.SetParent(root); l.transform.position = o + new Vector3(0,2.8f,0);
        l.type = LightType.Point; l.range = 14; l.intensity = back ? 1.1f : 1.4f;
        l.color = back ? new Color(1f,.92f,.65f) : Color.white;
        var cl = new GameObject("cracklight").AddComponent<Light>();
        cl.transform.SetParent(root); cl.transform.position = o + new Vector3(0,1.6f,4.2f);
        cl.type = LightType.Point; cl.range = 5; cl.intensity = 1.2f; cl.color = new Color(.3f,.8f,1f);
    }

    void Start()
    {
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = 120;
        Room(Vector3.zero, false);
        Room(new Vector3(100,0,0), true);
        var p = new GameObject("Player");
        cc = p.AddComponent<CharacterController>();
        cc.height = 1.8f; cc.radius = .35f; cc.center = new Vector3(0,.9f,0);
        cam = new GameObject("Camera").AddComponent<Camera>();
        cam.transform.SetParent(p.transform);
        cam.transform.localPosition = new Vector3(0,1.62f,0);
        cam.nearClipPlane = .05f;
        p.AddComponent<AudioListener>();
        SpawnReal();
        foreach (var a in System.Environment.GetCommandLineArgs())
            if (a.StartsWith("-shot")) shotMode = a;
        Debug.Log("ARGS " + string.Join(",", System.Environment.GetCommandLineArgs())); if (shotMode != null) { if (shotMode=="-shotgame") StartGame(); if (shotMode=="-shotback"){StartGame();Teleport(true);} if (shotMode=="-shotmobile"){StartGame();forceMobile=true;} shotAt = Time.realtimeSinceStartup + 2f; }
    }
    IEnumerator Shot()
    {
        if (shotMode == "-shotgame") StartGame();
        if (shotMode == "-shotback") { StartGame(); Teleport(true); }
        if (shotMode == "-shotmobile") { StartGame(); forceMobile = true; }
        yield return new WaitForSecondsRealtime(1.5f);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, shotMode + ".png"));
        yield return new WaitForSecondsRealtime(.5f);
        Application.Quit();
    }
    bool forceMobile;
    void SpawnReal()
    {
        cc.enabled = false;
        cc.transform.position = new Vector3(0,0,-3.5f);
        yaw = 0; pitch = 0; inBackrooms = false;
        cc.enabled = true;
    }
    void Teleport(bool back)
    {
        cc.enabled = false;
        cc.transform.position = new Vector3(back ? 100 : 0, 0, 3.2f);
        yaw = 180; pitch = 0; inBackrooms = back;
        cc.enabled = true;
    }
    void StartGame()
    {
        state = State.Play;
        SpawnReal(); // guaranteed: room 0, never menu/lobby
    }

    float shotAt = -1; bool shotDone;
    void Update()
    {
        if (shotAt > 0 && Time.realtimeSinceStartup > shotAt && !shotDone)
        { shotDone = true; ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, shotMode + ".png")); }
        if (shotDone && Time.realtimeSinceStartup > shotAt + 1f) Application.Quit();
        if (state != State.Play) return;
        // crack touch
        var pos = cc.transform.position;
        float cx = inBackrooms ? 100 : 0;
        if (Mathf.Abs(pos.x - cx) < .8f && pos.z > 4.1f) Teleport(!inBackrooms);
        Vector2 move = Vector2.zero;
        if (Input.GetKey(KeyCode.W)) move.y += 1;
        if (Input.GetKey(KeyCode.S)) move.y -= 1;
        if (Input.GetKey(KeyCode.A)) move.x -= 1;
        if (Input.GetKey(KeyCode.D)) move.x += 1;
        move += joy;
        if (move.sqrMagnitude > 1) move.Normalize();
        bool run = running || Input.GetKey(KeyCode.LeftShift);
        var fwd = Quaternion.Euler(0,yaw,0) * Vector3.forward;
        var right = Quaternion.Euler(0,yaw,0) * Vector3.right;
        cc.Move((fwd * move.y + right * move.x) * (run ? 6f : 3.6f) * Time.deltaTime + Vector3.down * 2f * Time.deltaTime);
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            yaw += Input.GetAxis("Mouse X") * sens;
            pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * sens, -85, 85);
        }
        if (Input.GetKeyDown(KeyCode.Escape)) { state = State.Menu; Cursor.lockState = CursorLockMode.None; }
        cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
    }

    void OnGUI()
    {
        if (big == null)
        {
            big = new GUIStyle(GUI.skin.label) { fontSize = 54, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = new Color(1f,.85f,.4f);
            mid = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
            mid.normal.textColor = Color.white;
            btn = new GUIStyle(GUI.skin.button) { fontSize = 30 };
        }
        float W = Screen.width, H = Screen.height;
        if (state == State.Menu)
        {
            GUI.color = new Color(0,0,0,.55f); GUI.DrawTexture(new Rect(0,0,W,H), Texture2D.whiteTexture); GUI.color = Color.white;
            GUI.Label(new Rect(0,H*.12f,W,80), "BeyondRooms", big);
            GUI.Label(new Rect(0,H*.12f+80,W,40), "комната 0 ждёт", mid);
            if (GUI.Button(new Rect(W/2-180,H*.42f,360,76), "Начать игру", btn)) StartGame();
            if (GUI.Button(new Rect(W/2-180,H*.42f+96,360,76), "Настройки", btn)) state = State.Settings;
            if (GUI.Button(new Rect(W/2-180,H*.42f+192,360,76), "Выйти", btn)) Application.Quit();
            return;
        }
        if (state == State.Settings)
        {
            GUI.color = new Color(0,0,0,.7f); GUI.DrawTexture(new Rect(0,0,W,H), Texture2D.whiteTexture); GUI.color = Color.white;
            GUI.Label(new Rect(0,H*.15f,W,60), "Настройки", big);
            GUI.Label(new Rect(W/2-220,H*.35f,440,40), "Чувствительность: " + sens.ToString("0.0"), mid);
            sens = GUI.HorizontalSlider(new Rect(W/2-220,H*.35f+55,440,40), sens, .5f, 5f);
            if (GUI.Button(new Rect(W/2-180,H*.55f,360,76), "Назад", btn)) state = State.Menu;
            return;
        }
        // Play HUD
        GUI.Label(new Rect(0,10,W,36), inBackrooms ? "Бэкрумс — комната 0" : "Комната 0", mid);
        bool mobile = forceMobile || Application.isMobilePlatform || Input.touchCount > 0;
        // ADM always visible, semi-transparent
        GUI.color = new Color(1,1,1,.75f);
        if (GUI.Button(new Rect(W-150,16,134,64), "ADM", btn)) adminOpen = !adminOpen;
        GUI.color = Color.white;
        if (adminOpen)
        {
            GUI.color = new Color(0,0,0,.6f); GUI.DrawTexture(new Rect(W-330,92,314,240), Texture2D.whiteTexture); GUI.color = Color.white;
            if (GUI.Button(new Rect(W-314,104,282,60), "В бэкрумс", btn)) Teleport(true);
            if (GUI.Button(new Rect(W-314,176,282,60), "В реальную", btn)) Teleport(false);
            if (GUI.Button(new Rect(W-314,248,282,60), "В меню", btn)) { state = State.Menu; adminOpen = false; }
        }
        if (!mobile)
        {
            GUI.Label(new Rect(0,H-44,W,36), "WASD + мышь (клик — захват), Shift — бег, Esc — меню", mid);
            if (Event.current.type == EventType.MouseDown && Cursor.lockState != CursorLockMode.Locked
                && Event.current.mousePosition.x < W-160)
                Cursor.lockState = CursorLockMode.Locked;
            return;
        }
        // Mobile: joystick left, look swipe right, semi-transparent buttons
        HandleTouches();
        GUI.color = new Color(1,1,1,.28f);
        GUI.DrawTexture(new Rect(50,H-270,220,220), Texture2D.whiteTexture);
        GUI.color = new Color(1,1,1,.5f);
        GUI.DrawTexture(new Rect(50+75+joy.x*65,H-270+75-joy.y*65,70,70), Texture2D.whiteTexture);
        GUI.color = new Color(1,1,1,.65f);
        if (GUI.RepeatButton(new Rect(W-190,H-270,150,110), "БЕГ", btn)) running = true; else if (Event.current.type == EventType.MouseUp) running = false;
        if (GUI.Button(new Rect(W-190,H-140,150,110), "РУКА", btn)) { /* part 2: grab */ }
        GUI.color = Color.white;
    }
    void HandleTouches()
    {
        for (int i = 0; i < Input.touchCount; i++)
        {
            var t = Input.GetTouch(i);
            Vector2 p = new Vector2(t.position.x, Screen.height - t.position.y);
            if (t.phase == TouchPhase.Began)
            {
                if (p.x < Screen.width * .45f && joyId < 0) { joyId = t.fingerId; joyBase = p; }
                else if (lookId < 0 && p.x < Screen.width - 210) { lookId = t.fingerId; lookLast = p; }
            }
            else if (t.phase == TouchPhase.Moved)
            {
                if (t.fingerId == joyId)
                {
                    joy = new Vector2((p.x-joyBase.x)/90f, -(p.y-joyBase.y)/90f);
                    if (joy.sqrMagnitude > 1) joy.Normalize();
                }
                if (t.fingerId == lookId)
                {
                    yaw += (p.x-lookLast.x) * .25f * sens;
                    pitch = Mathf.Clamp(pitch + (p.y-lookLast.y) * .25f * sens, -85, 85);
                    lookLast = p;
                }
            }
            else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
            {
                if (t.fingerId == joyId) { joyId = -1; joy = Vector2.zero; }
                if (t.fingerId == lookId) lookId = -1;
            }
        }
    }
}
