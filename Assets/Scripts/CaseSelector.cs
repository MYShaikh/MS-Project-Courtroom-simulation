using System.Collections;
using Convai.Runtime.Adapters.Networking;
using Convai.Runtime.Components;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

// Add this to any object in the scene (the "Case Selector" object). When the game starts it shows a panel in front of
// you with the three cases from CourtCases. You pick one, read your brief, and the trial begins:
//   - Susan (the DEFENSE attorney, an NPC) is given the defense case file as Convai "dynamic info"
//   - You play the PROSECUTOR
//   - Judge Samantha (JudgeDirector) is given the neutral case file
//   - your microphone stays muted until you start, so nobody talks while you are choosing
//
// How to choose:  keys 1 / 2 / 3, or click a card with the mouse, or point a controller at a card and pull the trigger.
// Then:           Enter / Space / click / trigger starts the trial,  Esc goes back.
// During the trial: press C to see the case details again (C / Enter / Esc / click closes them).
public class CaseSelector : MonoBehaviour
{
    [SerializeField] private float distance = 1.7f;           // how far in front of you the panel floats (metres)
    [SerializeField] private float panelWidthMeters = 2.0f;
    [SerializeField] private bool muteMicWhileChoosing = true;
    [SerializeField] private float deliverDelaySeconds = 1.5f; // wait after Susan connects before sending her the case

    private enum Stage { Choosing, Briefing, Playing, Reviewing }
    private Stage _stage = Stage.Choosing;
    private float _stageStart;
    private int _selected = -1;

    public CourtCase CurrentCase { get; private set; }
    public bool CaseSentToSusan { get; private set; }     // true once the defense file has been sent to Susan's connection
    public int TimesSentToSusan { get; private set; }

    // UI
    private const float W = 1200f, H = 760f;
    private Canvas _canvas;
    private RectTransform _panel;
    private GameObject _choosingRoot, _briefRoot;
    private RectTransform[] _cardRects;
    private Image[] _cardImages;
    private Text _briefTitle, _briefHint;
    private ScrollTextView _briefBody;
    private const int BriefFontVR = 36, BriefFontDesktop = 28;   // was 12-24 (shrunk to fit), too small in a headset
    private const float ScrollSpeed = 700f;                      // pixels per second with the thumbstick pushed fully
    private Text[] _cardKeys;
    private Text _menuHint;
    private int _labelsFor = -1;      // 1 = labels show controller buttons (VR), 0 = keyboard / mouse

    private static readonly Color CardNormal = new Color(0.16f, 0.19f, 0.26f, 1f);
    private static readonly Color CardHover = new Color(0.27f, 0.34f, 0.50f, 1f);
    private static readonly Color CardLocked = new Color(0.09f, 0.10f, 0.13f, 1f);     // greyed out until the mouse is locked

    // Click-to-lock gate on the case menu: nothing can be chosen until you have clicked once to lock the mouse (that click
    // is swallowed, it never picks a case), and then not for another GateSeconds.
    private const float GateSeconds = 3f;
    private bool _captured;
    private float _capturedAt;
    private Text _subtitle;
    private string _subtitleShown = "";
    private bool MenuReady => _captured && Time.unscaledTime - _capturedAt >= GateSeconds;

    private ConvaiCharacter _prosecutor;
    private JudgeDirector _judge;
    private Font _font;
    private Camera _cam;
    private bool _micHeld;

    private void Awake()
    {
        // VR input must keep working when the Unity window is not focused (with a headset on, SteamVR has the focus).
        // Otherwise Unity switches the headset and controllers off: the view stops following your head and the buttons
        // do nothing, while the mouse still works.
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
        if (GetComponent<VRRigSetup>() == null) gameObject.AddComponent<VRRigSetup>();   // floor + input logging in VR
        if (GetComponent<CourtroomConductGuard>() == null) gameObject.AddComponent<CourtroomConductGuard>();   // too close to the judge / others
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        BuildUi();
    }

    private void Start()
    {
        // The XR Device Simulator also reacts to Esc by flipping the mouse lock itself. Together with Unity's own Esc and
        // this script that made the mouse state unpredictable, so its Esc handler is switched off: Esc now just releases
        // the mouse, and a click takes control back.
        _sim = FindFirstObjectByType<XRDeviceSimulator>();
        if (_sim != null) _sim.toggleCursorLockAction = null;

        DisableSimulatorIfHeadset();

        _judge = FindFirstObjectByType<JudgeDirector>();
        _prosecutor = FindProsecutor();
        Debug.Log("[CaseSelector] Susan (defense): " + (_prosecutor != null ? _prosecutor.name : "not found") +
                  ", judge director: " + (_judge != null ? _judge.name : "not in the scene"));

        EnterStage(Stage.Choosing);
        if (muteMicWhileChoosing) StartCoroutine(KeepMicMuted());
        Debug.Log("[CaseSelector] Click once to lock the mouse, wait 3 seconds, then press 1, 2 or 3 to choose a case.");
    }

    // Susan is the character you talk to: she has the ConvaiPlayer component (and she is named Susan). The judge is never
    // chosen, so the defense file can never reach Samantha. (The field is still called _prosecutor from the old setup;
    // it now holds Susan, the defense attorney.)
    private static ConvaiCharacter FindProsecutor()
    {
        var all = FindObjectsByType<ConvaiCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var c in all)
            if (c.GetComponent<JudgeDirector>() == null && c.GetComponent<ConvaiPlayer>() != null) return c;
        foreach (var c in all)
            if (c.GetComponent<JudgeDirector>() == null && c.name.ToLowerInvariant().Contains("susan")) return c;
        return null;
    }

    // ---- Stages ---------------------------------------------------------------------------------------------------

    private void EnterStage(Stage stage)
    {
        _stage = stage;
        _stageStart = Time.unscaledTime;
        _choosingRoot.SetActive(stage == Stage.Choosing);
        _briefRoot.SetActive(stage == Stage.Briefing || stage == Stage.Reviewing);
        _canvas.gameObject.SetActive(stage != Stage.Playing);
        if (stage != Stage.Playing) PlacePanel();
        ApplyCursor();

        if (stage == Stage.Briefing || stage == Stage.Reviewing)
        {
            _briefTitle.text = CurrentCase.Title.ToUpperInvariant();
            _briefBody.Text.fontSize = XRButtons.InVR ? BriefFontVR : BriefFontDesktop;
            _briefBody.SetText(CurrentCase.ProsecutionBrief +
                "\n\nHOW THE TRIAL WORKS: there are no live witnesses. State what each witness would say, then say the State rests. " +
                "Order: openings, your evidence, the defense's evidence, closings, the judge's verdict.", scrollToTop: true);
            if (XRButtons.InVR)
                _briefHint.text = stage == Stage.Briefing
                    ? "Thumbstick: scroll   |   Trigger: START THE TRIAL   |   B: go back   |   A in the trial: see this again"
                    : "Thumbstick: scroll   |   Trigger or A: close the case details";
            else
                _briefHint.text = stage == Stage.Briefing
                    ? "Mouse wheel / arrows: scroll   |   Enter / click: START THE TRIAL   |   Esc: go back   |   C in the trial: see this again"
                    : "Mouse wheel / arrows: scroll   |   C, Enter, Esc or click: close the case details";
        }
    }

    public void ChooseCase(int index)
    {
        if (index < 0 || index >= CourtCases.All.Count) return;
        _selected = index;
        CurrentCase = CourtCases.All[index];
        Debug.Log("[CaseSelector] Selected case " + (index + 1) + ": " + CurrentCase.Title);
        EnterStage(Stage.Briefing);
    }

    private void BeginTrial()
    {
        EnterStage(Stage.Playing);
        _micHeld = false;
        SetMic(false);
        if (_judge != null) _judge.SetCaseFile(CurrentCase.JudgeFile);
        else Debug.LogWarning("[CaseSelector] No JudgeDirector found, the judge will not know the case.");
        var transcript = FindFirstObjectByType<CourtTranscript>();
        if (transcript != null) transcript.BeginTrial(CurrentCase.Title);   // captions and the conversation log start now
        StopAllCoroutines();
        StartCoroutine(DeliverToSusan());
        Debug.Log("[CaseSelector] The trial begins: " + CurrentCase.Title + ". Press C to see the case details again.");
    }

    // Sends the defense file to Susan as soon as she is connected, and again after every reconnect.
    private IEnumerator DeliverToSusan()
    {
        if (_prosecutor == null) _prosecutor = FindProsecutor();
        if (_prosecutor == null)
        {
            Debug.LogWarning("[CaseSelector] No prosecutor character found, Susan will not know the case.");
            yield break;
        }

        string text = "[CASE FILE - the case now before the court. You are the DEFENSE attorney in this case and the person speaking " +
                      "to you is the prosecutor, your opponent. Argue it from this file. There are no live witnesses in this court: " +
                      "NEVER say that the defense calls a witness or calls anyone to the stand. Present your evidence by stating for the " +
                      "record what each person is expected to say (\"The defense proffers that ... would testify that ...\"), then say the " +
                      "defense rests. Whenever the judge asks the defense anything, including to state its evidence or give a summary, " +
                      "answer at once and in full.]\n" + CurrentCase.DefenseFile;
        bool delivered = false;
        float connectedSince = -1f;

        while (true)
        {
            if (_prosecutor != null && _prosecutor.IsSessionConnected)
            {
                if (connectedSince < 0f) connectedSince = Time.unscaledTime;
                if (!delivered && Time.unscaledTime - connectedSince >= deliverDelaySeconds)
                {
                    _prosecutor.SendDynamicInfo(text);
                    delivered = true;
                    CaseSentToSusan = true;
                    TimesSentToSusan++;
                    Debug.Log("[CaseSelector] Case file sent to Susan (" + text.Length + " characters).");
                }
            }
            else
            {
                connectedSince = -1f;
                delivered = false;       // she reconnected or dropped: send it again next time she is up
            }
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }

    private IEnumerator KeepMicMuted()
    {
        while (_stage == Stage.Choosing || _stage == Stage.Briefing)
        {
            SetMic(true);
            yield return new WaitForSecondsRealtime(1f);
        }
    }

    private void SetMic(bool muted)
    {
        var room = FindFirstObjectByType<ConvaiRoomManager>();
        if (room == null) return;
        room.SetMicMuted(muted);
        _micHeld = muted;
    }

    // ---- Mouse lock -----------------------------------------------------------------------------------------------

    // The mouse is locked to the game and hidden the whole time (menu, briefing and trial). Esc releases it (Unity does
    // that); a click in the game locks it again. On the case menu that click also re-opens the 3 second gate.
    //
    // After Esc, or after you leave the game window (another tab or program), the game does NOT grab the mouse back by
    // itself: a message asks you to click the game window, and that click hands control back (it also clears any stuck
    // key or mouse state, so the movement keys and the mouse work again).
    private bool _needsResume;
    private Canvas _resumeCanvas;
    private XRDeviceSimulator _sim;

    private void ScrollBrief(Keyboard kb, Mouse mouse)
    {
        if (_briefBody == null) return;
        float stick = XRButtons.Stick(XRButtons.Hand.Right).y;
        if (Mathf.Abs(stick) < 0.2f) stick = XRButtons.Stick(XRButtons.Hand.Left).y;
        if (Mathf.Abs(stick) > 0.2f) _briefBody.ScrollBy(-stick * ScrollSpeed * Time.unscaledDeltaTime);   // push up = read earlier text
        if (mouse != null)
        {
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.1f) _briefBody.ScrollBy(-Mathf.Sign(wheel) * 80f);
        }
        if (kb != null)
        {
            if (kb.upArrowKey.isPressed) _briefBody.ScrollBy(-ScrollSpeed * Time.unscaledDeltaTime);
            if (kb.downArrowKey.isPressed) _briefBody.ScrollBy(ScrollSpeed * Time.unscaledDeltaTime);
            if (kb.pageUpKey.wasPressedThisFrame) _briefBody.ScrollBy(-_briefBody.ViewHeight * 0.9f);
            if (kb.pageDownKey.wasPressedThisFrame) _briefBody.ScrollBy(_briefBody.ViewHeight * 0.9f);
            if (kb.homeKey.wasPressedThisFrame) _briefBody.ScrollToTop();
            if (kb.endKey.wasPressedThisFrame) _briefBody.ScrollToBottom();
        }
    }

    // The menu and brief tell you the buttons of what you are using: controller buttons in a headset, keys otherwise.
    // (VR starts a moment after the menu is built, so this switches the wording over as soon as the headset is active.)
    private void UpdateLabels(bool vr)
    {
        int want = vr ? 1 : 0;
        if (want == _labelsFor) return;
        _labelsFor = want;
        if (_cardKeys != null)
            for (int i = 0; i < _cardKeys.Length; i++)
                if (_cardKeys[i] != null) _cardKeys[i].text = vr ? "POINT + TRIGGER" : "[ " + (i + 1) + " ]";
        if (_menuHint != null)
            _menuHint.text = vr ? "Point a controller at a case and pull the TRIGGER to choose it"
                                : "Press 1, 2 or 3 to choose   |   or point a controller at a case and pull the trigger";
        if (_stage == Stage.Briefing || _stage == Stage.Reviewing) EnterStage(_stage);   // refresh the brief's hint line
    }

    // With a real headset (SteamVR, Quest Link...) the XR Device Simulator must be off: its fake head follows the mouse and
    // its fake controllers take the place of the real ones, so head turning and the A / B / trigger buttons would not work.
    private void DisableSimulatorIfHeadset()
    {
        if (_sim == null || !XRButtons.InVR || !_sim.gameObject.activeSelf) return;
        _sim.gameObject.SetActive(false);
        if (Keyboard.current != null) InputSystem.ResetDevice(Keyboard.current);
        Debug.Log("[CaseSelector] A real VR headset is active: the XR Device Simulator was switched off.");
    }

    private void ApplyCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void ResumeControl()
    {
        _needsResume = false;
        ApplyCursor();
        // Forget any key or mouse button the game thinks is still held down from before you left the window.
        if (Keyboard.current != null) InputSystem.ResetDevice(Keyboard.current);
        if (Mouse.current != null) InputSystem.ResetDevice(Mouse.current);
        if (_resumeCanvas != null) _resumeCanvas.gameObject.SetActive(false);
    }

    private void OnApplicationFocus(bool focus)
    {
        if (focus) return;                               // coming back: wait for your click (see ResumeControl)
        _needsResume = true;
        if (_stage == Stage.Choosing) _captured = false; // you left the game window: the mouse must be locked again
    }

    private void SetSubtitle(string text, Color colour, FontStyle style)
    {
        if (_subtitle == null || _subtitleShown == text) return;
        _subtitleShown = text;
        _subtitle.text = text;
        _subtitle.color = colour;
        _subtitle.fontStyle = style;
    }

    // ---- Input ----------------------------------------------------------------------------------------------------

    private void Update()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        bool vr = XRButtons.InVR;
        if (vr) DisableSimulatorIfHeadset();   // VR often starts a moment AFTER Start(), so check every frame
        UpdateLabels(vr);
        if (vr) _needsResume = false;      // in a headset there is no mouse to take back: never wait for a click

        // Esc released the mouse (Unity does that): the next click in the game takes control back.
        if (kb != null && kb.escapeKey.wasPressedThisFrame && (_stage == Stage.Playing || _stage == Stage.Reviewing)) _needsResume = true;
        if (_stage != Stage.Choosing && (_needsResume || Cursor.lockState != CursorLockMode.Locked))
        {
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) ResumeControl();
        }
        if (_resumeCanvas != null) _resumeCanvas.gameObject.SetActive(_needsResume && (_stage == Stage.Playing || _stage == Stage.Reviewing));
        // (On the case menu the click that locks the mouse is handled by the gate below.)

        if (_stage == Stage.Playing)
        {
            // C, or A on the right controller (the right MENU button on a Vive wand)
            bool details = (kb != null && kb.cKey.wasPressedThisFrame) || XRButtons.Pressed(XRButtons.Right, "PrimaryButton", "MenuButton");
            if (details && CurrentCase != null) EnterStage(Stage.Reviewing);
            return;
        }

        if (Time.unscaledTime - _stageStart < 1.5f) PlacePanel();   // the camera needs a moment to settle in XR
        else RecenterIfNeeded();

        if (_stage == Stage.Choosing)
        {
            if ((mouse == null || vr) && !_captured) { _captured = true; _capturedAt = Time.unscaledTime - GateSeconds; }   // no mouse (or a headset): nothing to lock
            if (kb != null && kb.escapeKey.wasPressedThisFrame) _captured = false;                                   // Esc released the mouse

            if (!_captured)
            {
                // Waiting for the click that locks the mouse. That click picks nothing.
                SetSubtitle("CLICK ONCE TO LOCK THE MOUSE  -  you cannot choose a case yet", new Color(0.88f, 0.69f, 0.36f), FontStyle.Bold);
                for (int i = 0; i < _cardImages.Length; i++) _cardImages[i].color = CardLocked;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame) { _captured = true; _capturedAt = Time.unscaledTime; ApplyCursor(); }
                return;
            }
            if (!MenuReady)
            {
                int left = Mathf.CeilToInt(GateSeconds - (Time.unscaledTime - _capturedAt));
                SetSubtitle("Mouse locked.  You can choose a case in " + Mathf.Max(1, left) + "...", new Color(0.88f, 0.69f, 0.36f), FontStyle.Bold);
                for (int i = 0; i < _cardImages.Length; i++) _cardImages[i].color = CardLocked;
                return;
            }
            SetSubtitle("You are the prosecutor. All cases and people are fictional.", new Color(0.7f, 0.75f, 0.85f), FontStyle.Italic);
        }

        bool click = false;
        int hover = -1;
        PointerState(out hover, out click, Cursor.lockState != CursorLockMode.Locked);   // with the mouse locked it cannot aim at cards

        if (_stage == Stage.Choosing)
        {
            for (int i = 0; i < _cardImages.Length; i++)
                _cardImages[i].color = (i == hover) ? CardHover : CardNormal;

            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) { ChooseCase(0); return; }
                if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) { ChooseCase(1); return; }
                if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) { ChooseCase(2); return; }
            }
            if (click && hover >= 0) ChooseCase(hover);
            return;
        }

        // Briefing or Reviewing: scroll the brief (right or left thumbstick, mouse wheel, arrow keys, Page Up / Down)
        ScrollBrief(kb, mouse);
        bool confirm = click ||
                       (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame));
        bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || XRButtons.Pressed(XRButtons.Right, "SecondaryButton");   // Esc, or B

        if (_stage == Stage.Briefing)
        {
            if (back) { EnterStage(Stage.Choosing); return; }
            if (confirm) BeginTrial();
        }
        else
        {
            bool toggle = (kb != null && kb.cKey.wasPressedThisFrame) || XRButtons.Pressed(XRButtons.Right, "PrimaryButton", "MenuButton");   // C or A again closes the details
            if (back || confirm || toggle) EnterStage(Stage.Playing);
        }
    }

    // Which card is the mouse or a controller pointing at, and was a click / trigger pull made this frame?
    private void PointerState(out int hover, out bool click, bool mouseAims)
    {
        hover = -1;
        click = false;
        if (_cam == null) _cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();

        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouseAims && _cam != null)
            {
                Ray r = _cam.ScreenPointToRay(mouse.position.ReadValue());
                int h = CardUnderRay(r);
                if (h >= 0) hover = h;
            }
            if (mouse.leftButton.wasPressedThisFrame) click = true;       // (still starts the trial from the briefing)
        }

        if (!XRButtons.InVR) return;
        TryController(XRButtons.Hand.Left, "Left Controller", ref hover, ref click);
        TryController(XRButtons.Hand.Right, "Right Controller", ref hover, ref click);
    }

    // The controller's ray picks the card it points at; the TRIGGER chooses it. (Works whichever Unity input path the
    // headset uses: see XRButtons.)
    private void TryController(XRButtons.Hand hand, string objectName, ref int hover, ref bool click)
    {
        var t = FindController(objectName);
        if (t != null)
        {
            int h = CardUnderRay(new Ray(t.position, t.forward));
            if (h >= 0) hover = h;
        }
        if (XRButtons.Pressed(hand, "TriggerButton")) click = true;
    }

    private Transform _left, _right;
    private Transform FindController(string name)
    {
        bool left = name.StartsWith("Left");
        if (left && _left != null) return _left;
        if (!left && _right != null) return _right;
        // Look inside the VR rig (GameObject.Find did not find the controllers in this scene).
        Transform found = null;
        var origin = FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if (origin != null)
            foreach (var t in origin.GetComponentsInChildren<Transform>(true))
                if (t.name == name) { found = t; break; }
        if (found == null) { var go = GameObject.Find(name); if (go != null) found = go.transform; }
        if (found == null) return null;
        if (left) _left = found; else _right = found;
        return found;
    }

    private int CardUnderRay(Ray ray)
    {
        if (_stage != Stage.Choosing || _panel == null) return -1;
        var plane = new Plane(-_panel.forward, _panel.position);
        if (!plane.Raycast(ray, out float t)) return -1;
        Vector3 hit = ray.GetPoint(t);
        for (int i = 0; i < _cardRects.Length; i++)
        {
            Vector3 local = _cardRects[i].InverseTransformPoint(hit);
            if (_cardRects[i].rect.Contains(new Vector2(local.x, local.y))) return i;
        }
        return -1;
    }

    // ---- UI -------------------------------------------------------------------------------------------------------

    private void PlacePanel()
    {
        if (_cam == null) _cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (_cam == null || _canvas == null) return;
        Vector3 fwd = _cam.transform.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude < 0.01f ? Vector3.forward : fwd.normalized;
        Vector3 pos = _cam.transform.position + fwd * distance;
        pos.y += 0.2f;      // a little above eye level so the controllers do not cover the bottom of the panel
        _canvas.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));
        _placedCamPos = _cam.transform.position;
        _placedFwd = fwd;
    }

    private Vector3 _placedCamPos, _placedFwd = Vector3.forward;

    // The rig can drop to the floor or be moved after the scene starts, so the panel follows when you have moved more
    // than 0.4 m or turned more than 45 degrees away from it.
    private void RecenterIfNeeded()
    {
        if (_cam == null) _cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
        if (_cam == null) return;
        Vector3 fwd = _cam.transform.forward;
        fwd.y = 0f;
        bool turned = fwd.sqrMagnitude > 0.01f && Vector3.Angle(fwd, _placedFwd) > 45f;
        bool moved = (_cam.transform.position - _placedCamPos).sqrMagnitude > 0.16f;
        if (turned || moved) PlacePanel();
    }

    // A message across the top of the screen while the mouse is released (after Esc or leaving the window).
    private void BuildResumePrompt()
    {
        var go = new GameObject("Resume Prompt");
        go.transform.SetParent(transform, false);
        _resumeCanvas = go.AddComponent<Canvas>();
        _resumeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _resumeCanvas.sortingOrder = 450;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var bgGo = new GameObject("Bar", typeof(RectTransform));
        var bg = bgGo.GetComponent<RectTransform>();
        bg.SetParent(go.transform, false);
        bg.anchorMin = bg.anchorMax = new Vector2(0.5f, 1f);
        bg.pivot = new Vector2(0.5f, 1f);
        bg.sizeDelta = new Vector2(1500f, 90f);
        bg.anchoredPosition = new Vector2(0f, -40f);
        var img = bgGo.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.8f);
        img.raycastTarget = false;

        var tGo = new GameObject("Text", typeof(RectTransform));
        var tr = tGo.GetComponent<RectTransform>();
        tr.SetParent(bg, false);
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        var t = tGo.AddComponent<Text>();
        t.font = _font;
        t.fontSize = 36;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = new Color(1f, 0.85f, 0.4f);
        t.text = "MOUSE RELEASED  -  click the game window to take control again";
        t.raycastTarget = false;
        _resumeCanvas.gameObject.SetActive(false);
    }

    private void BuildUi()
    {
        BuildResumePrompt();
        var root = new GameObject("Case Selector Panel");
        root.transform.SetParent(transform, false);
        _canvas = root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.WorldSpace;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 3f;
        _panel = root.GetComponent<RectTransform>();
        _panel.sizeDelta = new Vector2(W, H);
        _panel.localScale = Vector3.one * (panelWidthMeters / W);

        var bg = NewRect("Background", _panel, new Vector2(W, H), Vector2.zero).gameObject.AddComponent<Image>();
        bg.color = new Color(0.05f, 0.06f, 0.09f, 0.94f);

        // Choosing screen
        _choosingRoot = NewRect("Choosing", _panel, new Vector2(W, H), Vector2.zero).gameObject;
        var title = NewText(_choosingRoot.transform, "Title", "CHOOSE YOUR CASE", 52, FontStyle.Bold, TextAnchor.MiddleCenter,
                            Color.white, new Vector2(W - 80f, 90f), new Vector2(0f, H / 2f - 70f));
        _subtitle = NewText(_choosingRoot.transform, "Subtitle", "You are the prosecutor. All cases and people are fictional.", 26,
                FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.7f, 0.75f, 0.85f), new Vector2(W - 80f, 40f),
                new Vector2(0f, H / 2f - 125f));

        int n = CourtCases.All.Count;
        _cardRects = new RectTransform[n];
        _cardImages = new Image[n];
        _cardKeys = new Text[n];
        float cardW = 340f, cardH = 470f, gap = 30f;
        float startX = -((n - 1) * (cardW + gap)) / 2f;
        for (int i = 0; i < n; i++)
        {
            var c = CourtCases.All[i];
            var rect = NewRect("Card " + (i + 1), _choosingRoot.transform, new Vector2(cardW, cardH),
                               new Vector2(startX + i * (cardW + gap), -40f));
            var img = rect.gameObject.AddComponent<Image>();
            img.color = CardNormal;
            _cardRects[i] = rect;
            _cardImages[i] = img;

            _cardKeys[i] = NewText(rect, "Key", "[ " + (i + 1) + " ]", 34, FontStyle.Bold, TextAnchor.MiddleCenter,
                    new Color(0.88f, 0.69f, 0.36f), new Vector2(cardW - 30f, 50f), new Vector2(0f, cardH / 2f - 40f));
            NewText(rect, "Name", c.Title, 38, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white,
                    new Vector2(cardW - 40f, 90f), new Vector2(0f, cardH / 2f - 115f));
            NewText(rect, "Charge", c.Charge, 22, FontStyle.Normal, TextAnchor.MiddleCenter,
                    new Color(0.88f, 0.69f, 0.36f), new Vector2(cardW - 40f, 64f), new Vector2(0f, cardH / 2f - 205f));
            var teaser = NewText(rect, "Teaser", c.Teaser, 28, FontStyle.Normal, TextAnchor.UpperCenter,
                                 new Color(0.88f, 0.9f, 0.95f), new Vector2(cardW - 50f, 175f), new Vector2(0f, -100f));
            teaser.resizeTextForBestFit = true;
            teaser.resizeTextMinSize = 16;
            teaser.resizeTextMaxSize = 28;
        }
        _menuHint = NewText(_choosingRoot.transform, "Hint", "Press 1, 2 or 3 to choose   |   or point a controller at a case and pull the trigger",
                24, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.7f, 0.75f, 0.85f),
                new Vector2(W - 80f, 40f), new Vector2(0f, -H / 2f + 40f));

        // Briefing screen
        _briefRoot = NewRect("Briefing", _panel, new Vector2(W, H), Vector2.zero).gameObject;
        var briefBg = NewRect("BriefBackground", _briefRoot.transform, new Vector2(W, H), Vector2.zero).gameObject.AddComponent<Image>();
        briefBg.color = new Color(0.05f, 0.06f, 0.09f, 0.97f);      // more solid than the menu, this is a lot of text
        briefBg.raycastTarget = false;
        briefBg.transform.SetAsFirstSibling();
        _briefTitle = NewText(_briefRoot.transform, "Title", "", 46, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white,
                              new Vector2(W - 80f, 70f), new Vector2(0f, H / 2f - 50f));
        // The hint sits under the title (not at the bottom) so the controller models never cover it.
        _briefHint = NewText(_briefRoot.transform, "Hint", "", 24, FontStyle.Bold, TextAnchor.MiddleCenter,
                             new Color(0.88f, 0.69f, 0.36f), new Vector2(W - 80f, 40f), new Vector2(0f, H / 2f - 105f));
        // The brief keeps a large, readable size and scrolls (thumbstick, mouse wheel, arrow keys) instead of shrinking.
        _briefBody = ScrollTextView.Create(_briefRoot.transform, "Body", _font, BriefFontDesktop, new Color(0.9f, 0.92f, 0.96f),
                                           new Vector2(W - 100f, H - 170f), new Vector2(0f, -65f));
    }

    private RectTransform NewRect(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = pos;
        return rect;
    }

    private Text NewText(Transform parent, string name, string content, int size, FontStyle style, TextAnchor anchor,
                         Color color, Vector2 sizeDelta, Vector2 pos)
    {
        var rect = NewRect(name, parent, sizeDelta, pos);
        var text = rect.gameObject.AddComponent<Text>();
        text.font = _font;
        text.text = content;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = anchor;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private void OnDestroy()
    {
        if (_micHeld) SetMic(false);
        Cursor.lockState = CursorLockMode.None;      // never leave the mouse locked after the game
        Cursor.visible = true;
    }
}
