using UnityEngine;
using UnityEngine.SceneManagement;

/// ГЛАВНОЕ МЕНЮ. Простой IMGUI-экран: заголовок, Start, Quit.
public class MenuManager : MonoBehaviour
{
    private void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Музыка стартует ещё в меню и живёт при переходе в игру.
        MusicManager.Ensure();

        // Автотест и диагностика UI проскакивают меню сразу в игру.
        var args = System.Environment.GetCommandLineArgs();
        if (System.Array.IndexOf(args, "-selftest") >= 0
            || System.Array.IndexOf(args, "-uicheck") >= 0)
            StartGame();
    }

    private void OnGUI()
    {
        Fill(new Color(0.04f, 0.04f, 0.03f, 1f));

        var title = new GUIStyle(GUI.skin.label);
        title.font = GuiStyles.PixelFont();
        title.alignment = TextAnchor.MiddleCenter;
        title.fontStyle = FontStyle.Bold;
        title.fontSize = Mathf.RoundToInt(Screen.height * 0.055f);
        title.normal.textColor = new Color(0.85f, 0.72f, 0.31f);
        GUI.Label(new Rect(0f, Screen.height * 0.2f, Screen.width, Screen.height * 0.15f), "BACKROOMS: FORK", title);

        var sub = new GUIStyle(GUI.skin.label);
        sub.font = GuiStyles.PixelFont();
        sub.alignment = TextAnchor.MiddleCenter;
        sub.fontSize = Mathf.RoundToInt(Screen.height * 0.015f);
        sub.normal.textColor = new Color(0.6f, 0.6f, 0.55f);
        GUI.Label(new Rect(0f, Screen.height * 0.36f, Screen.width, Screen.height * 0.06f),
            "прототип на стандартных примитивах Unity", sub);

        var w = Mathf.Min(Screen.width * 0.3f, 360f);
        var h = Screen.height * 0.08f;
        var x = (Screen.width - w) * 0.5f;
        var start = new Rect(x, Screen.height * 0.5f, w, h);
        var quit = new Rect(x, Screen.height * 0.5f + h + 18f, w, h);

        var btn = new GUIStyle(GUI.skin.button);
        btn.font = GuiStyles.PixelFont();
        btn.fontSize = Mathf.RoundToInt(Screen.height * 0.02f);

        if (GUI.Button(start, "Start", btn)) StartGame();
        if (GUI.Button(quit, "Quit", btn)) QuitGame();
    }

    private void StartGame()
    {
        SceneManager.LoadScene("Game");
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static void Fill(Color c)
    {
        var prev = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prev;
    }
}
