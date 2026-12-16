using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Spec 12 Part R — checks that the Report and Back to Hub buttons can be built
// in every character scene.
//
// Opens each available character's scene from the registry, finds its
// AIResponseControllerV2 and builds both buttons from its ResponseText,
// the same calls the controller makes at Start. The scenes are left as saved,
// so the prompt canvas is still inactive, which is exactly the condition that
// broke the build on the Quest before Part R. The built buttons are destroyed
// and nothing is saved.
//
// Part S: Report must be under the response panel. Back to Hub must be on its
// own always-active world-space root canvas with ISDK ray input, 0.5–1.2 m
// from the head, within 45 degrees of its facing, below eye level and clear
// of the head-locked board, as placed from the head's saved pose. Part T:
// also clear of Record with the head turned to the prompt canvas and to
// Record itself. Clearances allow for half the Back to Hub canvas width, so
// they follow BackToHubButton.CANVAS_SCALE.
//
// 2026-10-28: every registry character with a scene is checked, locked ones
// included (they stay in the build). The crisis message must fit the response
// text at its full font size, with TMP auto-size on as the fallback, and the
// response panel, Report, Record, Submit and the prompt field must not
// overlap (see ResponsePanelFit, which made the panels fit).
// Also 2026-10-28: the question field's caret is 3 px, blinking, custom
// coloured, with PromptCaret attached and no select-all on focus; and in the
// side-by-side layout (MLKScene) the response panel's top edge matches the
// field's top edge (see PromptFieldSetup).
//
// Menu: HistorySpeaks > Check Conversation Buttons.
// Batch (Editor closed):
//   Unity.exe -batchmode -quit -buildTarget Android -projectPath <repo>
//     -executeMethod ConversationButtonsCheck.RunBatch -logFile check.log
// Pass = "[ButtonsCheck] PASSED" and "Exiting batchmode successfully"; a
// failure throws, which makes Unity exit with an error.
public static class ConversationButtonsCheck
{
    private const string REGISTRY_PATH = "Assets/Characters/CharacterRegistry.asset";

    [MenuItem("HistorySpeaks/Check Conversation Buttons")]
    public static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previous = SceneManager.GetActiveScene().path;

        List<string> failures = Run(out int checkedScenes);

        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        EditorUtility.DisplayDialog("Conversation buttons",
            failures.Count == 0
                ? $"PASSED: both buttons build in all {checkedScenes} character scenes."
                : "FAILED:\n" + string.Join("\n", failures),
            "OK");
    }

    public static void RunBatch()
    {
        List<string> failures = Run(out _);
        if (failures.Count > 0)
            throw new System.Exception("[ButtonsCheck] FAILED: " + string.Join("; ", failures));
    }

    private static List<string> Run(out int checkedScenes)
    {
        var failures = new List<string>();
        checkedScenes = 0;
        firstSessionSeconds = null;

        var registry = AssetDatabase.LoadAssetAtPath<CharacterRegistry>(REGISTRY_PATH);
        if (registry == null)
        {
            failures.Add("no CharacterRegistry at " + REGISTRY_PATH);
            return failures;
        }

        // Copied out first: opening a scene unloads unused assets, after which
        // the registry's CharacterDefinition entries read as null.
        var targets = registry.characters
            .Where(c => c != null && !string.IsNullOrEmpty(c.sceneName))
            .Select(c => (id: c.characterId, sceneName: c.sceneName))
            .ToList();

        foreach (var (id, sceneName) in targets)
        {
            string scenePath = EditorBuildSettings.scenes
                .Select(s => s.path)
                .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == sceneName);
            if (scenePath == null)
            {
                failures.Add($"{id}: scene '{sceneName}' is not in Build Settings");
                continue;
            }

            checkedScenes++;
            string failure = CheckScene(scenePath);
            if (failure == null)
                Debug.Log($"[ButtonsCheck] ok - {id} ({scenePath})");
            else
                failures.Add($"{id} ({scenePath}): {failure}");
        }

        if (checkedScenes == 0) failures.Add("the registry lists no character scenes");

        if (failures.Count == 0)
            Debug.Log($"[ButtonsCheck] PASSED: both buttons build, the crisis message fits and nothing overlaps " +
                      $"in all {checkedScenes} character scenes.");
        else
            foreach (string f in failures) Debug.LogError("[ButtonsCheck] FAIL - " + f);
        return failures;
    }

    // Returns null when both buttons build correctly, else what went wrong.
    private static string CheckScene(string scenePath)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        AIResponseControllerV2[] controllers = scene.GetRootGameObjects()
            .SelectMany(go => go.GetComponentsInChildren<AIResponseControllerV2>(true))
            .ToArray();
        if (controllers.Length != 1)
            return $"expected one AIResponseControllerV2, found {controllers.Length}";

        TMP_Text responseText = controllers[0].ResponseText;
        string reason = ReportAnswerButton.CannotBuildReason(responseText)
            ?? BackToHubButton.CannotBuildReason(responseText)
            ?? CheckResponseFit(responseText, scene.name)
            ?? ResponsePanelFit.FindOverlap(controllers[0], responseText)
            ?? CheckPromptField(controllers[0], scene.name);
        if (reason != null) return reason;
        Debug.Log($"[ButtonsCheck]   {scene.name}: response panel active in hierarchy as saved = " +
                  responseText.transform.parent.gameObject.activeInHierarchy);

        Button report = ReportAnswerButton.Build(responseText, null);
        Button back = BackToHubButton.Build(responseText, null);
        SessionTimerUI countdown = SessionTimerUI.ShowCountdown(responseText);
        GameObject closing = SessionTimerUI.ShowClosingPanel(responseText);
        try
        {
            return CheckButton(report, "Report", false)
                ?? (report.transform.parent != responseText.transform.parent
                    ? "Report button is not under the response panel" : null)
                ?? CheckButton(back, "Back to Hub", true)
                ?? CheckBackToHubCanvas(back, responseText, scene.name)
                ?? CheckSessionTimer(controllers[0], countdown, closing, back, responseText, scene.name);
        }
        finally
        {
            if (report != null) Object.DestroyImmediate(report.gameObject);
            if (back != null) Object.DestroyImmediate(back.GetComponentInParent<Canvas>(true).gameObject);
            if (countdown != null) Object.DestroyImmediate(countdown.gameObject);
            if (closing != null) Object.DestroyImmediate(closing);
        }
    }

    // Session timer: the Inspector duration is the same in every scene with
    // the debug override off; the countdown builds, is peripheral (to the
    // right, below eye level), and is clear of Back to Hub, the board, the
    // response panel, Record, Submit and the prompt field from the head's
    // spawn pose and when facing the prompt canvas; the closing panel builds
    // straight ahead, within reach, facing the head.
    private static float? firstSessionSeconds;

    private static string CheckSessionTimer(AIResponseControllerV2 controller, SessionTimerUI countdown,
        GameObject closing, Button back, TMP_Text responseText, string sceneName)
    {
        if (controller.UseDebugDuration) return "Use Debug Duration is ticked in the saved scene";
        if (controller.SessionSeconds < 60f) return $"Session Seconds is {controller.SessionSeconds}";
        if (firstSessionSeconds == null) firstSessionSeconds = controller.SessionSeconds;
        else if (!Mathf.Approximately(firstSessionSeconds.Value, controller.SessionSeconds))
            return $"Session Seconds is {controller.SessionSeconds}, other scenes have {firstSessionSeconds.Value}";

        if (countdown == null) return "session countdown was not built";
        if (closing == null) return "closing panel was not built";
        TMP_Text label = countdown.GetComponentInChildren<TMP_Text>(true);
        if (label == null || label.font == null) return "countdown label has no font";
        if (label.text != SessionClock.Format(0f)) return $"countdown reads '{label.text}' with the clock not started";
        TMP_Text closingText = closing.GetComponentInChildren<TMP_Text>(true);
        if (closingText == null || closingText.font == null || closingText.text != SessionTimerUI.CLOSING_TEXT)
            return "closing panel text is missing";
        if (closing.GetComponent<UnityEngine.UI.Image>() == null || !closing.GetComponent<UnityEngine.UI.Image>().raycastTarget)
            return "closing panel does not block rays";

        // Exit: the panel's only button, at the bottom under the text, with
        // ISDK ray input on the panel's own canvas.
        Button[] closingButtons = closing.GetComponentsInChildren<Button>(true);
        if (closingButtons.Length != 1) return $"closing panel has {closingButtons.Length} buttons, expected only Exit";
        string exitFail = CheckButton(closingButtons[0], "Exit", true);
        if (exitFail != null) return exitFail;
        if (closingButtons[0].GetComponentInChildren<TMP_Text>(true).text != SessionTimerUI.EXIT_LABEL) return "Exit button label is wrong";
        var closingRect = (RectTransform)closing.transform;
        var exitCorners = new Vector3[4];
        ((RectTransform)closingButtons[0].transform).GetWorldCorners(exitCorners);
        var textCorners = new Vector3[4];
        ((RectTransform)closingText.transform).GetWorldCorners(textCorners);
        float exitTop = closingRect.InverseTransformPoint(exitCorners[1]).y;
        float exitBottom = closingRect.InverseTransformPoint(exitCorners[0]).y;
        float textBottom = closingRect.InverseTransformPoint(textCorners[0]).y;
        if (exitBottom < -closingRect.rect.height * 0.5f || exitTop > textBottom) return "Exit is not below the closing text inside the panel";
        if (closing.GetComponent<GraphicRaycaster>() == null) return "closing panel has no GraphicRaycaster";
        var closingPointable = closing.GetComponent<Oculus.Interaction.PointableCanvas>();
        var closingRay = closing.GetComponent<Oculus.Interaction.RayInteractable>();
        if (closingPointable == null || closingPointable.Canvas != closing.GetComponent<Canvas>()) return "closing panel has no PointableCanvas for itself";
        if (closingRay == null || closingRay.Surface == null) return "closing panel has no RayInteractable surface";
        if (!ReferenceEquals(closingRay.PointableElement, closingPointable)) return "closing panel RayInteractable is not linked to its PointableCanvas";

        // Countdown legibility: the larger, brighter text still fits its canvas.
        if (label.fontSize < SessionTimerUI.COUNTDOWN_FONT_SIZE || label.color.a < 0.8f) return $"countdown is {label.fontSize} pt at {label.color.a:P0} alpha";
        label.ForceMeshUpdate();
        if (label.preferredWidth > SessionTimerUI.COUNTDOWN_SIZE.x || label.preferredHeight > SessionTimerUI.COUNTDOWN_SIZE.y)
            return $"countdown text {label.preferredWidth:F0}x{label.preferredHeight:F0} does not fit its {SessionTimerUI.COUNTDOWN_SIZE.x}x{SessionTimerUI.COUNTDOWN_SIZE.y} canvas";

        Transform head = BackToHubButton.FindHead();
        Transform root = countdown.transform;
        Vector3 offset = root.position - head.position;
        Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        float yaw = Vector3.SignedAngle(flatForward, Vector3.ProjectOnPlane(offset, Vector3.up), Vector3.up);
        float down = Vector3.Angle(Vector3.ProjectOnPlane(offset, Vector3.up), offset);
        if (offset.magnitude < 0.5f || offset.magnitude > 1.2f) return $"countdown is {offset.magnitude:F2} m from the head";
        if (yaw < 20f || yaw > 45f) return $"countdown is {yaw:F0} degrees off the facing direction (expected to the right)";
        if (offset.y >= 0f || down > 35f) return $"countdown is not below eye level ({down:F0} degrees down)";
        if (Vector3.Angle(root.forward, offset) > 5f) return "countdown canvas does not face the head";

        // Never on the same side as Back to Hub.
        Vector3 backOffset = back.GetComponentInParent<Canvas>(true).transform.position - head.position;
        float separation = Vector3.Angle(Vector3.ProjectOnPlane(backOffset, Vector3.up), Vector3.ProjectOnPlane(offset, Vector3.up));
        if (separation < 40f) return $"countdown is only {separation:F0} degrees from Back to Hub";

        float margin = 0.5f * SessionTimerUI.COUNTDOWN_SIZE.x * SessionTimerUI.CANVAS_SCALE;
        var targets = new List<(string what, RectTransform rect)>();
        Button board = Object.FindObjectsOfType<Button>(true).FirstOrDefault(b =>
            Enumerable.Range(0, b.onClick.GetPersistentEventCount())
                .Any(i => b.onClick.GetPersistentMethodName(i) == "PlayIntro"));
        if (board != null) targets.Add(("the board", (RectTransform)board.GetComponentsInParent<Canvas>(true).Last().transform));
        targets.Add(("the response panel", (RectTransform)responseText.transform.parent));
        VoiceRecognitionController voice = Object.FindObjectsOfType<VoiceRecognitionController>(true).FirstOrDefault();
        if (voice != null && voice.RecordButton != null) targets.Add(("Record", (RectTransform)voice.RecordButton.transform));
        if (voice != null && voice.SubmitButton != null) targets.Add(("Submit", (RectTransform)voice.SubmitButton.transform));
        if (controller.PromptField != null) targets.Add(("the prompt field", (RectTransform)controller.PromptField.transform));

        // From the spawn pose, then from a stand-in head facing the prompt
        // canvas (the conversation pose), as for Back to Hub.
        Canvas promptCanvas = responseText.GetComponentsInParent<Canvas>(true).Last();
        TagAlong follow = root.GetComponent<TagAlong>();
        GameObject standIn = new GameObject("~CheckHead");
        var notes = new List<string>();
        try
        {
            standIn.transform.position = head.position;
            standIn.transform.rotation = head.rotation;
            foreach (Vector3? lookAt in new Vector3?[] { null, promptCanvas.transform.position })
            {
                if (lookAt != null)
                    standIn.transform.rotation = Quaternion.LookRotation(lookAt.Value - head.position, Vector3.up);
                follow.Head = standIn.transform;
                follow.Snap();
                foreach (var (what, rect) in targets)
                {
                    string note = Overlap(standIn.transform, root, rect, what, margin, out string fail);
                    if (fail != null) return "countdown: " + fail;
                    if (lookAt != null) notes.Add(note);
                }
            }
        }
        finally
        {
            follow.Head = head;
            follow.Snap();
            Object.DestroyImmediate(standIn);
        }

        Transform closingRoot = closing.transform;
        Vector3 closingOffset = closingRoot.position - head.position;
        float closingYaw = Vector3.Angle(flatForward, Vector3.ProjectOnPlane(closingOffset, Vector3.up));
        if (closingOffset.magnitude < 0.6f || closingOffset.magnitude > 1.2f) return $"closing panel is {closingOffset.magnitude:F2} m from the head";
        if (closingYaw > 10f) return $"closing panel is {closingYaw:F0} degrees off the facing direction";
        if (Vector3.Angle(closingRoot.forward, closingOffset) > 5f) return "closing panel does not face the head";

        Debug.Log($"[ButtonsCheck]   {sceneName}: session {controller.SessionSeconds:F0} s, countdown {offset.magnitude:F2} m, " +
                  $"{yaw:F0} deg right, {down:F0} deg down, {separation:F0} deg from Back to Hub, {string.Join(", ", notes)}; " +
                  $"closing panel {closingOffset.magnitude:F2} m ahead, {closingYaw:F0} deg off, Exit at the bottom with ray input; " +
                  $"countdown {label.fontSize:F0} pt, {label.preferredWidth:F0}x{label.preferredHeight:F0} in {SessionTimerUI.COUNTDOWN_SIZE.x}x{SessionTimerUI.COUNTDOWN_SIZE.y}");
        return null;
    }

    // The crisis message fits at the full font size; auto-size covers longer text.
    private static string CheckResponseFit(TMP_Text text, string sceneName)
    {
        if (!text.enableAutoSizing) return "response text auto-size is off";
        if (text.fontSizeMin >= text.fontSizeMax) return "response text auto-size has no range";
        if (text.fontSizeMin < Mathf.Floor(text.fontSizeMax * ResponsePanelFit.AUTO_SIZE_MIN_RATIO))
            return $"response text auto-size minimum {text.fontSizeMin} is below {ResponsePanelFit.AUTO_SIZE_MIN_RATIO:P0} of {text.fontSizeMax}";
        float overflow = ResponsePanelFit.CrisisOverflow(text, text.fontSizeMax);
        if (overflow > 0f) return $"the crisis message overflows the response text by {overflow:F1} px at {text.fontSizeMax}";
        Debug.Log($"[ButtonsCheck]   {sceneName}: crisis message fits at {text.fontSizeMax} with {-overflow:F1} px to spare, " +
                  $"auto-size {text.fontSizeMin}-{text.fontSizeMax}, no overlaps");
        return null;
    }

    // Caret settings and (side by side only) the top-edge alignment.
    private static string CheckPromptField(AIResponseControllerV2 controller, string sceneName)
    {
        TMP_InputField field = controller.PromptField;
        if (field == null) return "AIResponseControllerV2.PromptField is not set";
        if (field.caretWidth != (int)PromptFieldSetup.CARET_WIDTH) return $"caret width is {field.caretWidth}, expected {PromptFieldSetup.CARET_WIDTH}";
        if (field.caretBlinkRate <= 0f) return "caret does not blink";
        if (!field.customCaretColor || field.caretColor.a < 0.99f) return "caret colour is not a custom opaque colour";
        if (field.caretColor != PromptFieldSetup.CaretColorFor(field)) return "caret colour does not contrast with the field background";
        if (field.onFocusSelectAll) return "field selects all text on focus";
        if (field.GetComponent<PromptCaret>() == null) return "field has no PromptCaret";

        string note = "";
        if (sceneName == PromptFieldSetup.SIDE_BY_SIDE_SCENE)
        {
            var panel = (RectTransform)controller.ResponseText.transform.parent;
            float delta = PromptFieldSetup.TopEdge((RectTransform)field.transform, panel.parent)
                          - PromptFieldSetup.TopEdge(panel, panel.parent);
            if (Mathf.Abs(delta) > 0.01f) return $"response panel top is {delta:F2} px off the field top";
            note = ", panel top aligned with the field top";
        }
        Debug.Log($"[ButtonsCheck]   {sceneName}: caret {field.caretWidth}px, blinking, custom colour, PromptCaret on{note}");
        return null;
    }

    private static string CheckButton(Button button, string what, bool interactable)
    {
        if (button == null) return what + " button was not built";
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label == null || label.font == null) return what + " button label has no font";
        if (string.IsNullOrEmpty(label.text)) return what + " button label is empty";
        if (button.interactable != interactable)
            return $"{what} button should start {(interactable ? "enabled" : "disabled")}";
        return null;
    }

    // Spec 12 Part S: Back to Hub is on its own always-active world-space
    // canvas with ISDK ray input, within comfortable reach of the head, and
    // clear of the head-locked board.
    private static string CheckBackToHubCanvas(Button back, TMP_Text responseText, string sceneName)
    {
        Canvas canvas = back.GetComponentInParent<Canvas>(true);
        Transform root = canvas.transform;
        Canvas promptCanvas = responseText.GetComponentsInParent<Canvas>(true).Last();

        if (root.parent != null) return "Back to Hub canvas is not a scene root";
        if (root.IsChildOf(promptCanvas.transform)) return "Back to Hub is still inside the prompt canvas";
        if (canvas.renderMode != RenderMode.WorldSpace) return "Back to Hub canvas is not world-space";
        if (!root.gameObject.activeInHierarchy) return "Back to Hub canvas is not active at scene load";
        if (root.GetComponent<GraphicRaycaster>() == null) return "Back to Hub canvas has no GraphicRaycaster";

        var pointable = root.GetComponent<Oculus.Interaction.PointableCanvas>();
        var ray = root.GetComponent<Oculus.Interaction.RayInteractable>();
        if (pointable == null || pointable.Canvas != canvas) return "Back to Hub canvas has no PointableCanvas for itself";
        if (ray == null || ray.Surface == null) return "Back to Hub canvas has no RayInteractable surface";
        if (!ReferenceEquals(ray.PointableElement, pointable)) return "Back to Hub RayInteractable is not linked to its PointableCanvas";

        Transform head = BackToHubButton.FindHead();
        Vector3 offset = root.position - head.position;
        Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        float yaw = Vector3.Angle(flatForward, Vector3.ProjectOnPlane(offset, Vector3.up));
        float down = Vector3.Angle(Vector3.ProjectOnPlane(offset, Vector3.up), offset);
        if (offset.magnitude < 0.5f || offset.magnitude > 1.2f) return $"Back to Hub is {offset.magnitude:F2} m from the head";
        if (yaw > 45f) return $"Back to Hub is {yaw:F0} degrees off the facing direction";
        if (offset.y >= 0f || down > 35f) return $"Back to Hub is not comfortably below eye level ({down:F0} degrees down)";
        if (Vector3.Angle(root.forward, offset) > 5f) return "Back to Hub canvas does not face the head";

        // The board (the button that starts the intro) must not cover it, as
        // placed from the head's saved (spawn) pose.
        Button board = Object.FindObjectsOfType<Button>(true).FirstOrDefault(b =>
            Enumerable.Range(0, b.onClick.GetPersistentEventCount())
                .Any(i => b.onClick.GetPersistentMethodName(i) == "PlayIntro"));
        string boardNote = "no board found";
        if (board != null)
        {
            RectTransform boardRect = (RectTransform)board.GetComponentsInParent<Canvas>(true).Last().transform;
            boardNote = Overlap(head, root, boardRect, "the board", out string fail);
            if (fail != null) return fail;
        }

        // Record must not be covered either. During the conversation the
        // student faces the prompt canvas, so re-place Back to Hub from a
        // stand-in head at the same spot looking at the canvas centre, then
        // straight at Record, and test both.
        string recordNote = "no Record button found";
        VoiceRecognitionController voice = Object.FindObjectsOfType<VoiceRecognitionController>(true).FirstOrDefault();
        if (voice != null && voice.RecordButton != null)
        {
            RectTransform record = (RectTransform)voice.RecordButton.transform;
            TagAlong follow = root.GetComponent<TagAlong>();
            GameObject standIn = new GameObject("~CheckHead");
            try
            {
                standIn.transform.position = head.position;
                foreach (Vector3 lookAt in new[] { promptCanvas.transform.position, record.position })
                {
                    standIn.transform.rotation = Quaternion.LookRotation(lookAt - head.position, Vector3.up);
                    follow.Head = standIn.transform;
                    follow.Snap();
                    recordNote = Overlap(standIn.transform, root, record, "Record", out string fail);
                    if (fail != null) return fail;
                }
            }
            finally
            {
                follow.Head = head;
                follow.Snap();
                Object.DestroyImmediate(standIn);
            }
        }

        Debug.Log($"[ButtonsCheck]   {sceneName}: Back to Hub {offset.magnitude:F2} m from the head, " +
                  $"{yaw:F0} deg to the side, {down:F0} deg down, {boardNote}, {recordNote}");
        return null;
    }

    // Projects Back to Hub's centre from the head onto `target`'s plane and
    // fails if it lands within half the Back to Hub canvas width of the
    // target's rect, or if the target is in front of Back to Hub. Returns a
    // note for the log; `fail` is set on failure.
    private static string Overlap(Transform head, Transform back, RectTransform target, string what, out string fail)
    {
        return Overlap(head, back, target, what, 0.5f * BackToHubButton.CANVAS_SIZE.x * BackToHubButton.CANVAS_SCALE, out fail);
    }

    // `halfWidth` is half the following canvas' width in metres (the margin).
    private static string Overlap(Transform head, Transform back, RectTransform target, string what,
        float halfWidth, out string fail)
    {
        fail = null;
        Vector3 offset = back.position - head.position;
        Plane plane = new Plane(target.forward, target.position);
        Ray sight = new Ray(head.position, offset);
        if (!plane.Raycast(sight, out float hit)) return what + " not in the line of sight";
        if (hit < offset.magnitude)
        {
            fail = what + " is in front of Back to Hub";
            return null;
        }

        Vector2 local = target.InverseTransformPoint(sight.GetPoint(hit));
        // Margin: half the Back to Hub canvas width, projected, in target units.
        float margin = halfWidth * hit / offset.magnitude / target.lossyScale.x;
        Rect r = target.rect;
        Rect grown = new Rect(r.xMin - margin, r.yMin - margin, r.width + 2f * margin, r.height + 2f * margin);
        if (grown.Contains(local))
        {
            fail = "Back to Hub sits over " + what;
            return null;
        }
        // Clearance from the grown rect's nearest edge, in metres at the target.
        float dx = Mathf.Max(grown.xMin - local.x, local.x - grown.xMax, 0f);
        float dy = Mathf.Max(grown.yMin - local.y, local.y - grown.yMax, 0f);
        return $"clear of {what} by {Mathf.Max(dx, dy) * target.lossyScale.x:F2} m";
    }
}
