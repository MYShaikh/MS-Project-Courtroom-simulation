using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Convai.Domain.DomainEvents.Transcript;
using Convai.Domain.EventSystem;
using Convai.Runtime.Components;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR;

public enum CourtSpeaker { Prosecutor, Susan, Judge }

// Add this to the "Court Transcript" object in the scene. Once the trial starts (CaseSelector calls BeginTrial) it
//   1. shows live CAPTIONS of what you, Susan and Judge Samantha say, with colour-coded names,
//   2. keeps a LOG of the whole conversation: press L to read it in the game (Up / Down / PageUp / PageDown or the mouse
//      wheel to scroll; on a VR controller the left Y / B button opens it),
//   3. saves the log to a text file (path shown at the top of the log and in the Console).
// Colours:  Prosecutor (you) = blue,  Susan (defense) = coral,  Judge Samantha = gold.
// On a normal screen the captions sit at the bottom of the screen; in a headset they float in front of you.
public class CourtTranscript : MonoBehaviour
{
    [SerializeField] private float captionSeconds = 6f;     // how long a caption stays after its last words
    [SerializeField] private int maxCaptionLines = 3;
    [SerializeField] private int captionMaxChars = 230;     // the live line of your own speech shows its latest words
    [SerializeField] private int captionPageChars = 170;    // a long answer is shown one page (about two lines) at a time
    [SerializeField] private float mergeWindow = 3f;        // pieces from the same speaker within this time become one line
    [SerializeField] private bool captionsOn = true;

    private const string ColProsecutor = "#6EC1FF";
    private const string ColSusan = "#FF8A65";
    private const string ColJudge = "#FFD54F";

    private class Entry
    {
        public float Time;                       // seconds since the trial started
        public CourtSpeaker Who;
        public List<string> Fragments = new List<string>();
        public float LastAdded;
        public string Text => string.Join(" ", Fragments);

        // Caption pacing: the words appear as they are SPOKEN, not all at once.
        public bool Paced;                          // Susan follows her voice; the judge follows the length of her audio clip
        public float Created;
        public float Revealed;                      // how many words of the caption are showing
        public float ShownAt;                       // when the caption last grew (the caption fades after this)
        public float TimedStart, TimedSeconds;      // judge: her clip plays from TimedStart for TimedSeconds
        public float Audible;                       // Susan: seconds of her voice heard for this line
        public bool VoiceSeen;                      // Susan: her voice has started for this line
        public bool Done;                           // every word is showing
        public string[] Words = new string[0];
        public List<int> Boundaries = new List<int>();   // word counts that end a phrase (after , . ; : ? !)
        public float[] Cum = new float[1];               // running total of word weights (long words take longer to say)
    }

    private readonly List<Entry> _log = new List<Entry>();
    private Entry _open;
    private bool _active;
    private string _title = "";
    private float _trialStart;
    private DateTime _startedAt;

    // live (not yet final) speech from the player
    private string _liveText = "";
    private float _liveTime;
    private string _lastPlayerFinal = "";
    private float _lastPlayerFinalTime = -999f;

    private IEventHub _hub;
    private SubscriptionToken _playerToken, _characterToken;
    private bool _subscribed;
    private JudgeDirector _judge;

    // UI
    private Font _font;
    private bool _vr;
    private Canvas _capCanvas;
    private RectTransform _capPanel;
    private Text _capText;
    private string _capShown = "\u0001";
    private Canvas _logCanvas;
    private Text _logTitle, _logHint;
    private ScrollTextView _logScroll;
    private bool _logOpen, _logDirty;
    private float _nextRefresh;

    // Susan's voice (measured from her speaker) drives her captions
    private AudioSource _susanAudio;
    private readonly float[] _voiceSamples = new float[512];
    private float _lastVoice = -999f;
    private bool _segActive;
    private float _segStart, _segStartW;            // when this stretch of her voice began, and the word weight where it began
    private int _segStartWords;
    private int _segCap;                            // the word count where the phrase being spoken ends
    private const float StartRate = 22f;            // measured from Susan's real voice: about 18-22 word weight per second
    private float _rate = StartRate;                // word weight per second of Susan's voice, learned as she speaks
    private const float CaptionSlack = 0.95f;      // the caption keeps a little behind the estimated voice

    // Optional trace of how the captions follow Susan's voice (for tuning). Written to CourtLogs/pacing.txt.
    [SerializeField] private bool logPacing = false;
    private float _nextPacingSample, _nextTrace, _lastTick;
    private float _capReachedAt = -1f;

    private void PLog(string s)
    {
        try
        {
            string dir = Path.Combine(Application.persistentDataPath, "CourtLogs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "pacing.txt"), Time.unscaledTime.ToString("0.00") + "  " + s + "\n");
        }
        catch (Exception) { }
    }

    // small reminder of the keys, bottom right of the screen
    private Canvas _hintCanvas;

    public string LogPath { get; private set; } = "";

    private void Awake()
    {
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private void Start()
    {
        _judge = FindFirstObjectByType<JudgeDirector>();
        if (_judge != null) _judge.JudgeSpoke += OnJudgeSpoke;
        foreach (var c in FindObjectsByType<ConvaiCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c.GetComponent<JudgeDirector>() == null && c.GetComponent<ConvaiPlayer>() != null) { _susanAudio = c.GetComponent<AudioSource>(); break; }
        StartCoroutine(SubscribeWhenReady());
    }

    private IEnumerator SubscribeWhenReady()
    {
        for (int i = 0; i < 300 && !_subscribed; i++)
        {
            var manager = ConvaiManager.ActiveManager;
            if (manager != null && manager.TryGetEventHub(out var hub) && hub != null)
            {
                _hub = hub;
                _playerToken = hub.Subscribe<PlayerTranscriptReceived>(OnPlayer);
                _characterToken = hub.Subscribe<CharacterTranscriptReceived>(OnCharacter);
                _subscribed = true;
                yield break;
            }
            yield return new WaitForSeconds(0.2f);
        }
        Debug.LogWarning("[CourtTranscript] Could not reach Convai's event hub: no captions for you and Susan.");
    }

    private void OnDestroy()
    {
        if (_subscribed && _hub != null)
        {
            _hub.Unsubscribe(_playerToken);
            _hub.Unsubscribe(_characterToken);
        }
        if (_judge != null) _judge.JudgeSpoke -= OnJudgeSpoke;
        FlushAndSave();
    }

    private void OnApplicationQuit() => FlushAndSave();

    // ---- The verdict banner ------------------------------------------------------------------------------------------
    // When the judge announces her verdict, a huge banner appears: WINNER (green) if she finds the defendant GUILTY (the
    // State, you, proved the case), LOSER (red) if she finds the defendant NOT GUILTY. Press Enter to close it.

    private enum Verdict { None, Guilty, NotGuilty, Contempt }   // Contempt: the judge ended the trial over your conduct (you lose)

    // A trial has started and has not ended yet (no verdict, no contempt).
    public bool TrialInProgress => _active && _verdict == Verdict.None;
    public int TrialNumber { get; private set; }               // goes up by one each time a trial starts
    private Verdict _verdict = Verdict.None;
    private float _verdictShowAt = -1f;
    private bool _bannerShown;
    private float _bannerStart;
    private Canvas _bannerCanvas;
    private Text _bannerTitle, _bannerSub, _bannerHint;

    // A verdict is only recognised in a sentence where the court FINDS or gives its VERDICT (so "the State asks the court to
    // find him guilty" or "I will decide whether he is guilty" do not count).
    private static readonly Regex FindingRx = new Regex(
        @"\b(?:i|the\s+court|this\s+court)\s+(?:now\s+)?(?:find|finds|hold|holds|declare|declares)\b[^.?!]{0,60}?\b(?<ng>not\s+)?guilty\b" +
        @"|\bverdict\b[^.?!]{0,60}?\b(?<ng2>not\s+)?guilty\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AcquitRx = new Regex(@"\b(?:acquit|acquits|acquitted|acquittal)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ConvictRx = new Regex(@"\b(?:i|the\s+court|this\s+court)\s+(?:now\s+)?convicts?\b|\bconvicted\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 1 = guilty (you win), -1 = not guilty (you lose), 0 = not a verdict.
    public static int ParseVerdict(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        Match m = FindingRx.Match(text);
        if (m.Success) return (m.Groups["ng"].Success || m.Groups["ng2"].Success) ? -1 : 1;
        if (AcquitRx.IsMatch(text)) return -1;
        if (ConvictRx.IsMatch(text)) return 1;
        return 0;
    }

    private void CheckVerdict(string judgeText, float clipSeconds)
    {
        if (_verdict != Verdict.None) return;
        if (JudgeDirector.DeclaresContempt(judgeText))
        {
            _verdict = Verdict.Contempt;
            _verdictShowAt = Time.unscaledTime + Mathf.Max(1f, clipSeconds) + 0.6f;
            Debug.Log("[CourtTranscript] Held in contempt of court - the trial is over, you lose.");
            return;
        }
        int v = ParseVerdict(judgeText);
        if (v == 0) return;
        _verdict = v > 0 ? Verdict.Guilty : Verdict.NotGuilty;
        _verdictShowAt = Time.unscaledTime + Mathf.Max(1f, clipSeconds) + 0.6f;     // after she has finished saying it
        Debug.Log("[CourtTranscript] Verdict: " + (v > 0 ? "GUILTY - you win" : "NOT GUILTY - you lose") + ". The banner appears when she finishes speaking.");
    }

    private void UpdateBanner(float now, Keyboard kb)
    {
        if (!_bannerShown)
        {
            if (_verdict != Verdict.None && now >= _verdictShowAt) ShowBanner(now);
            return;
        }
        // pop in
        float t = Mathf.Clamp01((now - _bannerStart) / 0.35f);
        float scale = Mathf.Lerp(0.4f, 1f, 1f - (1f - t) * (1f - t));
        if (_bannerTitle != null) _bannerTitle.transform.localScale = Vector3.one * scale;
        bool close = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) ||
                     XRButtons.PressedEither("TriggerButton");      // in a headset: pull either trigger
        if (close && now - _bannerStart > 1f)
        {
            _bannerShown = false;
            if (_bannerCanvas != null) _bannerCanvas.gameObject.SetActive(false);
        }
    }

    private void ShowBanner(float now)
    {
        EnsureBannerUi();
        bool win = _verdict == Verdict.Guilty;
        bool contempt = _verdict == Verdict.Contempt;
        _bannerTitle.text = win ? "WINNER" : contempt ? "CONTEMPT" : "LOSER";
        _bannerTitle.fontSize = contempt ? 220 : 330;
        _bannerTitle.color = win ? new Color(0.20f, 0.90f, 0.40f) : new Color(0.95f, 0.15f, 0.15f);
        _bannerSub.text = win
            ? "The court found the defendant GUILTY. You proved the State's case!"
            : contempt
                ? "Judge Samantha held you in contempt of court for disrespect. The trial is over - you lose."
                : "The court found the defendant NOT GUILTY. The State did not prove its case.";
        _bannerHint.text = XRButtons.InVR ? "Pull the trigger to close" : "Press Enter to close";
        _bannerShown = true;
        _bannerStart = now;
        _bannerCanvas.gameObject.SetActive(true);
        SaveFile();
    }

    private void EnsureBannerUi()
    {
        if (_bannerCanvas != null) return;
        _vr = XRSettings.isDeviceActive;

        var go = new GameObject("Court Verdict Banner");
        go.transform.SetParent(transform, false);
        _bannerCanvas = go.AddComponent<Canvas>();
        var scaler = go.AddComponent<CanvasScaler>();
        const float W = 1920f, H = 1080f;

        if (!_vr)
        {
            _bannerCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _bannerCanvas.sortingOrder = 500;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(W, H);
            scaler.matchWidthOrHeight = 0.5f;
        }
        else
        {
            _bannerCanvas.renderMode = RenderMode.WorldSpace;
            scaler.dynamicPixelsPerUnit = 2f;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(W, H);
            rt.localScale = Vector3.one * (3.2f / W);
            var cam = Camera.main;
            if (cam != null)
            {
                go.transform.SetParent(cam.transform, false);
                go.transform.localPosition = new Vector3(0f, 0f, 2.2f);
                go.transform.localRotation = Quaternion.identity;
            }
        }

        // a dark tint over the whole screen so the banner stands out
        var tint = new GameObject("Tint", typeof(RectTransform));
        var tr = tint.GetComponent<RectTransform>();
        tr.SetParent(go.transform, false);
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        var img = tint.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.62f);
        img.raycastTarget = false;

        _bannerTitle = MakeBannerText(go.transform, "Title", 330, FontStyle.Bold, new Vector2(W, 460f), new Vector2(0f, 90f));
        _bannerSub = MakeBannerText(go.transform, "Sub", 46, FontStyle.Bold, new Vector2(W - 200f, 140f), new Vector2(0f, -190f));
        _bannerSub.color = Color.white;
        _bannerHint = MakeBannerText(go.transform, "Hint", 34, FontStyle.Normal, new Vector2(W, 60f), new Vector2(0f, -330f));
        _bannerHint.color = new Color(0.8f, 0.8f, 0.85f);
    }

    private Text MakeBannerText(Transform parent, string name, int size, FontStyle style, Vector2 sizeDelta, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = pos;
        var t = go.AddComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
        outline.effectDistance = new Vector2(size > 100 ? 8f : 3f, size > 100 ? -8f : -3f);
        return t;
    }

    // ---- Starting a trial -------------------------------------------------------------------------------------------

    public void BeginTrial(string caseTitle)
    {
        FlushAndSave();
        _log.Clear();
        _open = null;
        _liveText = "";
        _title = caseTitle ?? "";
        _verdict = Verdict.None;
        _verdictShowAt = -1f;
        _bannerShown = false;
        if (_bannerCanvas != null) _bannerCanvas.gameObject.SetActive(false);
        _trialStart = Time.unscaledTime;
        _startedAt = DateTime.Now;
        _active = true;
        TrialNumber++;

        try
        {
            string dir = Path.Combine(Application.persistentDataPath, "CourtLogs");
            Directory.CreateDirectory(dir);
            string safe = _title.Replace(' ', '_');
            LogPath = Path.Combine(dir, "Court_" + safe + "_" + _startedAt.ToString("yyyyMMdd_HHmmss") + ".txt");
            SaveFile();
            Debug.Log("[CourtTranscript] Conversation log: " + LogPath + "   (press L in the game to read it)");
        }
        catch (Exception ex) { Debug.LogWarning("[CourtTranscript] Could not create the log file: " + ex.Message); }

        _logDirty = true;
        EnsureHintUi();
    }

    // A small reminder of the keys in the bottom right corner (normal screen only).
    private void EnsureHintUi()
    {
        if (_hintCanvas != null || XRSettings.isDeviceActive) return;
        var go = new GameObject("Court Key Hint");
        go.transform.SetParent(transform, false);
        _hintCanvas = go.AddComponent<Canvas>();
        _hintCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _hintCanvas.sortingOrder = 150;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var rtGo = new GameObject("Text", typeof(RectTransform));
        var rt = rtGo.GetComponent<RectTransform>();
        rt.SetParent(go.transform, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.sizeDelta = new Vector2(760f, 40f);
        rt.anchoredPosition = new Vector2(-24f, 12f);
        var t = rtGo.AddComponent<Text>();
        t.font = _font;
        t.fontSize = 22;
        t.alignment = TextAnchor.LowerRight;
        t.color = new Color(1f, 1f, 1f, 0.6f);
        t.text = "L: conversation log     C: case details";
        t.raycastTarget = false;
        var outline = rtGo.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
    }

    // ---- Receiving speech -------------------------------------------------------------------------------------------

    private void OnPlayer(PlayerTranscriptReceived e)
    {
        if (!_active) return;
        string text = (e.Text ?? "").Trim();
        if (text.Length == 0) return;
        if (!e.IsFinal) { _liveText = text; _liveTime = Time.unscaledTime; return; }

        if (text == _lastPlayerFinal && Time.unscaledTime - _lastPlayerFinalTime < 5f) return;
        _lastPlayerFinal = text;
        _lastPlayerFinalTime = Time.unscaledTime;
        _liveText = "";
        AddUtterance(CourtSpeaker.Prosecutor, text);
    }

    private void OnCharacter(CharacterTranscriptReceived e)
    {
        if (!_active || !e.IsFinal) return;
        if (_judge != null && _judge.SusanIsSuppressed) return;   // she was told to stay quiet, her answer is dropped
        AddUtterance(CourtSpeaker.Susan, e.Text);
    }

    private void OnJudgeSpoke(string text, float clipSeconds)
    {
        AddUtterance(CourtSpeaker.Judge, text);
        if (_open != null && _open.Who == CourtSpeaker.Judge)
        {
            _open.TimedStart = Time.unscaledTime;
            _open.TimedSeconds = clipSeconds;
        }
        if (_active) CheckVerdict(text, clipSeconds);
    }

    public void AddUtterance(CourtSpeaker who, string text)
    {
        if (!_active) return;
        text = (text ?? "").Trim();
        if (text.Length == 0) return;
        float now = Time.unscaledTime;

        // The judge's remarks are never merged: each one is paced by the length of its own audio clip.
        if (who != CourtSpeaker.Judge && _open != null && _open.Who == who && now - _open.LastAdded < mergeWindow)
        {
            // The same words are sometimes reported twice (a draft and a corrected version): keep only the longer one.
            string last = _open.Fragments[_open.Fragments.Count - 1];
            string a = Normalize(last), b = Normalize(text);
            if (b.Length > 0 && (a == b || a.Contains(b))) { _open.LastAdded = now; return; }
            if (a.Length > 0 && b.Contains(a)) _open.Fragments[_open.Fragments.Count - 1] = text;
            else _open.Fragments.Add(text);
            _open.LastAdded = now;
            RebuildWords(_open);
            _open.Done = false;                       // more words arrived: keep revealing them
        }
        else
        {
            CloseOpen();
            _open = new Entry { Time = now - _trialStart, Who = who, LastAdded = now, Created = now, ShownAt = now,
                                Paced = who != CourtSpeaker.Prosecutor };
            _open.Fragments.Add(text);
            RebuildWords(_open);
            if (!_open.Paced) { _open.Revealed = _open.Words.Length; _open.Done = true; }
            _log.Add(_open);
        }
        _logDirty = true;
    }

    private static void RebuildWords(Entry e)
    {
        e.Words = e.Text.Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        e.Cum = new float[e.Words.Length + 1];
        for (int w = 0; w < e.Words.Length; w++)
        {
            int letters = 0;
            foreach (char ch in e.Words[w]) if (char.IsLetterOrDigit(ch)) letters++;
            e.Cum[w + 1] = e.Cum[w] + letters + 2f;
        }
        e.Boundaries.Clear();
        for (int i = 0; i < e.Words.Length; i++)
        {
            char last = e.Words[i][e.Words[i].Length - 1];
            if (last == ',' || last == '.' || last == ';' || last == ':' || last == '?' || last == '!') e.Boundaries.Add(i + 1);
        }
        if (e.Words.Length > 0 && (e.Boundaries.Count == 0 || e.Boundaries[e.Boundaries.Count - 1] != e.Words.Length))
            e.Boundaries.Add(e.Words.Length);
    }

    // The smallest phrase end that is at least 'from' words in.
    private static int NextBoundary(Entry e, int from)
    {
        foreach (int b in e.Boundaries) if (b >= from) return b;
        return e.Words.Length;
    }

    // The phrase end closest to 'expected' words, but never fewer than 'atLeast'.
    private static int NearestBoundary(Entry e, float expected, int atLeast)
    {
        int best = e.Words.Length;
        float bestDist = float.MaxValue;
        foreach (int b in e.Boundaries)
        {
            if (b < atLeast) continue;
            float d = Mathf.Abs(b - expected);
            if (d < bestDist) { bestDist = d; best = b; }
        }
        return best;
    }

    // ---- Caption pacing: words appear as they are spoken ------------------------------------------------------------

    private void AdvanceTo(Entry e, float words, float now)
    {
        words = Mathf.Min(words, e.Words.Length);
        if (words <= e.Revealed) return;
        e.Revealed = words;
        e.ShownAt = now;
        if (e.Revealed >= e.Words.Length - 0.001f) { e.Revealed = e.Words.Length; e.Done = true; }
    }

    // Is Susan's voice coming out of her speaker right now? (Convai's own "is speaking" flag proved unreliable.)
    private void MeasureSusanVoice(float now)
    {
        if (_susanAudio == null || !_susanAudio.isPlaying) return;
        _susanAudio.GetOutputData(_voiceSamples, 0);
        float sum = 0f;
        for (int i = 0; i < _voiceSamples.Length; i++) sum += _voiceSamples[i] * _voiceSamples[i];
        if (Mathf.Sqrt(sum / _voiceSamples.Length) > 0.003f) _lastVoice = now;
    }

    // Words are timed by their length (a long word takes longer to say): "weight" = letters + 2.
    private static float WeightAtWords(Entry e, float words)
    {
        int i = Mathf.Clamp(Mathf.FloorToInt(words), 0, e.Words.Length);
        if (i >= e.Words.Length) return e.Cum[e.Words.Length];
        return e.Cum[i] + (e.Cum[i + 1] - e.Cum[i]) * (words - i);
    }

    private static float WordsAtWeight(Entry e, float weight)
    {
        int n = e.Words.Length;
        if (weight <= 0f || n == 0) return 0f;
        if (weight >= e.Cum[n]) return n;
        int i = 0;
        while (i < n && e.Cum[i + 1] <= weight) i++;
        return i + (weight - e.Cum[i]) / Mathf.Max(0.001f, e.Cum[i + 1] - e.Cum[i]);
    }

    private void UpdatePacing(float now)
    {
        // Judge: her clip length is known, so her words are spread over it.
        for (int i = Mathf.Max(0, _log.Count - 4); i < _log.Count; i++)
        {
            var j = _log[i];
            if (!j.Paced || j.Done || j.Who != CourtSpeaker.Judge) continue;
            // Follow the real playback position of her clip (a bit behind it); before it starts or after it ends, use the clock.
            float t = j.TimedSeconds > 0.1f ? (now - j.TimedStart - 0.25f) / (j.TimedSeconds * 1.05f) : 1f;
            var ja = _judge != null ? _judge.GetComponent<AudioSource>() : null;
            if (ja != null && ja.isPlaying && ja.clip != null && ja.clip.length > 0.2f && Mathf.Abs(ja.clip.length - j.TimedSeconds) < 0.3f)
                t = Mathf.Max(0f, ja.time - 0.1f) / ja.clip.length;
            AdvanceTo(j, WordsAtWeight(j, j.Cum[j.Words.Length] * Mathf.Clamp01(t)), now);
        }

        // Susan: her text arrives about a second BEFORE her voice, so it is held back until her voice starts. After that the
        // caption advances ONLY while her voice is actually audible, at her learned speaking pace. When her voice stalls
        // (the audio arrives in bursts) the caption stalls with it, so it can never run ahead; the pace is re-learned after every
        // answer. (No phrase snapping: her stalls are not where the punctuation is.)
        MeasureSusanVoice(now);
        float dt = Mathf.Clamp(now - _lastTick, 0f, 0.25f);
        _lastTick = now;
        Entry s = null;
        for (int i = Mathf.Max(0, _log.Count - 6); i < _log.Count; i++)
            if (_log[i].Who == CourtSpeaker.Susan && !_log[i].Done) { s = _log[i]; break; }
        if (s == null) return;

        bool heard = now - _lastVoice < 0.12f;
        bool voiceNow = now - _lastVoice < 0.06f;

        if (!s.VoiceSeen)
        {
            if (heard && _lastVoice >= s.Created) s.VoiceSeen = true;
            else
            {
                if (now - s.Created > 6f) AdvanceTo(s, s.Words.Length, now);   // no voice at all: never leave a caption hidden
                return;
            }
        }

        if (voiceNow) s.Audible += dt;
        AdvanceTo(s, WordsAtWeight(s, s.Audible * _rate * CaptionSlack), now);

        if (logPacing && now >= _nextPacingSample)
        {
            _nextPacingSample = now + 0.5f;
            PLog("sample  voice=" + (heard ? "ON " : "off") + "  audible=" + s.Audible.ToString("0.0") + "s  shown=" + s.Revealed.ToString("0.0") + "/" + s.Words.Length + "  rate=" + _rate.ToString("0.0"));
        }

        // Her voice has finished: show whatever is left, and learn her pace from this answer.
        if (!heard && now - _lastVoice > 2f && now - s.LastAdded > 1f)
        {
            if (s.Audible > 1.5f)
            {
                float measured = s.Cum[s.Words.Length] / s.Audible;
                float old = _rate;
                _rate = Mathf.Clamp(Mathf.Lerp(_rate, measured, 0.6f), 14f, 40f);
                if (logPacing) PLog("VOICE FINISHED  caption was at word " + s.Revealed.ToString("0.0") + " of " + s.Words.Length + "; audible " + s.Audible.ToString("0.0") + " s; measured " + measured.ToString("0.0") + " units/s; rate " + old.ToString("0.0") + " -> " + _rate.ToString("0.0"));
            }
            AdvanceTo(s, s.Words.Length, now);
        }
    }

    // For testing the caption pacing without any sound (used by editor tools, not by the game).
    public void SimReset() { _log.Clear(); _open = null; _active = true; _segActive = false; _lastVoice = -999f; _rate = StartRate; _capReachedAt = -1f; }
    public void SimStep(float now, bool voiceOn) { if (voiceOn) _lastVoice = now; UpdatePacing(now); }
    public string SimCaption(float now) => string.Join("\n", BuildCaptionLines(now));
    public void SimShowBanner(bool guilty) { _verdict = guilty ? Verdict.Guilty : Verdict.NotGuilty; _bannerShown = false; ShowBanner(Time.unscaledTime); }
    public int SimShown()
    {
        for (int i = _log.Count - 1; i >= 0; i--) if (_log[i].Who == CourtSpeaker.Susan) return ShownWords(_log[i]);
        return -1;
    }

    // How many words of this line are on show right now.
    private static int ShownWords(Entry e)
    {
        if (!e.Paced || e.Done) return e.Words.Length;
        return Mathf.Clamp(Mathf.FloorToInt(e.Revealed + 0.0001f), 0, e.Words.Length);
    }

    // The words of a line are grouped into pages of whole phrases (up to maxChars each). This returns the page that holds
    // the latest word on show, so a long answer shows the part being spoken now instead of cutting off its start with "...".
    private static string PageText(Entry e, int shown, int maxChars)
    {
        shown = Mathf.Clamp(shown, 0, e.Words.Length);
        if (shown == 0) return "";
        int pageStart = 0, len = 0, phraseStart = 0;
        foreach (int b in e.Boundaries)
        {
            int phraseLen = 0;
            for (int i = phraseStart; i < b; i++) phraseLen += e.Words[i].Length + 1;
            if (len > 0 && len + phraseLen > maxChars) { pageStart = phraseStart; len = 0; }   // this phrase begins a new page
            if (shown <= b) break;
            len += phraseLen;
            phraseStart = b;
        }
        return string.Join(" ", e.Words, pageStart, shown - pageStart);
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private void CloseOpen()
    {
        if (_open == null) return;
        _open = null;
        SaveFile();
    }

    private void FlushAndSave()
    {
        _open = null;
        SaveFile();
    }

    // ---- The log file -----------------------------------------------------------------------------------------------

    private static string Label(CourtSpeaker who)
    {
        switch (who)
        {
            case CourtSpeaker.Prosecutor: return "Prosecutor (You)";
            case CourtSpeaker.Susan: return "Susan (Defense)";
            default: return "Judge Samantha";
        }
    }

    private static string Colour(CourtSpeaker who)
    {
        switch (who)
        {
            case CourtSpeaker.Prosecutor: return ColProsecutor;
            case CourtSpeaker.Susan: return ColSusan;
            default: return ColJudge;
        }
    }

    private static string Stamp(float seconds)
    {
        int s = Mathf.Max(0, (int)seconds);
        return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
    }

    private void SaveFile()
    {
        if (string.IsNullOrEmpty(LogPath)) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("COURT LOG - " + _title + " (fictional case)");
            sb.AppendLine("Started: " + _startedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("You are the prosecutor. Susan is the defense attorney. Judge Samantha presides.");
            sb.AppendLine(new string('-', 70));
            foreach (var e in _log)
                sb.AppendLine("[" + Stamp(e.Time) + "] " + Label(e.Who) + ": " + e.Text);
            if (_verdict != Verdict.None)
            {
                sb.AppendLine(new string('-', 70));
                sb.AppendLine(_verdict == Verdict.Guilty
                    ? "VERDICT: GUILTY - the State proved its case. You WON."
                    : _verdict == Verdict.Contempt
                        ? "HELD IN CONTEMPT OF COURT - the judge ended the trial over your conduct. You LOST."
                        : "VERDICT: NOT GUILTY - the State did not prove its case. You LOST.");
            }
            File.WriteAllText(LogPath, sb.ToString());
        }
        catch (Exception ex) { Debug.LogWarning("[CourtTranscript] Could not save the log: " + ex.Message); }
    }

    // ---- Update: input, captions, log window -----------------------------------------------------------------------

    private void Update()
    {
        if (!_active) return;
        float now = Time.unscaledTime;

        var kb = Keyboard.current;
        UpdateBanner(now, kb);
        // L, or Y on the left controller (the left MENU button on a Vive wand, which has no Y)
        bool toggle = (kb != null && kb.lKey.wasPressedThisFrame) || XRButtons.Pressed(XRButtons.Left, "SecondaryButton", "MenuButton");
        if (toggle) SetLogOpen(!_logOpen);

        if (_logOpen && _logScroll != null)
        {
            // Smooth scrolling: thumbstick (either hand) in a headset, mouse wheel / arrow keys on a PC.
            const float speed = 800f;                                    // pixels per second
            float dt = Time.unscaledDeltaTime;
            float stickY = XRButtons.Stick(XRButtons.Right).y;
            if (Mathf.Abs(stickY) < 0.2f) stickY = XRButtons.Stick(XRButtons.Left).y;
            if (Mathf.Abs(stickY) > 0.2f) _logScroll.ScrollBy(-stickY * speed * dt);   // push up = earlier lines
            if (kb != null)
            {
                if (kb.upArrowKey.isPressed) _logScroll.ScrollBy(-speed * dt);
                if (kb.downArrowKey.isPressed) _logScroll.ScrollBy(speed * dt);
                if (kb.pageUpKey.wasPressedThisFrame) _logScroll.ScrollBy(-_logScroll.ViewHeight * 0.9f);
                if (kb.pageDownKey.wasPressedThisFrame) _logScroll.ScrollBy(_logScroll.ViewHeight * 0.9f);
                if (kb.homeKey.wasPressedThisFrame) _logScroll.ScrollToTop();
                if (kb.endKey.wasPressedThisFrame) _logScroll.ScrollToBottom();
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.1f) _logScroll.ScrollBy(-Mathf.Sign(wheel) * 90f);
            }
        }

        if (_open != null && now - _open.LastAdded > mergeWindow) CloseOpen();

        UpdatePacing(now);

        if (logPacing && now >= _nextTrace)
        {
            _nextTrace = now + 0.4f;
            var ja = _judge != null ? _judge.GetComponent<AudioSource>() : null;
            bool judgeOn = ja != null && ja.isPlaying;
            bool susanOn = now - _lastVoice < 0.12f;
            if (judgeOn || susanOn || _liveText.Length > 0)
            {
                string cap = (_capShown ?? "").Replace("\n", " | ");
                int p = cap.IndexOf("</color></b>");
                string who = p > 0 ? cap.Substring(0, p).Replace("<b><color=", "").Replace(">", " ") : "-";
                string body = p > 0 ? cap.Substring(p + 12) : cap;
                PLog("TRACE  susanVoice=" + (susanOn ? "ON " : "off") + " judgeAudio=" + (judgeOn ? "ON " : "off") + " live=" + (_liveText.Length > 0 ? "Y" : "n") +
                     "  caption[" + who + "] " + body.Length + " chars: ..." + (body.Length > 40 ? body.Substring(body.Length - 40) : body));
            }
        }

        if (now >= _nextRefresh)
        {
            _nextRefresh = now + 0.15f;
            RefreshCaptions();
            if (_logOpen && _logDirty) RefreshLog();
        }

        KeepCaptionsInView();
    }

    // ---- Captions ---------------------------------------------------------------------------------------------------

    private static string Tail(string s, int max)
    {
        if (s.Length <= max) return s;
        string t = s.Substring(s.Length - max);
        int sp = t.IndexOf(' ');
        return "…" + (sp > 0 && sp < 40 ? t.Substring(sp) : t);
    }

    private string NameTag(CourtSpeaker who) => "<b><color=" + Colour(who) + ">" + Label(who) + ":</color></b> ";

    private void RefreshCaptions()
    {
        if (!captionsOn || _logOpen) { if (_capPanel != null) _capPanel.gameObject.SetActive(false); _capShown = "\u0001"; return; }
        float now = Time.unscaledTime;

        var lines = BuildCaptionLines(now);
        string shown = string.Join("\n", lines);
        if (shown == _capShown) return;
        _capShown = shown;

        if (lines.Count == 0) { if (_capPanel != null) _capPanel.gameObject.SetActive(false); return; }
        EnsureCaptionUi();
        _capText.text = shown;
        _capPanel.gameObject.SetActive(true);
    }

    // The caption lines to show right now (also used by SimCaption for tests).
    private List<string> BuildCaptionLines(float now)
    {
        // The newest line that has been (at least partly) spoken. A long line shows only the PAGE being spoken now
        // (whole phrases, no cutting off with "..."); the earlier pages are in the log (L).
        // Only the CURRENT speaker is on screen: the moment someone else starts to speak, the previous speaker's text goes.
        // Your own speech is one caption with ONE name tag, however many times you pause or stammer (the pieces are joined).
        // The earlier lines are in the log (L).
        var lines = new List<string>();
        Entry last = _log.Count > 0 ? _log[_log.Count - 1] : null;

        // You are speaking now (not final yet) and nobody else has spoken since you began.
        bool liveShown = _liveText.Length > 0 && now - _liveTime < 4f && (last == null || _liveTime >= last.Created);

        if (liveShown)
        {
            string before = "";
            if (last != null && last.Who == CourtSpeaker.Prosecutor) before = ProsecutorRunText();
            string live = _liveText;
            string all = (before.Length > 0 ? before + " " : "") + live;
            if (all.Length > captionMaxChars)
            {
                string tail = Tail(all, captionMaxChars);
                lines.Add(NameTag(CourtSpeaker.Prosecutor) + tail);
            }
            else
                lines.Add(NameTag(CourtSpeaker.Prosecutor) + before + (before.Length > 0 ? " " : "") + "<i>" + live + "</i>");
            return lines;
        }

        if (last == null || ShownWords(last) == 0) return lines;    // someone new is about to speak: show nothing of the old speaker

        float visible = captionSeconds + Mathf.Min(6f, last.Text.Length / 30f);
        if (now - Mathf.Max(last.LastAdded, last.ShownAt) > visible) return lines;

        if (last.Who == CourtSpeaker.Prosecutor)
            lines.Add(NameTag(CourtSpeaker.Prosecutor) + Tail(ProsecutorRunText(), captionMaxChars));
        else
            lines.Add(NameTag(last.Who) + PageText(last, ShownWords(last), captionPageChars));
        return lines;
    }

    // Everything you have just said, joined into one text (your pauses and restarts make several log entries).
    private string ProsecutorRunText()
    {
        int i = _log.Count - 1;
        while (i > 0 && _log[i - 1].Who == CourtSpeaker.Prosecutor) i--;
        var sb = new StringBuilder();
        for (; i < _log.Count && _log[i].Who == CourtSpeaker.Prosecutor; i++)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(_log[i].Text);
        }
        return sb.ToString();
    }

    private void EnsureCaptionUi()
    {
        if (_capCanvas != null) return;
        _vr = XRSettings.isDeviceActive;

        var go = new GameObject("Court Captions");
        go.transform.SetParent(transform, false);
        _capCanvas = go.AddComponent<Canvas>();
        var scaler = go.AddComponent<CanvasScaler>();

        const float W = 1500f, H = 250f;
        var panelGo = new GameObject("Panel", typeof(RectTransform));
        _capPanel = panelGo.GetComponent<RectTransform>();
        _capPanel.SetParent(go.transform, false);
        _capPanel.sizeDelta = new Vector2(W, H);

        if (!_vr)
        {
            // Normal screen: an overlay is drawn on top of every camera, including Samantha's close-up camera.
            _capCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _capCanvas.sortingOrder = 200;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _capPanel.anchorMin = _capPanel.anchorMax = new Vector2(0.5f, 0f);
            _capPanel.pivot = new Vector2(0.5f, 0f);
            _capPanel.anchoredPosition = new Vector2(0f, 40f);
        }
        else
        {
            // Headset: floats in front of you (it is moved onto the camera in KeepCaptionsInView).
            _capCanvas.renderMode = RenderMode.WorldSpace;
            scaler.dynamicPixelsPerUnit = 3f;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(W, H);
            rt.localScale = Vector3.one * (1.3f / W);
            _capPanel.anchorMin = _capPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _capPanel.pivot = new Vector2(0.5f, 0.5f);
            _capPanel.anchoredPosition = Vector2.zero;
        }

        var bg = panelGo.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.66f);
        bg.raycastTarget = false;

        var textGo = new GameObject("Text", typeof(RectTransform));
        var tr = textGo.GetComponent<RectTransform>();
        tr.SetParent(_capPanel, false);
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(28f, 14f);
        tr.offsetMax = new Vector2(-28f, -14f);
        _capText = textGo.AddComponent<Text>();
        _capText.font = _font;
        _capText.fontSize = 36;
        _capText.alignment = TextAnchor.LowerLeft;
        _capText.supportRichText = true;
        _capText.color = new Color(0.95f, 0.95f, 0.95f);
        _capText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _capText.verticalOverflow = VerticalWrapMode.Overflow;
        _capText.raycastTarget = false;
        _capText.resizeTextForBestFit = true;
        _capText.resizeTextMinSize = 20;
        _capText.resizeTextMaxSize = 36;
        var outline = textGo.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(2f, -2f);
    }

    private void KeepCaptionsInView()
    {
        if (_capCanvas == null || !_vr) return;
        var cam = Camera.main;
        if (cam == null) return;
        var t = _capCanvas.transform;
        if (t.parent != cam.transform) t.SetParent(cam.transform, false);
        t.localPosition = new Vector3(0f, -0.32f, 1.3f);
        t.localRotation = Quaternion.identity;
    }

    // ---- Log window (L) ---------------------------------------------------------------------------------------------

    private void SetLogOpen(bool open)
    {
        _logOpen = open;
        if (open)
        {
            EnsureLogUi();
            _logCanvas.gameObject.SetActive(true);
            if (_vr) PlaceLogInFront();
            _logDirty = true;
            RefreshLog();
            _logScroll.ScrollToBottom();          // open at the newest lines; scroll up to read earlier ones
        }
        else if (_logCanvas != null) _logCanvas.gameObject.SetActive(false);
    }

    private void PlaceLogInFront()
    {
        var cam = Camera.main;
        if (cam == null) return;
        Vector3 fwd = cam.transform.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude < 0.01f ? Vector3.forward : fwd.normalized;
        Vector3 pos = cam.transform.position + fwd * 1.7f;
        pos.y += 0.1f;
        _logCanvas.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));
    }

    private void EnsureLogUi()
    {
        if (_logCanvas != null) return;
        _vr = XRSettings.isDeviceActive;

        var go = new GameObject("Court Log Window");
        go.transform.SetParent(transform, false);
        _logCanvas = go.AddComponent<Canvas>();
        var scaler = go.AddComponent<CanvasScaler>();

        const float W = 1500f, H = 860f;
        var panelGo = new GameObject("Panel", typeof(RectTransform));
        var panel = panelGo.GetComponent<RectTransform>();
        panel.SetParent(go.transform, false);
        panel.sizeDelta = new Vector2(W, H);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;

        if (!_vr)
        {
            _logCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _logCanvas.sortingOrder = 300;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }
        else
        {
            _logCanvas.renderMode = RenderMode.WorldSpace;
            scaler.dynamicPixelsPerUnit = 3f;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(W, H);
            rt.localScale = Vector3.one * (2.0f / W);
        }

        var bg = panelGo.AddComponent<Image>();
        bg.color = new Color(0.04f, 0.05f, 0.08f, 0.96f);
        bg.raycastTarget = false;

        _logTitle = MakeText(panel, "Title", 40, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(W - 60f, 70f), new Vector2(0f, H / 2f - 45f));
        _logHint = MakeText(panel, "Hint", _vr ? 26 : 22, FontStyle.Normal, TextAnchor.MiddleCenter, new Vector2(W - 60f, 60f), new Vector2(0f, -H / 2f + 40f));
        // The whole conversation in one big, readable text that scrolls (it used to shrink a page of lines to fit).
        _logScroll = ScrollTextView.Create(panel, "Body", _font, _vr ? 38 : 30, new Color(0.92f, 0.94f, 0.97f),
                                           new Vector2(W - 80f, H - 190f), new Vector2(0f, -5f));
        _logTitle.color = Color.white;
        _logHint.color = new Color(0.7f, 0.75f, 0.85f);
    }

    private Text MakeText(RectTransform parent, string name, int size, FontStyle style, TextAnchor anchor, Vector2 sizeDelta, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = pos;
        var t = go.AddComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.supportRichText = true;
        t.color = new Color(0.92f, 0.94f, 0.97f);
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.raycastTarget = false;
        return t;
    }

    private void RefreshLog()
    {
        _logDirty = false;
        if (_logCanvas == null) return;

        _logTitle.text = "COURT LOG  -  " + _title.ToUpperInvariant();

        // The whole conversation; the view scrolls. If you are reading the newest lines, new ones keep coming into view.
        var sb = new StringBuilder();
        if (_log.Count == 0) sb.Append("<i>Nothing has been said yet.</i>");
        for (int i = 0; i < _log.Count; i++)
        {
            var e = _log[i];
            sb.Append("<color=#8A93A6>[").Append(Stamp(e.Time)).Append("]</color> ")
              .Append(NameTag(e.Who)).Append(e.Text).Append("\n\n");
        }
        _logScroll.SetText(sb.ToString(), keepBottom: true);

        string where = string.IsNullOrEmpty(LogPath) ? "" : "Saved to: " + LogPath + "\n";
        _logHint.text = where + (XRButtons.InVR
                            ? "Y (left controller): close   |   thumbstick up / down: scroll   |   "
                            : "L: close   |   mouse wheel / Up / Down / PageUp / PageDown: scroll   |   Home: start   End: newest   |   ") +
                        _log.Count + (_log.Count == 1 ? " line" : " lines");
    }
}
