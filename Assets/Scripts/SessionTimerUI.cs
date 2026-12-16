using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Session timer — the countdown label and the closing panel. Both are built
// in code on their own small world-space canvases placed by TagAlong, the
// same way Back to Hub is (Spec 12 Part S), so every scene gets them with no
// Inspector wiring: the five character scenes and the hub.
//
// ----- Countdown -----
// "mm:ss", 0.9 m from the head, 35 degrees RIGHT and 22 degrees down: the
// mirror image of Back to Hub (35 degrees left), so the two never meet and
// the countdown stays peripheral, next to whatever the student is facing.
// Dim white; amber for the last minute (no blinking, no sound). Reads the
// clock every frame while it is up.
//
// ----- Closing panel -----
// Straight ahead, 0.9 m away, slightly below eye level, and it follows the
// head continuously so it cannot be looked away from. No buttons: the session
// is over until the app restarts. Its backdrop swallows ray hits, and the
// caller also disables the scene's own UI (see AIResponseControllerV2.
// BlockConversationInput / HubController) so nothing behind it can be pressed.
public class SessionTimerUI : MonoBehaviour
{
    public const string CLOSING_TEXT =
        "Your session is over — thank you for talking with history today. " +
        "Please take off the headset and continue with pen and paper.";

    // Last minute: amber at full opacity.
    public const float EMPHASIS_SECONDS = 60f;
    private static readonly Color NORMAL = new Color(1f, 1f, 1f, 0.6f);
    private static readonly Color EMPHASIS = new Color(1f, 0.72f, 0.2f, 1f);

    // Canvas units -> metres, as Back to Hub. The 100x30 countdown canvas is
    // 0.15 m x 0.045 m; the 300x140 closing panel is 0.6 m x 0.28 m (about
    // 37 degrees wide at 0.9 m).
    public const float CANVAS_SCALE = BackToHubButton.CANVAS_SCALE;
    public static readonly Vector2 COUNTDOWN_SIZE = new Vector2(100f, 30f);
    public const float CLOSING_SCALE = 0.002f;
    public static readonly Vector2 CLOSING_SIZE = new Vector2(300f, 140f);

    public const float COUNTDOWN_YAW = 35f;   // Back to Hub is -35
    public const float COUNTDOWN_PITCH = 22f;
    public const float CLOSING_DISTANCE = 0.9f;

    private static readonly Color PANEL = new Color(0.16f, 0.16f, 0.18f, 0.97f); // #2A2A2E, the card tint

    private TMP_Text label;
    private bool emphasised;

    public static SessionTimerUI Current { get; private set; }

    // Why the countdown cannot be built, or null when it can.
    public static string CannotBuildReason(TMP_Text fontSource)
    {
        if (ReportAnswerButton.LabelFont(fontSource) == null)
            return "no TMP font (ResponseText has none and TMP_Settings has no default)";
        if (BackToHubButton.FindHead() == null) return "no OVRCameraRig CenterEyeAnchor or main camera to follow";
        return null;
    }

    // Builds the countdown (once per scene; a second call returns the first).
    // `fontSource` only supplies the font (null = the TMP default).
    public static SessionTimerUI ShowCountdown(TMP_Text fontSource)
    {
        if (Current != null) return Current;
        if (CannotBuildReason(fontSource) != null) return null;

        RectTransform root = MakeCanvas("~SessionCountdown", COUNTDOWN_SIZE, CANVAS_SCALE,
            0.9f, COUNTDOWN_YAW, COUNTDOWN_PITCH, 40f);
        TMP_Text text = MakeLabel(root, ReportAnswerButton.LabelFont(fontSource), 14f, NORMAL);
        text.alignment = TextAlignmentOptions.Right;
        text.enableWordWrapping = false;

        SessionTimerUI ui = root.gameObject.AddComponent<SessionTimerUI>();
        ui.label = text;
        ui.Refresh();
        Current = ui;
        return ui;
    }

    // Builds the closing panel and removes the countdown. Returns the panel's
    // root, or null when there is no font or head.
    public static GameObject ShowClosingPanel(TMP_Text fontSource)
    {
        if (CannotBuildReason(fontSource) != null) return null;
        if (Current != null)
        {
            Destroy(Current.gameObject);
            Current = null;
        }

        RectTransform root = MakeCanvas("~SessionClosing", CLOSING_SIZE, CLOSING_SCALE,
            CLOSING_DISTANCE, 0f, 8f, 0f);
        Image backdrop = root.gameObject.AddComponent<Image>();
        backdrop.color = PANEL;
        backdrop.raycastTarget = true;

        TMP_Text text = MakeLabel(root, ReportAnswerButton.LabelFont(fontSource), 15f, Color.white);
        RectTransform textRect = (RectTransform)text.transform;
        textRect.offsetMin = new Vector2(18f, 14f);
        textRect.offsetMax = new Vector2(-18f, -14f);
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.text = CLOSING_TEXT;
        return root.gameObject;
    }

    private void Update()
    {
        Refresh();
    }

    public void Refresh()
    {
        if (label == null) return;
        float remaining = SessionClock.Remaining;
        label.text = SessionClock.Format(remaining);
        bool emphasise = remaining <= EMPHASIS_SECONDS;
        if (emphasise != emphasised || label.color.a == 0f)
        {
            emphasised = emphasise;
            label.color = emphasise ? EMPHASIS : NORMAL;
        }
    }

    // Headset off and on again: Quest pauses and resumes the app. The clock
    // is wall-time based so nothing is corrected here; this only logs it.
    private void OnApplicationPause(bool paused)
    {
        Debug.Log($"{SessionClock.LOG} {(paused ? "pause" : "resume")} remaining={SessionClock.Remaining:F0}");
    }

    private void OnDestroy()
    {
        if (Current == this) Current = null;
    }

    // A world-space canvas root following the head via TagAlong. No ISDK ray
    // components: neither canvas has anything to press.
    private static RectTransform MakeCanvas(string name, Vector2 size, float scale,
        float distance, float yaw, float pitch, float followAngle)
    {
        GameObject root = new GameObject(name, typeof(RectTransform));
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace; // before sizing: screen space drives the rect
        RectTransform rect = (RectTransform)root.transform;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one * scale;

        TagAlong follow = root.AddComponent<TagAlong>();
        follow.Configure(distance, yaw, pitch, followAngle);
        follow.Head = BackToHubButton.FindHead();
        follow.Snap();
        return rect;
    }

    private static TMP_Text MakeLabel(RectTransform parent, TMP_FontAsset font, float fontSize, Color color)
    {
        GameObject go = new GameObject("Label", typeof(RectTransform));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = fontSize;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }
}
