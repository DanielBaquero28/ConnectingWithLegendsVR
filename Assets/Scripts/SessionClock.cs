using System;
using UnityEngine;

// The 15-minute session clock. One per HEADSET SESSION, not per character
// scene: it starts when the student presses Start on the hub's welcome panel
// (HubController) and keeps running through every character, Back to Hub and
// the headset being taken off. It only resets when the app restarts (teachers
// press Exit or restart the app between students).
//
// Static on purpose, like CharacterSession: it survives every scene load
// without a persistent GameObject and has no SerializeFields to lose on Quest.
//
// The remaining time is the smaller of two readings, wall clock (survives the
// app being paused with the headset off) and the engine's real-time clock
// (survives a system clock change). Whichever anomaly happens, time can only
// run out sooner, never be extended.
//
// Logcat: every line is "[SessionTimer] <event> key=number ...", numbers only.
public static class SessionClock
{
    public const string LOG = "[SessionTimer]";

    public static bool Started { get; private set; }

    // Set once the closing panel is up. From here on the session is over
    // until the app restarts: no character can be selected, no goodbye plays
    // twice.
    public static bool Closed { get; private set; }

    public static float Duration { get; private set; }

    private static DateTime endUtc;
    private static float endRealtime;

    // What started the clock, logged as trigger=N.
    public const int TRIGGER_WELCOME_START = 1; // the welcome panel's Start button
    public const int TRIGGER_NO_WELCOME = 2;    // the panel could not be built: the hub opening

    // Starts the clock if it is not running yet. Returns false (and logs
    // nothing) when it already was.
    public static bool Start(float seconds, bool debug, int trigger)
    {
        if (Started) return false;
        Started = true;
        Duration = Mathf.Max(1f, seconds);
        endUtc = DateTime.UtcNow.AddSeconds(Duration);
        endRealtime = Time.realtimeSinceStartup + Duration;
        Debug.Log($"{LOG} start duration={Duration:F0} debug={(debug ? 1 : 0)} trigger={trigger}");
        return true;
    }

#if UNITY_EDITOR
    // ConversationButtonsCheck only: back to "never started" around its run.
    public static void ResetForEditorCheck()
    {
        Started = false;
        Closed = false;
        Duration = 0f;
    }
#endif

    // Seconds left, never negative, 0 when not started.
    public static float Remaining
    {
        get
        {
            if (!Started) return 0f;
            float byWallClock = (float)(endUtc - DateTime.UtcNow).TotalSeconds;
            float byRealtime = endRealtime - Time.realtimeSinceStartup;
            return Mathf.Max(0f, Mathf.Min(byWallClock, byRealtime));
        }
    }

    public static float Elapsed
    {
        get { return Started ? Duration - Remaining : 0f; }
    }

    public static bool Expired
    {
        get { return Started && Remaining <= 0f; }
    }

    public static void MarkClosed()
    {
        if (Closed) return;
        Closed = true;
        Debug.Log($"{LOG} closed elapsed={Elapsed:F1}");
    }

    // "mm:ss", rounded up so the label reads 00:01 until the very end and
    // 00:00 only once time is actually up.
    public static string Format(float seconds)
    {
        int whole = Mathf.CeilToInt(Mathf.Max(0f, seconds));
        return $"{whole / 60:00}:{whole % 60:00}";
    }
}
