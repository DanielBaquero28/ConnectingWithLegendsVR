using System.Linq;
using Nobi.UiRoundedCorners;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Session timer — the countdown pill and the closing panel. Both are built in
// code, so every scene gets them with no Inspector wiring: the five character
// scenes and the hub.
//
// ----- Countdown pill -----
// A rounded pill in the conversation UI's own style: the response panel's
// dark #262626 (slightly more translucent here), the rounded-corner material
// MLK's canvas uses (ImageWithRoundedCorners, com.nobi.roundedcorners), a
// small white clock icon on the left and "mm:ss" on the right. In a character
// scene it is a CHILD of the response panel, hung off the panel's top-right
// corner just above its top edge like a tab, so it moves with the panel, works
// in both layouts (MLK's side by side and the old one) from the panel's real
// bounds, and never covers the response text. In the hub it sits in the
// top-right corner of the card canvas. Last minute: the pill turns amber with
// dark text (no blinking, no sound). Reads the clock every frame while it is up.
//
// The clock icon is a generated PNG, Assets/UI/Generated/Resources/
// UIClockIcon.png (white, antialiased), loaded through Resources so a
// code-built pill can reach it on the Quest.
//
// ----- Closing panel -----
// Straight ahead, 0.9 m away, slightly below eye level, on a TagAlong canvas
// that follows the head continuously so it cannot be looked away from. Its
// only control is Exit at the bottom, which quits the app (teachers press it
// between students); it takes ISDK ray input exactly like Back to Hub, so
// hands and controllers both work. The backdrop swallows other ray hits, and
// the caller also disables the scene's own UI (see AIResponseControllerV2.
// BlockConversationInput / HubController) so nothing behind it can be pressed.
public class SessionTimerUI : MonoBehaviour
{
    public const string CLOSING_TEXT =
        "Your session is over — thank you for talking with history today. " +
        "Please take off the headset and continue with pen and paper.";

    // Last minute: amber pill, dark text.
    public const float EMPHASIS_SECONDS = 60f;
    public static readonly Color PILL_BG = new Color(0.14901961f, 0.14901961f, 0.14901961f, 0.90f); // #262626, panel is 0.96
    public static readonly Color PILL_AMBER = new Color(0.902f, 0.627f, 0.188f, 0.95f);              // #E6A030
    public static readonly Color TEXT_NORMAL = new Color(1f, 1f, 1f, 0.95f);
    public static readonly Color TEXT_AMBER = new Color(0.102f, 0.102f, 0.102f, 1f);                 // #1A1A1A

    // Pill geometry, canvas units. 100x30 with the radius at half the height
    // (a true pill), 4 units above the panel's top edge, right edges flush.
    public static readonly Vector2 PILL_SIZE = new Vector2(100f, 30f);
    public const float PILL_GAP = 4f;
    public const float HUB_INSET = 12f;
    public const float PILL_FONT_SIZE = 16f;
    public const float ICON_SIZE = 16f;
    private const float ICON_LEFT = 9f;
    private const float TEXT_RIGHT = 10f;
    private const float ICON_TEXT_GAP = 4f;
    public const string ICON_RESOURCE = "UIClockIcon";

    // Closing panel: canvas units -> metres as Back to Hub. 300x180 at 0.002
    // is 0.6 m x 0.36 m (about 37 degrees wide at 0.9 m), text above, Exit below.
    public const float CLOSING_SCALE = 0.002f;
    public static readonly Vector2 CLOSING_SIZE = new Vector2(300f, 180f);
    public const float CLOSING_DISTANCE = 0.9f;
    public const string EXIT_LABEL = "Exit";
    private const float EXIT_BOTTOM_MARGIN = 14f; // panel bottom edge -> button bottom edge
    private static readonly Color PANEL = new Color(0.16f, 0.16f, 0.18f, 0.97f); // #2A2A2E, the card tint

    private Image background;
    private Image icon;
    private TMP_Text label;
    private bool emphasised;
    private bool styled;

    public static SessionTimerUI Current { get; private set; }

    public static Sprite ClockIcon
    {
        get { return Resources.Load<Sprite>(ICON_RESOURCE); }
    }

    // Why the pill cannot be built, or null when it can. `anchor` is the
    // response panel or the hub canvas; `fontSource` only supplies the font.
    public static string CannotBuildReason(RectTransform anchor, TMP_Text fontSource)
    {
        if (anchor == null) return "no response panel / canvas to attach the countdown to";
        if (ReportAnswerButton.LabelFont(fontSource) == null)
            return "no TMP font (ResponseText has none and TMP_Settings has no default)";
        if (ClockIcon == null) return "no " + ICON_RESOURCE + " sprite under a Resources folder";
        return null;
    }

    // Why the closing panel cannot be built, or null when it can.
    public static string CannotBuildClosingReason(TMP_Text fontSource)
    {
        if (ReportAnswerButton.LabelFont(fontSource) == null)
            return "no TMP font (ResponseText has none and TMP_Settings has no default)";
        if (BackToHubButton.FindHead() == null) return "no OVRCameraRig CenterEyeAnchor or main camera to follow";
        return null;
    }

    // Character scenes: the pill as a tab on the panel's top-right corner
    // (once per scene; a second call returns the first).
    public static SessionTimerUI ShowCountdownAbovePanel(RectTransform panel, TMP_Text fontSource)
    {
        if (Current != null) return Current;
        if (CannotBuildReason(panel, fontSource) != null) return null;

        SessionTimerUI ui = Build(panel, ReportAnswerButton.LabelFont(fontSource));
        RectTransform rect = (RectTransform)ui.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 0f);

        // The response panels are saved squashed (local scale y 0.75 in both
        // layouts), which a child inherits. Undo whatever scale sits between
        // the panel and its root canvas so the pill renders at PILL_SIZE in
        // canvas units, a true pill, with its gap measured in those units too.
        Canvas root = panel.GetComponentsInParent<Canvas>(true).Last();
        Vector3 ps = panel.lossyScale, cs = root.transform.lossyScale;
        Vector3 fix = new Vector3(
            ps.x != 0f ? cs.x / ps.x : 1f,
            ps.y != 0f ? cs.y / ps.y : 1f, 1f);
        rect.localScale = fix;
        rect.anchoredPosition = new Vector2(0f, PILL_GAP * fix.y);
        return ui;
    }

    // Where ShowCountdownAbovePanel puts (or will put) the pill, in the local
    // units of the panel's root canvas — the space the pill is PILL_SIZE in.
    // Readable before the pill exists, so other labels can keep out of its way.
    public static Rect PillAreaAbove(RectTransform panel, out Transform rootSpace)
    {
        rootSpace = panel.GetComponentsInParent<Canvas>(true).Last().transform;
        var corners = new Vector3[4];
        panel.GetWorldCorners(corners);
        Vector3 a = rootSpace.InverseTransformPoint(corners[0]), b = rootSpace.InverseTransformPoint(corners[2]);
        float right = Mathf.Max(a.x, b.x), top = Mathf.Max(a.y, b.y);
        return new Rect(right - PILL_SIZE.x, top + PILL_GAP, PILL_SIZE.x, PILL_SIZE.y);
    }

    // Hub: the pill in the top-right corner of the card canvas.
    public static SessionTimerUI ShowCountdownInCanvas(Canvas canvas, TMP_Text fontSource)
    {
        if (Current != null) return Current;
        Canvas root = canvas != null ? (canvas.rootCanvas != null ? canvas.rootCanvas : canvas) : null;
        RectTransform canvasRect = root != null ? root.GetComponent<RectTransform>() : null;
        if (CannotBuildReason(canvasRect, fontSource) != null) return null;

        SessionTimerUI ui = Build(canvasRect, ReportAnswerButton.LabelFont(fontSource));
        RectTransform rect = (RectTransform)ui.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-HUB_INSET, -HUB_INSET);
        rect.SetAsLastSibling();
        return ui;
    }

    private static SessionTimerUI Build(RectTransform parent, TMP_FontAsset font)
    {
        GameObject go = new GameObject("~SessionCountdown", typeof(RectTransform));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = PILL_SIZE;

        // The Image must exist before ImageWithRoundedCorners, which binds to
        // it in OnEnable and gives it the UI/RoundedCorners material.
        Image bg = go.AddComponent<Image>();
        bg.color = PILL_BG;
        bg.raycastTarget = false;
        ImageWithRoundedCorners corners = go.AddComponent<ImageWithRoundedCorners>();
        corners.radius = PILL_SIZE.y * 0.5f;

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform));
        RectTransform iconRect = (RectTransform)iconGo.transform;
        iconRect.SetParent(rect, false);
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.pivot = new Vector2(0f, 0.5f);
        iconRect.anchoredPosition = new Vector2(ICON_LEFT, 0f);
        iconRect.sizeDelta = new Vector2(ICON_SIZE, ICON_SIZE);
        Image iconImage = iconGo.AddComponent<Image>();
        iconImage.sprite = ClockIcon;
        iconImage.preserveAspect = true;
        iconImage.raycastTarget = false;

        GameObject labelGo = new GameObject("Label", typeof(RectTransform));
        RectTransform labelRect = (RectTransform)labelGo.transform;
        labelRect.SetParent(rect, false);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(ICON_LEFT + ICON_SIZE + ICON_TEXT_GAP, 0f);
        labelRect.offsetMax = new Vector2(-TEXT_RIGHT, 0f);
        TextMeshProUGUI text = labelGo.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.fontSize = PILL_FONT_SIZE;
        text.alignment = TextAlignmentOptions.MidlineRight;
        text.enableWordWrapping = false;
        text.raycastTarget = false;

        SessionTimerUI ui = go.AddComponent<SessionTimerUI>();
        ui.background = bg;
        ui.icon = iconImage;
        ui.label = text;
        ui.Refresh();
        Current = ui;
        return ui;
    }

    private void Update()
    {
        Refresh();
    }

    public void Refresh()
    {
        ApplyRemaining(SessionClock.Remaining);
    }

    // Text and colours for a remaining time. Public so the Editor check can
    // drive the amber state without a running clock.
    public void ApplyRemaining(float remaining)
    {
        if (label == null) return;
        label.text = SessionClock.Format(remaining);
        bool emphasise = remaining <= EMPHASIS_SECONDS;
        if (styled && emphasise == emphasised) return;
        styled = true;
        emphasised = emphasise;
        if (background != null) background.color = emphasise ? PILL_AMBER : PILL_BG;
        Color fg = emphasise ? TEXT_AMBER : TEXT_NORMAL;
        label.color = fg;
        if (icon != null) icon.color = fg;
    }

    public bool IsEmphasised => emphasised;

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

    // ----- Closing panel -----

    // Builds the closing panel and removes the countdown. Returns the panel's
    // root, or null when there is no font or head. Exit quits the app.
    public static GameObject ShowClosingPanel(TMP_Text fontSource)
    {
        if (CannotBuildClosingReason(fontSource) != null) return null;
        if (Current != null)
        {
            Destroy(Current.gameObject);
            Current = null;
        }

        TMP_FontAsset font = ReportAnswerButton.LabelFont(fontSource);
        RectTransform root = MakeCanvas("~SessionClosing", CLOSING_SIZE, CLOSING_SCALE,
            CLOSING_DISTANCE, 0f, 8f, 0f);
        root.gameObject.SetActive(false); // ISDK references are injected before Awake/Start
        root.gameObject.AddComponent<GraphicRaycaster>();
        Image backdrop = root.gameObject.AddComponent<Image>();
        backdrop.color = PANEL;
        backdrop.raycastTarget = true;

        const float buttonHeight = 30f;
        TMP_Text text = MakeLabel(root, font, 15f, Color.white);
        RectTransform textRect = (RectTransform)text.transform;
        textRect.offsetMin = new Vector2(18f, EXIT_BOTTOM_MARGIN + buttonHeight + 10f);
        textRect.offsetMax = new Vector2(-18f, -14f);
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.text = CLOSING_TEXT;

        // Exit: Back to Hub's button look, centred along the bottom edge.
        Button exit = ReportAnswerButton.MakeButton(root, font, "~SessionExit", EXIT_LABEL, OnExit);
        RectTransform exitRect = (RectTransform)exit.transform;
        exitRect.anchorMin = exitRect.anchorMax = new Vector2(0.5f, 0f);
        exitRect.pivot = new Vector2(0.5f, 0f);
        exitRect.anchoredPosition = new Vector2(0f, EXIT_BOTTOM_MARGIN);

        AddRayInput(root, CLOSING_SIZE);
        root.gameObject.SetActive(true);
        return root.gameObject;
    }

    private static bool exitPressed;

    private static void OnExit()
    {
        if (exitPressed) return; // ray + click double-trigger guard
        exitPressed = true;
        Debug.Log($"{SessionClock.LOG} exit elapsed={SessionClock.Elapsed:F1}");
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    // ISDK ray input for a code-built world-space canvas, as BackToHubButton:
    // a PointableCanvas and a RayInteractable on a clipped plane the size of
    // the canvas. Call while the root is inactive.
    private static void AddRayInput(RectTransform root, Vector2 size)
    {
        Canvas canvas = root.GetComponent<Canvas>();
        PointableCanvas pointableCanvas = root.gameObject.AddComponent<PointableCanvas>();
        pointableCanvas.InjectAllPointableCanvas(canvas);

        GameObject surfaceGo = new GameObject("Surface");
        surfaceGo.transform.SetParent(root, false);
        PlaneSurface plane = surfaceGo.AddComponent<PlaneSurface>();
        plane.InjectAllPlaneSurface(PlaneSurface.NormalFacing.Backward, false);
        BoundsClipper clipper = surfaceGo.AddComponent<BoundsClipper>();
        clipper.Size = new Vector3(size.x, size.y, 1f);
        ClippedPlaneSurface surface = surfaceGo.AddComponent<ClippedPlaneSurface>();
        surface.InjectAllClippedPlaneSurface(plane, new IBoundsClipper[] { clipper });

        RayInteractable ray = root.gameObject.AddComponent<RayInteractable>();
        ray.InjectAllRayInteractable(surface);
        ray.InjectOptionalPointableElement(pointableCanvas);
    }

    // A world-space canvas root following the head via TagAlong.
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
