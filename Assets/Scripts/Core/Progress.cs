using UnityEngine;

/// Постоянные результаты прохождения между запусками (PlayerPrefs).
///
/// Раньше игра ничего не помнила: закрыл — и рекордов нет. Здесь храним три
/// вещи, которые не зависят от состояния комнат и потому безопасны для
/// сохранения: сколько раз играли, до какой комнаты доходили и лучшее время.
///
/// Полное сохранение «посередине» (расстановка тумб, положение блоков) сюда
/// сознательно НЕ входит: блоки — физические тела, и восстановление их позиций
/// после перезапуска дало бы рассинхрон с логикой уровня.
public static class Progress
{
    private const string KeyBestTime = "prog_best_time";
    private const string KeyDeepest = "prog_deepest";
    private const string KeyRuns = "prog_runs";
    private const string KeyWins = "prog_wins";

    /// Лучшее (наименьшее) время прохождения в секундах. 0 — ещё не проходили.
    public static float BestTime { get { return PlayerPrefs.GetFloat(KeyBestTime, 0f); } }

    /// Самая глубокая достигнутая комната, считая с 1. 0 — ещё не играли.
    public static int Deepest { get { return PlayerPrefs.GetInt(KeyDeepest, 0); } }

    /// Сколько раз запускали игру.
    public static int Runs { get { return PlayerPrefs.GetInt(KeyRuns, 0); } }

    /// Сколько раз дошли до конца.
    public static int Wins { get { return PlayerPrefs.GetInt(KeyWins, 0); } }

    public static void StartRun()
    {
        PlayerPrefs.SetInt(KeyRuns, Runs + 1);
        PlayerPrefs.Save();
    }

    /// Отмечает самую глубокую достигнутую комнату (номер с 1).
    public static void ReachStage(int stageIndex)
    {
        var reached = stageIndex + 1;
        if (reached <= Deepest) return;
        PlayerPrefs.SetInt(KeyDeepest, reached);
        PlayerPrefs.Save();
    }

    /// Записывает победу и обновляет рекорд времени, если он побит.
    public static void FinishRun(float seconds)
    {
        PlayerPrefs.SetInt(KeyWins, Wins + 1);
        if (BestTime <= 0f || seconds < BestTime)
            PlayerPrefs.SetFloat(KeyBestTime, seconds);
        PlayerPrefs.Save();
    }

    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(KeyBestTime);
        PlayerPrefs.DeleteKey(KeyDeepest);
        PlayerPrefs.DeleteKey(KeyRuns);
        PlayerPrefs.DeleteKey(KeyWins);
        PlayerPrefs.Save();
    }

    /// Секунды в «М:СС» (или «Ч:ММ:СС», если играли больше часа).
    public static string FormatTime(float seconds)
    {
        if (seconds <= 0f) return "—";
        var total = Mathf.FloorToInt(seconds);
        var h = total / 3600;
        var m = (total % 3600) / 60;
        var s = total % 60;
        return h > 0
            ? string.Format("{0}:{1:00}:{2:00}", h, m, s)
            : string.Format("{0}:{1:00}", m, s);
    }
}