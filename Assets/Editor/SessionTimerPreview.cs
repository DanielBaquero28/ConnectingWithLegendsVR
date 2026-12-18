using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Session timer — preview renders of the countdown pill as a student sees it,
// from the saved spawn pose (OVRCameraRig CenterEyeAnchor) of HubScene and
// MLKScene. Each scene gets a full view (roughly the Quest 3 field of view)
// and a close-up aimed at the pill. Written to <repo>/previews/ (git-ignored).
//
// The scenes are put in the state a student sees, through the same code the
// app runs: the hub builds its cards and has the welcome panel's Start
// pressed (which starts the clock and builds the pill); MLK has its intro
// panel hidden, the prompt canvas shown, a sample answer, the "12s" recording
// label up and the pill showing 14:32. Nothing is saved; the clock and the
// welcome panel are reset afterwards.
//
// Menu: HistorySpeaks > Render Session Timer Previews
// Batch (Editor closed):
//   Unity.exe -batchmode -quit -buildTarget Android -projectPath <repo>
//     -executeMethod SessionTimerPreview.RenderBatch -logFile preview.log
public static class SessionTimerPreview
{
    private const int WIDTH = 1600, HEIGHT = 1400;      // about the Quest 3 per-eye aspect
    private const float FULL_FOV = 96f;                  // vertical, about the Quest 3's
    private const float CLOSEUP_FOV = 22f;
    private const float SAMPLE_REMAINING = 14 * 60 + 32;
    private const string SAMPLE_ANSWER =
        "I believe that unearned suffering is redemptive. We must meet hate with love, " +
        "and keep moving toward the promised land together.";

    [MenuItem("HistorySpeaks/Render Session Timer Previews")]
    public static void RenderFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string previous = SceneManager.GetActiveScene().path;
        List<string> files = RenderAll();
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        EditorUtility.DisplayDialog("Session timer previews", string.Join("\n", files), "OK");
    }

    public static void RenderBatch()
    {
        List<string> files = RenderAll();
        if (files.Count != 4) throw new System.Exception("[Preview] FAILED: rendered " + files.Count + " of 4 files");
        Debug.Log("[Preview] PASSED: " + string.Join(" | ", files));
    }

    private static List<string> RenderAll()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "previews"));
        Directory.CreateDirectory(dir);
        var files = new List<string>();
        try
        {
            if (OpenScene("HubScene") && SetUpHub()) files.AddRange(RenderViews("HubScene", dir));
            if (OpenScene("MLKScene") && SetUpCharacterScene()) files.AddRange(RenderViews("MLKScene", dir));
        }
        finally
        {
            HubWelcomePanel.ResetForEditorCheck();
            SessionClock.ResetForEditorCheck();
        }
        return files;
    }

    private static bool OpenScene(string name)
    {
        string path = EditorBuildSettings.scenes.Select(s => s.path)
            .FirstOrDefault(p => Path.GetFileNameWithoutExtension(p) == name);
        if (path == null) { Debug.LogError($"[Preview] {name} is not in Build Settings"); return false; }
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        return true;
    }

    private static bool SetUpHub()
    {
        HubController hub = Object.FindObjectsOfType<HubController>(true).FirstOrDefault();
        CharacterCard template = Object.FindObjectsOfType<CharacterCard>(true).FirstOrDefault();
        if (hub == null || template == null) { Debug.LogError("[Preview] HubScene has no HubController / card template"); return false; }
        SessionClock.ResetForEditorCheck();
        HubWelcomePanel.ResetForEditorCheck();
        hub.BuildCards();
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)template.transform.parent);
        hub.ShowWelcomeAndArmClock();
        Canvas root = template.GetComponentInParent<Canvas>(true).rootCanvas;
        Button start = root.GetComponentsInChildren<Button>(true)
            .FirstOrDefault(b => b.GetComponentInChildren<TMP_Text>(true)?.text == "Start");
        if (start == null) { Debug.LogError("[Preview] no welcome Start button"); return false; }
        start.onClick.Invoke(); // starts the clock and builds the pill, as for a student
        if (SessionTimerUI.Current == null) { Debug.LogError("[Preview] no pill after Start"); return false; }
        return true;
    }

    private static bool SetUpCharacterScene()
    {
        AIResponseControllerV2 ai = Object.FindObjectsOfType<AIResponseControllerV2>(true).FirstOrDefault();
        VoiceRecognitionController voice = Object.FindObjectsOfType<VoiceRecognitionController>(true).FirstOrDefault();
        if (ai == null || ai.ResponseText == null) { Debug.LogError("[Preview] no AIResponseControllerV2 / ResponseText"); return false; }

        // After the intro: its board-button canvas is gone, the prompt canvas is up.
        foreach (Button b in Object.FindObjectsOfType<Button>(true))
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == nameof(CharacterIntroPlayer.PlayIntro))
                    b.GetComponentInParent<Canvas>(true).rootCanvas.gameObject.SetActive(false);
        foreach (Transform start in new[] { ai.ResponseText.transform, ai.PromptField != null ? ai.PromptField.transform : null })
            for (Transform t = start; t != null; t = t.parent) t.gameObject.SetActive(true);

        ai.ResponseText.text = SAMPLE_ANSWER;
        SessionTimerUI pill = SessionTimerUI.ShowCountdownForPanel((RectTransform)ai.ResponseText.transform.parent, ai.ResponseText);
        if (pill == null) { Debug.LogError("[Preview] pill was not built"); return false; }
        pill.ApplyRemaining(SAMPLE_REMAINING); // no clock in a scene opened on its own

        if (voice != null && voice.CountdownText != null)
        {
            voice.CountdownText.gameObject.SetActive(true);
            VoiceRecognitionController.PlaceCountdown(voice.CountdownText, (RectTransform)pill.transform);
            voice.CountdownText.text = VoiceRecognitionController.CountdownLabel(VoiceRecognitionController.LONGEST_COUNTDOWN_SECONDS);
        }
        return true;
    }

    private static IEnumerable<string> RenderViews(string scene, string dir)
    {
        Transform head = BackToHubButton.FindHead();
        if (head == null) { Debug.LogError($"[Preview] {scene}: no head to render from"); yield break; }
        Canvas.ForceUpdateCanvases();
        foreach (TMP_Text t in Object.FindObjectsOfType<TMP_Text>()) t.ForceMeshUpdate(true, true);

        string full = Path.Combine(dir, scene + ".png");
        Render(head, head.rotation, FULL_FOV, full);
        yield return full;

        Vector3 pillCentre = SessionTimerUI.Current != null ? SessionTimerUI.Current.transform.position : head.position + head.forward;
        string close = Path.Combine(dir, scene + "_closeup.png");
        Render(head, Quaternion.LookRotation(pillCentre - head.position, Vector3.up), CLOSEUP_FOV, close);
        yield return close;
    }

    private static void Render(Transform head, Quaternion rotation, float fov, string file)
    {
        var go = new GameObject("~PreviewCamera");
        RenderTexture rt = null;
        try
        {
            Camera cam = go.AddComponent<Camera>();
            Camera headCam = head.GetComponent<Camera>();
            if (headCam != null) cam.CopyFrom(headCam);
            go.transform.SetPositionAndRotation(head.position, rotation);
            cam.fieldOfView = fov;
            cam.aspect = (float)WIDTH / HEIGHT;
            cam.nearClipPlane = 0.05f;
            rt = new RenderTexture(WIDTH, HEIGHT, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, WIDTH, HEIGHT), 0, 0);
            tex.Apply();
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[Preview] wrote " + file);
        }
        finally
        {
            RenderTexture.active = null;
            Object.DestroyImmediate(go);
            if (rt != null) Object.DestroyImmediate(rt);
        }
    }
}
