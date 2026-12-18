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
// Session timer (2026-12-16): the countdown pill builds as a tab on
// the response panel's top-right corner, above the text, clear of Record,
// Submit, the field, Report and Back to Hub, and turns amber at 1:00; the
// closing panel builds straight ahead with Exit as its only button. The hub
// is checked too: the same pill in the top-right of the card canvas.
// 2026-12-17 (title row): where the board has a title row (MLK, the hub) the
// pill sits at its right end, TITLE_ROW_INSET in from the board's right edge,
// centred on the title's line (±4), clear of the title's glyphs (one line, not
// truncated, rect ending TITLE_CLEARANCE before the pill, >= 90% size) and of
// every card and control; the old layout keeps the tab above the panel. The
// prompt canvas is switched on for these measurements, as for a student.
// 2026-12-17: the clock starts on the hub welcome panel's Start (pressed here
// in edit mode), not on a character's intro; the hub's HubController holds
// the duration, with the debug override off in the saved scene.
// 2026-12-17: the recording countdown / "Processing..." label, placed as at
// runtime, keeps its rendered text (longest strings) clear of the pill,
// Record, Submit, the field, Report and the response text.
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

        string hubFailure = CheckHub();
        if (hubFailure == null) Debug.Log("[ButtonsCheck] ok - hub");
        else failures.Add("hub: " + hubFailure);

        if (failures.Count == 0)
            Debug.Log($"[ButtonsCheck] PASSED: both buttons build, the crisis message fits, the session timer " +
                      $"pill, recording countdown and closing panel build and nothing overlaps in all {checkedScenes} character scenes and the hub.");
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
        // The prompt canvas is saved inactive and appears once the student is
        // talking: switch it on (as then) so the title-row pill places itself
        // and TMP measures real glyphs; switched back off below.
        var switchedOn = new List<GameObject>();
        foreach (Transform start in new[] { responseText.transform, controllers[0].PromptField != null ? controllers[0].PromptField.transform : null })
            for (Transform t = start; t != null; t = t.parent)
                if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); switchedOn.Add(t.gameObject); }
        SessionTimerUI countdown = SessionTimerUI.ShowCountdownForPanel((RectTransform)responseText.transform.parent, responseText);
        try
        {
            return CheckButton(report, "Report", false)
                ?? (report.transform.parent != responseText.transform.parent
                    ? "Report button is not under the response panel" : null)
                ?? CheckButton(back, "Back to Hub", true)
                ?? CheckBackToHubCanvas(back, responseText, scene.name)
                ?? CheckSessionTimer(controllers[0], countdown, back, report, responseText, scene.name);
        }
        finally
        {
            if (report != null) Object.DestroyImmediate(report.gameObject);
            if (back != null) Object.DestroyImmediate(back.GetComponentInParent<Canvas>(true).gameObject);
            if (countdown != null) Object.DestroyImmediate(countdown.gameObject);
            for (int i = switchedOn.Count - 1; i >= 0; i--) switchedOn[i].SetActive(false);
        }
    }

    // Session timer: the pill builds in the board's title row (MLK) or as a
    // tab on the response panel's top-right corner (old layout), clear of the
    // title, Record, Submit, the field, Report, every other control and Back
    // to Hub (from the spawn pose and facing the prompt canvas), and turns
    // amber at 1:00; the "12s" / "Processing..." label keeps clear of it; the
    // closing panel (built last: it removes the pill) goes straight ahead,
    // within reach, facing the head, with Exit at the bottom.
    private static string CheckSessionTimer(AIResponseControllerV2 controller, SessionTimerUI countdown,
        Button back, Button report, TMP_Text responseText, string sceneName)
    {
        Transform head = BackToHubButton.FindHead();
        // The pill: clear of the response panel and text, the panel's controls
        // and every other active control or text on the prompt canvas (the
        // title by its glyphs). The recording label is checked on its own,
        // with its real strings.
        var panel = (RectTransform)responseText.transform.parent;
        VoiceRecognitionController voice = Object.FindObjectsOfType<VoiceRecognitionController>(true).FirstOrDefault();
        var others = new List<(string what, RectTransform rect)>
        {
            ("the response panel", panel),
            ("the response text", (RectTransform)responseText.transform),
        };
        if (report != null) others.Add(("Report", (RectTransform)report.transform));
        if (voice != null && voice.RecordButton != null) others.Add(("Record", (RectTransform)voice.RecordButton.transform));
        if (voice != null && voice.SubmitButton != null) others.Add(("Submit", (RectTransform)voice.SubmitButton.transform));
        if (voice != null && voice.NewQuestionButton != null) others.Add(("New Question", (RectTransform)voice.NewQuestionButton.transform));
        if (controller.PromptField != null) others.Add(("the prompt field", (RectTransform)controller.PromptField.transform));
        if (countdown != null && countdown.InTitleRow) others.Add(("the title", countdown.TitleRowTitle.rectTransform));
        Transform promptRoot = panel.GetComponentsInParent<Canvas>(true).Last().transform;
        foreach (Selectable s in promptRoot.GetComponentsInChildren<Selectable>(false))
            others.Add((s.name, (RectTransform)s.transform));
        foreach (TMP_Text t in promptRoot.GetComponentsInChildren<TMP_Text>(false))
            if (voice == null || t != voice.CountdownText)
                others.Add((t.name, t.rectTransform));
        string pillFail = CheckPill(countdown, panel, others, out string pillNote);
        if (pillFail != null) return pillFail;
        string labelFail = CheckRecordingCountdown(voice, controller, panel, (RectTransform)countdown.transform,
            report, responseText, out string labelNote);
        if (labelFail != null) return labelFail;

        // Back to Hub must not sit over the pill, from the spawn pose and from
        // a stand-in head facing the prompt canvas (the conversation pose).
        Canvas promptCanvas = responseText.GetComponentsInParent<Canvas>(true).Last();
        Transform backRoot = back.GetComponentInParent<Canvas>(true).transform;
        TagAlong follow = backRoot.GetComponent<TagAlong>();
        var pillRect = (RectTransform)countdown.transform;
        GameObject standIn = new GameObject("~CheckHead");
        string backNote;
        try
        {
            standIn.transform.position = head.position;
            standIn.transform.rotation = head.rotation;
            follow.Head = standIn.transform;
            follow.Snap();
            backNote = Overlap(standIn.transform, backRoot, pillRect, "the countdown", out string fail);
            if (fail != null) return fail + " (spawn pose)";
            standIn.transform.rotation = Quaternion.LookRotation(promptCanvas.transform.position - head.position, Vector3.up);
            follow.Snap();
            backNote = Overlap(standIn.transform, backRoot, pillRect, "the countdown", out fail);
            if (fail != null) return fail + " (facing the prompt canvas)";
        }
        finally
        {
            follow.Head = head;
            follow.Snap();
            Object.DestroyImmediate(standIn);
        }

        // The closing panel last: building it removes the pill, as at the end.
        GameObject closing = SessionTimerUI.ShowClosingPanel(responseText);
        try
        {
            if (closing != null && countdown != null) return "the closing panel left the countdown pill up";
            if (closing == null) return "closing panel was not built";
            TMP_Text closingText = closing.GetComponentInChildren<TMP_Text>(true);
            if (closingText == null || closingText.font == null || closingText.text != SessionTimerUI.CLOSING_TEXT)
                return "closing panel text is missing";
            if (closing.GetComponent<Image>() == null || !closing.GetComponent<Image>().raycastTarget)
                return "closing panel does not block rays";

            // Exit: the panel's only button, at the bottom under the text, with
            // ISDK ray input on the panel's own canvas.
            Button[] closingButtons = closing.GetComponentsInChildren<Button>(true);
            if (closingButtons.Length != 1) return $"closing panel has {closingButtons.Length} buttons, expected only Exit";
            string exitFail = CheckButton(closingButtons[0], "Exit", true);
            if (exitFail != null) return exitFail;
            if (closingButtons[0].GetComponentInChildren<TMP_Text>(true).text != SessionTimerUI.EXIT_LABEL) return "Exit button label is wrong";
            var closingRect = (RectTransform)closing.transform;
            Rect exitRect = RectIn((RectTransform)closingButtons[0].transform, closingRect);
            Rect textRect = RectIn((RectTransform)closingText.transform, closingRect);
            if (exitRect.yMin < -closingRect.rect.height * 0.5f || exitRect.yMax > textRect.yMin) return "Exit is not below the closing text inside the panel";
            if (closing.GetComponent<GraphicRaycaster>() == null) return "closing panel has no GraphicRaycaster";
            var closingPointable = closing.GetComponent<Oculus.Interaction.PointableCanvas>();
            var closingRay = closing.GetComponent<Oculus.Interaction.RayInteractable>();
            if (closingPointable == null || closingPointable.Canvas != closing.GetComponent<Canvas>()) return "closing panel has no PointableCanvas for itself";
            if (closingRay == null || closingRay.Surface == null) return "closing panel has no RayInteractable surface";
            if (!ReferenceEquals(closingRay.PointableElement, closingPointable)) return "closing panel RayInteractable is not linked to its PointableCanvas";

            Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Vector3 closingOffset = closingRect.position - head.position;
            float closingYaw = Vector3.Angle(flatForward, Vector3.ProjectOnPlane(closingOffset, Vector3.up));
            if (closingOffset.magnitude < 0.6f || closingOffset.magnitude > 1.2f) return $"closing panel is {closingOffset.magnitude:F2} m from the head";
            if (closingYaw > 10f) return $"closing panel is {closingYaw:F0} degrees off the facing direction";
            if (Vector3.Angle(closingRect.forward, closingOffset) > 5f) return "closing panel does not face the head";

            Debug.Log($"[ButtonsCheck]   {sceneName}: countdown pill {pillNote}, Back to Hub {backNote}; " +
                      $"closing panel {closingOffset.magnitude:F2} m ahead, {closingYaw:F0} deg off, Exit at the bottom with ray input, pill removed");
            Debug.Log($"[ButtonsCheck]   {sceneName}: recording countdown {labelNote}");
            return null;
        }
        finally
        {
            if (closing != null) Object.DestroyImmediate(closing);
        }
    }

    // The recording countdown / "Processing..." label (VoiceRecognitionController.
    // CountdownText), placed exactly as at runtime (PlaceCountdown). Its
    // rendered glyph bounds with each of the longest strings must sit inside
    // its own rect on one line and clear of the pill, Record, Submit, the
    // field, Report, New Question (when active) and the response text's rect.
    // The prompt canvas is saved inactive and TMP only lays out active text,
    // so the label's ancestors are switched on for the measurement (as they
    // are whenever a student records) and switched back off afterwards.
    private static string CheckRecordingCountdown(VoiceRecognitionController voice, AIResponseControllerV2 controller,
        RectTransform panel, RectTransform pill, Button report, TMP_Text responseText, out string note)
    {
        note = null;
        if (voice == null || voice.CountdownText == null) return "VoiceRecognitionController.CountdownText is not set";
        TMP_Text label = voice.CountdownText;
        Transform space = panel.GetComponentsInParent<Canvas>(true).Last().transform;
        if (label.GetComponentsInParent<Canvas>(true).Last().transform != space)
            return "countdown text is not on the response panel's root canvas";

        var targets = new List<(string what, RectTransform rect)>
        {
            ("the pill", pill),
            ("the response text", (RectTransform)responseText.transform),
        };
        if (report != null) targets.Add(("Report", (RectTransform)report.transform));
        if (voice.RecordButton != null) targets.Add(("Record", (RectTransform)voice.RecordButton.transform));
        if (voice.SubmitButton != null) targets.Add(("Submit", (RectTransform)voice.SubmitButton.transform));
        if (voice.NewQuestionButton != null) targets.Add(("New Question", (RectTransform)voice.NewQuestionButton.transform));
        if (controller.PromptField != null) targets.Add(("the prompt field", (RectTransform)controller.PromptField.transform));

        var switchedOn = new List<GameObject>();
        for (Transform t = label.transform; t != null; t = t.parent)
            if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); switchedOn.Add(t.gameObject); }
        string savedText = label.text;
        try
        {
            string fail = VoiceRecognitionController.PlaceCountdown(label, pill);
            if (fail != null) return "countdown text not placed: " + fail;
            if (label.enableWordWrapping) return "countdown text still wraps";
            if (label.fontSize < VoiceRecognitionController.COUNTDOWN_MIN_FONT) return $"countdown text is {label.fontSize} pt";

            Rect own = RectIn(label.rectTransform, space);
            string longestCount = VoiceRecognitionController.CountdownLabel(VoiceRecognitionController.LONGEST_COUNTDOWN_SECONDS);
            var clear = new Dictionary<string, float>();
            foreach (string s in new[] { longestCount, VoiceRecognitionController.PROCESSING_TEXT })
            {
                label.text = s;
                Rect g = TextBoundsIn(label, space);
                if (g.width <= 0f || g.height <= 0f) return $"countdown text '{s}' renders nothing";
                if (g.xMin < own.xMin - 0.5f || g.xMax > own.xMax + 0.5f || g.yMin < own.yMin - 0.5f || g.yMax > own.yMax + 0.5f)
                    return $"countdown text '{s}' ({g.width:F0}x{g.height:F0}) overflows its {own.width:F0}x{own.height:F0} rect";
                foreach (var (what, rect) in targets)
                {
                    if (!rect.gameObject.activeSelf) continue;
                    Rect o = RectIn(rect, space);
                    if (o.width <= 0f || o.height <= 0f) continue;
                    if (o.Overlaps(g)) return $"countdown text '{s}' overlaps {what}";
                    float gap = Mathf.Max(o.xMin - g.xMax, g.xMin - o.xMax, o.yMin - g.yMax, g.yMin - o.yMax);
                    clear[what] = clear.TryGetValue(what, out float prev) ? Mathf.Min(prev, gap) : gap;
                }
            }
            note = $"'{longestCount}' / '{VoiceRecognitionController.PROCESSING_TEXT}' at {label.fontSize:F0} pt in a {own.width:F0}x{own.height:F0} rect, " +
                   $"clear of (px): {string.Join(", ", clear.Select(kv => $"{kv.Key} {kv.Value:F0}"))}";
            return null;
        }
        finally
        {
            label.text = savedText;
            for (int i = switchedOn.Count - 1; i >= 0; i--) switchedOn[i].SetActive(false);
        }
    }

    // HubScene: the clock starts on the welcome panel's Start; the pill is in
    // the title row, clear of the title's glyphs, every card and every control.
    private static string CheckHub()
    {
        string scenePath = EditorBuildSettings.scenes.Select(s => s.path)
            .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == "HubScene");
        if (scenePath == null) return "HubScene is not in Build Settings";
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

        CharacterCard template = Object.FindObjectsOfType<CharacterCard>(true).FirstOrDefault();
        Canvas canvas = template != null ? template.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null) return "no CharacterCard template / card canvas found";
        Canvas root = canvas.rootCanvas != null ? canvas.rootCanvas : canvas;
        HubController hub = Object.FindObjectsOfType<HubController>(true).FirstOrDefault();
        if (hub == null) return "no HubController";
        if (hub.UseDebugDuration) return "Use Debug Duration is ticked on HubController in the saved scene";
        if (hub.SessionSeconds < 60f) return $"HubController Session Seconds is {hub.SessionSeconds}";

        string sourceFail = CheckClockStartSource();
        if (sourceFail != null) return sourceFail;

        // The real cards, laid out as at runtime.
        hub.BuildCards();
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)template.transform.parent);

        // The clock starts on the welcome panel's Start and the pill goes up
        // then: show the panel as HubController.Start does, check the clock is
        // still off, press Start, check it runs with the hub's duration.
        SessionClock.ResetForEditorCheck();
        HubWelcomePanel.ResetForEditorCheck();
        SessionTimerUI pill = null;
        try
        {
            hub.ShowWelcomeAndArmClock();
            GameObject welcome = root.transform.Cast<Transform>().Select(t => t.gameObject).FirstOrDefault(g => g.name == "~HubWelcome");
            if (welcome == null) return "welcome panel was not shown";
            if (SessionClock.Started) return "the clock started before the welcome panel's Start was pressed";
            if (SessionTimerUI.Current != null) return "the countdown pill is up before Start was pressed";
            Button start = welcome.GetComponentsInChildren<Button>(true)
                .FirstOrDefault(b => b.GetComponentInChildren<TMP_Text>(true)?.text == "Start");
            if (start == null) return "welcome panel has no Start button";
            start.onClick.Invoke();
            if (!SessionClock.Started) return "pressing the welcome panel's Start did not start the clock";
            if (!Mathf.Approximately(SessionClock.Duration, hub.SessionSeconds))
                return $"the clock started with {SessionClock.Duration} s, HubController has {hub.SessionSeconds}";
            pill = SessionTimerUI.Current;
            if (pill == null) return "no countdown pill in the hub after Start";


            if (!pill.InTitleRow) return "hub countdown pill is not in the title row";
            var others = new List<(string what, RectTransform rect)> { ("the title", pill.TitleRowTitle.rectTransform) };
            foreach (CharacterCard card in root.GetComponentsInChildren<CharacterCard>(false))
                others.Add((card.name, (RectTransform)card.transform));
            foreach (Selectable s in root.GetComponentsInChildren<Selectable>(false))
                others.Add((s.name, (RectTransform)s.transform));
            foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(false))
                others.Add((t.name, t.rectTransform));
            int cards = root.GetComponentsInChildren<CharacterCard>(false).Length;
            if (cards == 0) return "no cards were built";
            string fail = CheckPill(pill, null, others, out string note);
            if (fail != null) return fail;
            Debug.Log($"[ButtonsCheck]   {scene.name}: clock starts on the welcome panel's Start ({SessionClock.Duration:F0} s), " +
                      $"not before; SessionClock.Start only in HubController; {cards} cards; countdown pill {note}");
            return null;
        }
        finally
        {
            if (pill != null) Object.DestroyImmediate(pill.gameObject);
            HubWelcomePanel.ResetForEditorCheck();
            SessionClock.ResetForEditorCheck();
        }
    }

    // The clock has exactly one starter: HubController (the welcome panel's
    // Start, or its no-panel fallback). Nothing on the intro path starts it.
    private static string CheckClockStartSource()
    {
        var starters = Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("SessionClock.Start("))
            .Select(Path.GetFileName).ToList();
        if (starters.Count != 1 || starters[0] != "HubController.cs")
            return "SessionClock.Start is called from: " + (starters.Count == 0 ? "nowhere" : string.Join(", ", starters));
        foreach (string f in new[] { "CharacterIntroPlayer.cs", "AIResponseControllerV2.cs" })
        {
            string path = Directory.GetFiles("Assets/Scripts", f, SearchOption.AllDirectories).FirstOrDefault();
            if (path != null && File.ReadAllText(path).Contains("IntroFinished")) return f + " still has an intro-finished clock path";
        }
        return null;
    }

    // Shared pill checks. Title-row pills (MLK, hub) are checked against
    // their board and title; tab pills (old layout) against `panel`.
    private static string CheckPill(SessionTimerUI pill, RectTransform panel,
        List<(string what, RectTransform rect)> others, out string note)
    {
        note = null;
        if (pill == null) return "session countdown was not built";
        TMP_Text label = pill.GetComponentInChildren<TMP_Text>(true);
        if (label == null || label.font == null) return "countdown label has no font";
        // Reads the clock: 00:00 when it is not running (character scenes
        // here), the time left when it is (the hub, after Start was pressed).
        float left = SessionClock.Remaining;
        if (label.text != SessionClock.Format(left) && label.text != SessionClock.Format(left + 1f))
            return $"countdown reads '{label.text}', the clock has {SessionClock.Format(left)} left";
        if (!Mathf.Approximately(label.fontSize, SessionTimerUI.PILL_FONT_SIZE)) return $"countdown text is {label.fontSize} pt";
        Image[] images = pill.GetComponentsInChildren<Image>(true);
        Image bg = pill.GetComponent<Image>();
        Image icon = images.FirstOrDefault(i => i != bg);
        if (bg == null) return "countdown pill has no background";
        if (icon == null || icon.sprite == null || icon.sprite.name != SessionTimerUI.ICON_RESOURCE) return "countdown pill has no clock icon sprite";
        var corners = pill.GetComponent<Nobi.UiRoundedCorners.ImageWithRoundedCorners>();
        if (corners == null || !Mathf.Approximately(corners.radius, SessionTimerUI.PILL_SIZE.y * 0.5f)) return "countdown pill is not rounded to a pill";
        if (bg.material == null || bg.material.shader == null || !bg.material.shader.name.Contains("RoundedCorners")) return "countdown pill does not use the rounded-corner material";
        // What the shader actually draws: the pill's own size and radius (x2 by
        // the component's convention), not the component's default 40.
        Vector4 whr = bg.material.GetVector("_WidthHeightRadius");
        if (Mathf.Abs(whr.x - SessionTimerUI.PILL_SIZE.x) > 0.5f || Mathf.Abs(whr.y - SessionTimerUI.PILL_SIZE.y) > 0.5f ||
            Mathf.Abs(whr.z - SessionTimerUI.PILL_SIZE.y) > 0.5f)
            return $"rounded-corner material draws {whr.x:F0}x{whr.y:F0} radius {whr.z * 0.5f:F0}, not the pill's {SessionTimerUI.PILL_SIZE.x:F0}x{SessionTimerUI.PILL_SIZE.y:F0} radius {SessionTimerUI.PILL_SIZE.y * 0.5f:F0}";
        if (bg.raycastTarget || icon.raycastTarget || label.raycastTarget) return "countdown pill catches rays";

        var pillRect = (RectTransform)pill.transform;
        Transform space = pillRect.GetComponentsInParent<Canvas>(true).Last().transform;
        Rect r = RectIn(pillRect, space);
        if (Mathf.Abs(r.width - SessionTimerUI.PILL_SIZE.x) > 0.5f || Mathf.Abs(r.height - SessionTimerUI.PILL_SIZE.y) > 0.5f)
            return $"countdown pill is {r.width:F0}x{r.height:F0}";
        label.ForceMeshUpdate();
        float textRoom = SessionTimerUI.PILL_SIZE.x - ((RectTransform)label.transform).offsetMin.x + ((RectTransform)label.transform).offsetMax.x;
        if (label.preferredWidth > textRoom || label.preferredHeight > SessionTimerUI.PILL_SIZE.y)
            return $"countdown text {label.preferredWidth:F0}x{label.preferredHeight:F0} does not fit the pill";

        string place;
        if (pill.InTitleRow)
        {
            if (!pill.PlacedInTitleRow) return "countdown pill was not placed in the title row (title inactive?)";
            TMP_Text title = pill.TitleRowTitle;
            if (pillRect.parent != title.transform.parent) return "countdown pill is not beside the title";
            Rect b = RectIn(pill.TitleRowBoard, space);
            if (Mathf.Abs(b.xMax - SessionTimerUI.TITLE_ROW_INSET - r.xMax) > 0.5f)
                return $"countdown pill is {b.xMax - r.xMax:F1} in from the board's right edge, expected {SessionTimerUI.TITLE_ROW_INSET}";
            title.ForceMeshUpdate(true, true);
            if (title.enableWordWrapping) return "the title still wraps";
            if (title.textInfo.lineCount != 1) return $"the title is on {title.textInfo.lineCount} lines";
            if (title.isTextTruncated) return "the title is truncated beside the countdown pill";
            if (title.fontSize < pill.TitleFontSizeBefore * SessionTimerUI.TITLE_MIN_SCALE - 0.01f)
                return $"the title is at {title.fontSize:F1} pt, below {SessionTimerUI.TITLE_MIN_SCALE:P0} of {pill.TitleFontSizeBefore}";
            Rect tr = SessionTimerUI.TextAreaIn(title, space); // rect less TMP margins
            if (tr.xMax > r.xMin - SessionTimerUI.TITLE_CLEARANCE + 0.01f)
                return $"the title's text area ends {r.xMin - tr.xMax:F1} before the pill, needs {SessionTimerUI.TITLE_CLEARANCE}";
            Rect titleRect = RectIn(title.rectTransform, space);
            if (titleRect.xMax > r.xMin - SessionTimerUI.TITLE_CLEARANCE + 0.01f)
                return $"the title's rect ends {r.xMin - titleRect.xMax:F1} before the pill, needs {SessionTimerUI.TITLE_CLEARANCE}";
            float lineMid = SessionTimerUI.TitleLineCenterY(title, space);
            Rect glyphs = TextBoundsIn(title, space);
            if (glyphs.xMin < b.xMin - 0.5f || glyphs.xMax > b.xMax + 0.5f)
                return $"the title's glyphs ({glyphs.xMin:F0}..{glyphs.xMax:F0}) run outside the board ({b.xMin:F0}..{b.xMax:F0})";
            float offLine = r.center.y - lineMid, offGlyphs = r.center.y - glyphs.center.y;
            if (Mathf.Abs(offLine) > 4f) return $"countdown pill is {offLine:F1} off the title's line centre";
            if (Mathf.Abs(offGlyphs) > 4f) return $"countdown pill is {offGlyphs:F1} off the title's glyph centre";
            place = $"title row '{title.name}': {b.xMax - r.xMax:F0} in from the board's right edge, {offLine:+0.0;-0.0;0.0} from the line centre " +
                    $"({offGlyphs:+0.0;-0.0;0.0} from the glyphs), title text area ends {r.xMin - tr.xMax:F0} before it (rect {r.xMin - titleRect.xMax:F0}), title {title.fontSize:F1} pt " +
                    $"(was {pill.TitleFontSizeBefore:F0}), one line, not truncated";
        }
        else
        {
            if (panel == null) return "countdown pill is neither in a title row nor on a response panel";
            Rect a = RectIn(panel, space);
            if (pillRect.parent != panel) return "countdown pill is not a child of the response panel";
            if (r.yMin < a.yMax - 0.01f) return $"countdown pill dips {a.yMax - r.yMin:F1} px into the response panel";
            if (Mathf.Abs(r.xMax - a.xMax) > 0.5f) return $"countdown pill right edge is {r.xMax - a.xMax:F1} px off the panel's";
            place = $"tab: {r.yMin - a.yMax:F0} px above the panel's top edge, right edges flush";
        }

        var clear = new Dictionary<string, float>();
        var seen = new HashSet<RectTransform>();
        int checkedItems = 0;
        foreach (var (what, rect) in others)
        {
            if (rect == null || !rect.gameObject.activeInHierarchy || !seen.Add(rect)) continue;
            if (rect == pillRect || rect.IsChildOf(pillRect)) continue;
            // A text's rect can be far wider than its words (the hub title is
            // a 1000-wide centred label): measure the rendered glyphs instead.
            Rect o = rect.GetComponent<TMP_Text>() != null ? TextBoundsIn(rect.GetComponent<TMP_Text>(), space) : RectIn(rect, space);
            if (o.width <= 0f || o.height <= 0f) continue;
            checkedItems++;
            if (o.Overlaps(r)) return $"countdown pill {r} overlaps {what} {o}" + (rect.GetComponent<TMP_Text>() is TMP_Text tt ? $" (text {tt.fontSize:F1} pt, rect {RectIn(rect, space)}, autosize {tt.enableAutoSizing} {tt.fontSizeMin:F1}-{tt.fontSizeMax:F1}, wrap {tt.enableWordWrapping}, align {tt.alignment}, overflow {tt.overflowMode})" : "");
            float gap = Mathf.Max(o.xMin - r.xMax, r.xMin - o.xMax, o.yMin - r.yMax, r.yMin - o.yMax);
            clear[what] = gap;
        }
        // Report the closest few, not every label on the canvas.
        string closest = string.Join(", ", clear.OrderBy(kv => kv.Value).Take(6).Select(kv => $"{kv.Key} {kv.Value:F0}"));

        // Amber at 1:00, then back.
        pill.ApplyRemaining(30f);
        bool amber = pill.IsEmphasised && bg.color == SessionTimerUI.PILL_AMBER && label.color == SessionTimerUI.TEXT_AMBER
                     && icon.color == SessionTimerUI.TEXT_AMBER && label.text == "00:30";
        pill.ApplyRemaining(SessionTimerUI.EMPHASIS_SECONDS + 1f);
        bool normal = !pill.IsEmphasised && bg.color == SessionTimerUI.PILL_BG && label.color == SessionTimerUI.TEXT_NORMAL;
        pill.ApplyRemaining(0f);
        if (!amber) return "countdown pill does not turn amber with dark text at 00:30";
        if (!normal) return "countdown pill does not return to its normal colours above 1:00";

        note = $"{r.width:F0}x{r.height:F0}, {place}; clear of all {checkedItems} cards/controls/texts, closest (px): {closest}; amber at 1:00 ok";
        return null;
    }

    // The rendered glyph bounds of a TMP text in `space`; empty when it has none.
    private static Rect TextBoundsIn(TMP_Text text, Transform space)
    {
        text.ForceMeshUpdate(true, true);
        Bounds b = text.textBounds;
        if (string.IsNullOrEmpty(text.text) || b.size.x <= 0f || b.size.y <= 0f) return Rect.zero;
        Vector3 min = space.InverseTransformPoint(text.rectTransform.TransformPoint(b.min));
        Vector3 max = space.InverseTransformPoint(text.rectTransform.TransformPoint(b.max));
        return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
    }

    // A rect's corners in `space`, as a 2D rect in that transform's local units.
    private static Rect RectIn(RectTransform rt, Transform space)
    {
        var c = new Vector3[4];
        rt.GetWorldCorners(c);
        Vector3 min = space.InverseTransformPoint(c[0]), max = space.InverseTransformPoint(c[2]);
        return Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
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
