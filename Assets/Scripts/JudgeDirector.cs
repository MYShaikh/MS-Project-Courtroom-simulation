using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Convai.Domain.DomainEvents.Transcript;
using Convai.Domain.EventSystem;
using Convai.Runtime;
using Convai.Runtime.Adapters.Networking;
using Convai.Runtime.Components;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Put this on the JUDGE (Samantha), next to her Convai Character, AudioSource and Simple Mouth.
//
// You are the PROSECUTOR and Susan (the defense attorney) is the one in the live Convai conversation with you. The judge
// listens in the background: after each exchange (what you said + what Susan answered) the lines are sent to Samantha's
// Convai character as plain text. (The field _prosecutor below holds Susan, the other character.) She either
// answers "SILENT" (nothing happens) or says something, and then her voice is played from her own AudioSource.
// Say "objection" or "your honor" and the judge is asked straight away without waiting for Susan.
public class JudgeDirector : MonoBehaviour
{
    // You are the PROSECUTOR; Susan (the NPC) is the DEFENSE attorney. (Renamed fields, so scenes saved with the old
    // names pick up these values instead of the old text.)
    [SerializeField] private string playerRoleName = "Prosecutor";
    [SerializeField] private string susanRoleName = "Defense counsel Susan";
    [SerializeField] private float quietSeconds = 1.8f;       // how long Susan must be quiet before the exchange counts as finished
    [SerializeField] private float maxWaitForSusan = 20f;     // if Susan never answers, send what we have after this long
    [SerializeField] private float maxHoldSeconds = 30f;      // a remark the judge could not make in this time is dropped
    [SerializeField] [Range(0f, 1f)] private float voiceVolume = 1f;
    [SerializeField] [Range(0f, 1f)] private float spatialBlend = 0.3f;   // 0 = same loudness everywhere, 1 = fully 3D (faint from far away)
    [SerializeField] private bool logTranscript = true;

    // There are no witness characters in the game, so evidence is stated for the record ("an offer of proof").
    private const string Procedure =
        "HOW THIS TRIAL PROCEEDS: There are no live witnesses and no one is sworn in. Each side presents its evidence by stating, " +
        "for the record, what a witness is expected to say or what a document or record shows. Accept those statements as the " +
        "evidence, and NEVER ask a lawyer to call a witness or to begin a direct examination. The order is: opening statements, " +
        "the State's evidence, the State rests, the defense's evidence, the defense rests, closing statements (the State first), " +
        "then your verdict. STRICT RULES: opening statements are NOT evidence; after the State's opening, invite the defense's opening, " +
        "and after both openings you MUST say to the State, in these words, 'Does the State present its evidence?' and wait. " +
        "NEVER say or decide that a side has rested: only the side's own lawyer can rest, by saying so. Do NOT ask the defense to " +
        "present evidence or whether it rests until the State has said it rests. If a lawyer describes the other side's witnesses, " +
        "stop it: each side states only its own witnesses' expected testimony. When a side says it rests, acknowledge it in one " +
        "sentence and invite the other side to proceed. " +
        "When both sides have rested, invite closing statements. After both closing statements, give your verdict with brief " +
        "reasons, holding the State to proof beyond a reasonable doubt. HOW TO DECIDE: apply the legal elements stated in the case " +
        "file to the facts and evidence actually presented. Reasonable doubt means a doubt based on reason and the evidence; it is not " +
        "a merely possible, speculative or imaginary doubt, and a defense argument that rests only on speculation does not create one. " +
        "Weigh both sides fairly: if the evidence presented, taken together, proves every element beyond a reasonable doubt, you must " +
        "find the defendant guilty; if it does not, you must find the defendant not guilty. Do not default to either verdict.";

    // (Renamed so the new wording replaces the old text saved in the scene.)
    [TextArea(4, 10)]
    [SerializeField]
    private string courtroomInstructionsV5 =
        "You are Judge Samantha, presiding in your courtroom, and you are standing at the bench. Below is what was just said " +
        "in the courtroom by the prosecutor for the State and by Susan, the defense attorney. " + Procedure + " Speak ONLY when a judge " +
        "would: to rule on an objection, to address a procedural or decorum problem, to correct a clear misstatement of the rules, " +
        "to instruct counsel, when counsel speaks to you directly, or to move the trial to its next stage as described above. " +
        "If nothing needs saying, reply with exactly the single word SILENT. " +
        "If you do speak, use one to three short sentences, as the judge. You favor neither side.";

    // Used when you speak to the judge directly: she must answer (no SILENT).
    [TextArea(3, 8)]
    [SerializeField]
    private string addressedInstructionsV5 =
        "You are Judge Samantha, presiding in your courtroom, and you are standing at the bench. The prosecutor for the State has just " +
        "spoken directly to you. " + Procedure + " Answer as the judge, in one to three short sentences. If it was an objection or a " +
        "motion, rule on it, fairly and without favoring either side. If it was an offer of evidence or a statement that a side rests, " +
        "accept it and move the trial to its next stage.";

    [SerializeField] private float suppressSeconds = 10f;      // how long Susan is kept quiet after you speak to the judge
    [SerializeField] private float judgeFloorSeconds = 25f;    // after the judge spoke, a line with no name is taken as your answer to her

    // ---- Decorum: warnings, then contempt of court ----------------------------------------------------------------------
    // If you insult or mock anyone in court, the judge warns you: a first warning, then a final warning. The third time she
    // holds you in contempt of court, the trial ends at once and you lose. The warnings are counted here (from what she says),
    // so the count never gets lost, and she is told the count every time she is asked.
    private int _warnings;
    private bool _heldInContempt;
    public bool HeldInContempt => _heldInContempt;
    public int Warnings => _warnings;

    private string DecorumRule() =>
        "DECORUM RULE: If the prosecutor insults or mocks anyone in the courtroom (the court, the defendant, defense counsel or a " +
        "witness), makes remarks about someone's looks, or uses profanity, you MUST respond to it (never reply SILENT to it). " +
        "Firm argument, objections and criticism of the evidence or of the other side's case are NOT disrespect. " +
        "Disorderly physical conduct (walking up to the bench, to the defendant or to opposing counsel without permission) is " +
        "also misconduct: respond to it sternly under this same rule. " +
        "Warnings already given to the prosecutor in this trial: " + _warnings + ". " +
        "If that number is 0, reprimand counsel and say the words 'this is your first warning'. " +
        "If it is 1, reprimand counsel and say the words 'this is your final warning; one more and you will be held in contempt'. " +
        "If it is 2 or more, say exactly: 'I hold the State's counsel in contempt of court. This trial is over.' and nothing else.";

    private static readonly Regex ContemptRx = new Regex(
        @"\b(?:i|the\s+court|this\s+court)\s+(?:(?:now|hereby|therefore)\s+)*(?:hold|holds|find|finds)\s+" +
        @"(?:you|counsel|the\s+state(?:'|’)?s\s+counsel|counsel\s+for\s+the\s+state|the\s+prosecutor)\b[^.?!]{0,40}?\bin\s+contempt\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FinalWarningRx = new Regex(@"\b(?:final|last)\s+warning\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FirstWarningRx = new Regex(@"\b(?:first|formal)\s+warning\b|\b(?:this|that)\s+is\s+(?:your|a)\s+warning\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // True when the judge's words hold the prosecutor in contempt ("I will hold you in contempt" is only a threat and does not count).
    public static bool DeclaresContempt(string judgeText) => !string.IsNullOrEmpty(judgeText) && ContemptRx.IsMatch(judgeText);

    // Called by CourtroomConductGuard when you walk right up to the judge's bench, the defendant or Susan. You have already been
    // put back at the State's table; the judge now reacts at once (a warning, or contempt if you have had your warnings).
    public void ReportDisorderlyConduct(string approached)
    {
        if (_heldInContempt) return;
        string what = "The prosecutor just left the State's table and walked right up to " + approached +
                      " without permission, which is disorderly physical conduct in the courtroom. The court officer has " +
                      "returned the prosecutor to the State's table.";
        Debug.Log("[JudgeDirector] Disorderly conduct: the prosecutor walked up to " + approached + ".");
        _lines.Add("[COURTROOM EVENT, not spoken] " + what);
        if (_firstLineTime < 0f) _firstLineTime = Time.time;
        _mustAnswer = true;                  // the judge must react (no SILENT)
        if (_prosecutor != null)
        {
            try { _prosecutor.SendDynamicInfo("[In the courtroom] " + what); }      // Susan knows, and can use it against you
            catch (Exception ex) { Debug.LogWarning("[JudgeDirector] Could not inform Susan: " + ex.Message); }
        }
        TrySend();
    }

    private void UpdateDecorum(string said)
    {
        if (DeclaresContempt(said))
        {
            _heldInContempt = true;
            _lines.Clear();
            Debug.Log("[JudgeDirector] The prosecutor has been held in CONTEMPT of court. The trial is over.");
        }
        else if (FinalWarningRx.IsMatch(said)) { _warnings = Mathf.Max(_warnings, 2); Debug.Log("[JudgeDirector] Final warning given to the prosecutor."); }
        else if (FirstWarningRx.IsMatch(said)) { _warnings = Mathf.Max(_warnings, 1); Debug.Log("[JudgeDirector] First warning given to the prosecutor."); }
    }

    private const string Url = "https://api.convai.com/character/getResponse";

    private ConvaiCharacter _self;
    private ConvaiCharacter _prosecutor;
    private AudioSource _audio;
    private IEventHub _hub;
    private SubscriptionToken _playerToken, _characterToken;
    private bool _subscribed;

    private readonly List<string> _lines = new List<string>();
    private string _susanBuffer = "";
    private float _lastSusanFragment = -999f;
    private string _lastPlayerText = "";
    private float _lastPlayerTime = -999f;
    private float _firstLineTime = -999f;
    private bool _inFlight;
    private string _sessionId = "-1";

    // Taking turns: only one of the two speaks at a time.
    private AudioClip _pendingClip;
    private string _pendingText = "";
    private float _pendingSince;
    private float _lastPlayerActivity = -999f;
    private float _lastSusanSpeakEnd = -999f;
    private bool _awaitingSusan;
    private float _awaitingSince;
    private bool _susanStarted;
    private bool _judgeSpeaking;
    private float _judgeStart;
    private bool _micMutedByUs;
    private bool _susanWasTalking;
    private bool _judgePaused;
    private AudioSource _susanAudio;
    private float _susanLastAudible = -999f;
    private readonly float[] _samples = new float[512];
    private readonly float[] _window = new float[1024];
    private float _voiceLevel, _voiceBrightness;
    private int _analysedFrame = -1;

    // Routing: when you speak to the judge, Susan must not answer.
    private float _susanSuppressUntil = -999f;
    private bool _susanMutedByUs;
    private float _nextInterrupt;
    private float _judgeFloorUntil = -999f;
    private bool _mustAnswer;
    private ConvaiRoomManager _room;

    private bool Suppressing => Time.time < _susanSuppressUntil;

    // When the judge asks Susan something ("Ms. Susan, does the defense wish to cross-examine?"), Susan answers by herself
    // as soon as the judge has finished (instead of waiting for you to speak to her).
    [SerializeField] private bool susanAnswersJudge = true;
    private string _speakingText = "";

    private static readonly Regex NamesSusan = new Regex(@"\b(susan|ms\.?\s+susan|miss\s+susan)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MentionsDefense = new Regex(@"\b(defen[cs]e|defendant)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    // "the State", "State," (capital S, the noun), "prosecutor", "district attorney" - but not the verb in "please state".
    private static readonly Regex MentionsState = new Regex(@"(?i:\bthe\s+state\b|\bprosecut\w*|\bdistrict\s+attorney\b)|\bState\b",
        RegexOptions.Compiled);
    private static readonly Regex AsksForAnswer = new Regex(
        @"\?|\b(please\s+(proceed|state|present|respond|reply|begin|continue|provide|summari[sz]e)|you\s+(may|can)|your\s+turn|go\s+ahead|call\s+your|present\s+your|your\s+response|your\s+closing|closing\s+(statement|argument)|wish\s+to|state\s+for\s+the\s+record|provide\s+(?:the|a)\b|summar(?:y|ize|ise)|expected\s+to\s+say|intend\s+to\s+present|further\s+evidence|your\s+case)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Who spoke last: Susan, or you (a line to the judge counts as you)? Used for judge remarks that name nobody
    // ("Counsel, please state for the record..."): right after Susan spoke they are meant for Susan.
    private bool _lastPartyWasSusan;

    // A question or invitation that does not name the State: for the defense if Susan spoke last. If the remark mentions
    // the State anywhere ("The State may continue"), it is treated as aimed at the prosecutor.
    public static bool JudgeAsksUnaddressed(string judgeText)
    {
        if (string.IsNullOrEmpty(judgeText) || MentionsState.IsMatch(judgeText)) return false;
        foreach (string raw in Regex.Split(judgeText, @"(?<=[.?!])\s+"))
        {
            string s = raw.Trim();
            if (s.Length == 0 || !AsksForAnswer.IsMatch(s) || Reports.IsMatch(s) || MentionsState.IsMatch(s)) continue;
            return true;
        }
        return false;
    }
    // Sentences that report something (the defense rested, a verdict) are not questions for Susan.
    private static readonly Regex Reports = new Regex(@"\b(rested|rests|verdict|finds?|guilty|acquit\w*|convict\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Is the judge's remark a question or invitation for SUSAN (not for the prosecutor)? Each sentence is judged on its own:
    // it must invite or ask something AND name Susan or the defense. If the State is named BEFORE the defense in the same
    // sentence ("State, please respond to the defense's objection"), it is aimed at the prosecutor.
    public static bool JudgeAsksSusan(string judgeText)
    {
        if (string.IsNullOrEmpty(judgeText)) return false;
        foreach (string raw in Regex.Split(judgeText, @"(?<=[.?!])\s+"))
        {
            string s = raw.Trim();
            if (s.Length == 0 || !AsksForAnswer.IsMatch(s) || Reports.IsMatch(s)) continue;
            Match who = NamesSusan.Match(s);
            if (!who.Success) who = MentionsDefense.Match(s);
            if (!who.Success) continue;
            Match state = MentionsState.Match(s);
            if (state.Success && state.Index < who.Index) continue;
            return true;
        }
        return false;
    }

    // Waits until nobody is talking, then makes Susan answer the judge out loud.
    public void PromptSusanToAnswer(string judgeText) => StartCoroutine(SusanAnswersSoon(judgeText));

    private IEnumerator SusanAnswersSoon(string judgeText)
    {
        yield return new WaitForSeconds(0.9f);
        float waited = 0f;
        while ((_judgeSpeaking || SusanTalking() || Time.time - _lastPlayerActivity < 1.2f) && waited < 6f)
        {
            waited += Time.deltaTime;
            yield return null;
        }
        // If you are speaking, you will speak to her yourself.
        if (_judgeSpeaking || SusanTalking() || Time.time - _lastPlayerActivity < 1.2f) yield break;

        if (_room == null) _room = FindFirstObjectByType<ConvaiRoomManager>();
        if (_room == null || _prosecutor == null) yield break;

        // The judge asked her something, so lift any quiet period set when you last spoke to the judge.
        _susanSuppressUntil = -999f;
        MuteSusan(false);

        string prompt = "[In the courtroom] Judge Samantha has just spoken to you, the defense attorney: \"" + judgeText +
                        "\" Answer the judge now, out loud, as the defense attorney, in one to four short sentences.";
        if (_room.UpdateDynamicContext(prompt, "append", "true"))
        {
            _awaitingSusan = true;          // the judge must not talk over her answer
            _susanStarted = false;
            _awaitingSince = Time.time;
            Debug.Log("[JudgeDirector] The judge asked Susan something, so Susan answers: " + judgeText);
        }
        else Debug.LogWarning("[JudgeDirector] Could not make Susan answer (the connection is not ready).");
    }

    // For the captions and the conversation log (CourtTranscript).
    public event Action<string, float> JudgeSpoke;   // raised as the judge's voice starts: what she says, and how long it lasts (seconds)
    public bool SusanIsSuppressed => Suppressing;    // true while Susan is being kept quiet (her answer is dropped)

    // The case being tried (set by CaseSelector). It is added in front of every question sent to the judge.
    private string _caseFile = "";
    public void SetCaseFile(string caseFile)
    {
        _caseFile = (caseFile ?? "").Trim();
        _warnings = 0;                       // a new trial: no warnings yet
        _heldInContempt = false;
        Debug.Log("[JudgeDirector] Case file set for the judge (" + _caseFile.Length + " characters).");
    }

    private void Awake()
    {
        _self = GetComponent<ConvaiCharacter>();
        _audio = GetComponent<AudioSource>();
        foreach (var c in FindObjectsByType<ConvaiCharacter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c != _self) { _prosecutor = c; break; }
        if (_prosecutor != null)
        {
            _susanAudio = _prosecutor.GetComponent<AudioSource>();
            _prosecutor.OnSpeechStarted += OnSusanSpeechStarted;
        }

        // The judge's voice does not come from Convai's lip sync, so her mouth follows her voice instead.
        var mouth = GetComponent<SimpleMouth>();
        if (mouth == null) mouth = gameObject.AddComponent<SimpleMouth>();
        mouth.LevelSource = () => { AnalyseVoice(); return _voiceLevel; };
        mouth.BrightnessSource = () => { AnalyseVoice(); return _voiceBrightness; };

        if (_audio != null)
        {
            _audio.playOnAwake = false;
            _audio.loop = false;
            _audio.volume = voiceVolume;
            _audio.spatialBlend = spatialBlend;
            _audio.minDistance = 10f;
            _audio.maxDistance = 80f;
        }
    }

    // Is Susan's voice actually coming out of her speaker right now? Convai's "is speaking" flag proved unreliable
    // (it can be false while she is still talking), so the real sound is measured as well.
    private bool SusanTalking()
    {
        bool flag = _prosecutor != null && _prosecutor.IsSpeaking;
        if (_susanAudio != null && _susanAudio.isPlaying)
        {
            _susanAudio.GetOutputData(_samples, 0);
            float sum = 0f;
            for (int i = 0; i < _samples.Length; i++) sum += _samples[i] * _samples[i];
            if (Mathf.Sqrt(sum / _samples.Length) > 0.003f) _susanLastAudible = Time.time;
        }
        if (flag) _susanLastAudible = Time.time;
        return Time.time - _susanLastAudible < 0.8f;
    }

    // Reads the judge's own voice data at the exact spot that is playing right now, so the mouth follows what she says.
    private void AnalyseVoice()
    {
        if (_analysedFrame == Time.frameCount) return;
        _analysedFrame = Time.frameCount;
        _voiceLevel = 0f;
        if (_audio == null || _audio.clip == null || !_audio.isPlaying) return;

        var clip = _audio.clip;
        if (clip.samples < _window.Length) return;
        int start = Mathf.Clamp(_audio.timeSamples - _window.Length / 2, 0, clip.samples - _window.Length);
        if (!clip.GetData(_window, start)) return;

        float sum = 0f;
        int crossings = 0;
        float previous = _window[0];
        for (int i = 0; i < _window.Length; i += clip.channels)
        {
            float v = _window[i];
            sum += v * v;
            if ((v >= 0f) != (previous >= 0f)) crossings++;
            previous = v;
        }
        int count = Mathf.Max(1, _window.Length / clip.channels);
        _voiceLevel = Mathf.Sqrt(sum / count);
        // Many zero crossings = hissy, bright sounds; few = deep rounded vowels.
        _voiceBrightness = Mathf.Clamp01((crossings / (float)count - 0.04f) / 0.2f);
    }

    private void Start() => StartCoroutine(SubscribeWhenReady());

    private IEnumerator SubscribeWhenReady()
    {
        for (int i = 0; i < 300 && !_subscribed; i++)
        {
            var manager = ConvaiManager.ActiveManager;
            if (manager != null && manager.TryGetEventHub(out var hub) && hub != null)
            {
                _hub = hub;
                _playerToken = hub.Subscribe<PlayerTranscriptReceived>(OnPlayerTranscript);
                _characterToken = hub.Subscribe<CharacterTranscriptReceived>(OnCharacterTranscript);
                _subscribed = true;
                Debug.Log("[JudgeDirector] " + name + ": listening to the trial" +
                          (_prosecutor != null ? " (defense attorney: " + _prosecutor.name + ")." : "."));
                yield break;
            }
            yield return new WaitForSeconds(0.2f);
        }
        Debug.LogWarning("[JudgeDirector] Could not reach Convai's event hub, the judge will not hear anything.");
    }

    private void OnDestroy()
    {
        if (_subscribed && _hub != null)
        {
            _hub.Unsubscribe(_playerToken);
            _hub.Unsubscribe(_characterToken);
        }
        if (_prosecutor != null) _prosecutor.OnSpeechStarted -= OnSusanSpeechStarted;
        MuteSusan(false);
    }

    // ---- Routing: keeping Susan quiet when you speak to the judge -------------------------------------------------

    private void MuteSusan(bool muted)
    {
        if (_susanAudio == null || _susanMutedByUs == muted) return;
        _susanAudio.mute = muted;
        _susanMutedByUs = muted;
    }

    private void InterruptSusan()
    {
        if (Time.time < _nextInterrupt) return;
        _nextInterrupt = Time.time + 0.4f;
        if (_room == null) _room = FindFirstObjectByType<ConvaiRoomManager>();
        if (_room != null) _room.InterruptBot();       // tells Convai to stop Susan's answer
    }

    private void OnSusanSpeechStarted()
    {
        if (!Suppressing) return;
        _susanSuppressUntil = Mathf.Max(_susanSuppressUntil, Time.time + 1.5f);
        InterruptSusan();
    }

    private void SendToJudgeDirectly(string text)
    {
        _lines.Add(playerRoleName + " (speaking directly to you, the judge): " + text);
        _mustAnswer = true;
        _awaitingSusan = false;
        _firstLineTime = Time.time;

        // Susan must not answer this: mute her, stop her answer, and let her know what happened.
        _susanSuppressUntil = Time.time + suppressSeconds;
        _susanBuffer = "";
        MuteSusan(true);
        if (_prosecutor != null)
        {
            try
            {
                _prosecutor.SendDynamicInfo("[In the courtroom] The prosecutor just spoke to the judge, not to you: \"" + text +
                                            "\". Do not answer it. Judge Samantha will respond.");
            }
            catch (Exception ex) { Debug.LogWarning("[JudgeDirector] Could not inform Susan: " + ex.Message); }
        }
        _nextInterrupt = 0f;
        InterruptSusan();
        TrySend();
    }

    private void OnPlayerTranscript(PlayerTranscriptReceived e)
    {
        string raw = (e.Text ?? "").Trim();
        if (raw.Length > 0) _lastPlayerActivity = Time.time;     // you are talking (even if not finished yet)
        if (!e.IsFinal) return;
        string text = raw;
        if (text.Length == 0) return;
        if (text == _lastPlayerText && Time.time - _lastPlayerTime < 5f) return;   // the same line is reported more than once
        _lastPlayerText = text;
        _lastPlayerTime = Time.time;
        _lastPartyWasSusan = false;       // you have spoken (to Susan or to the judge)

        // Who is this line for? Fixed rules, see CourtRouter.
        var route = CourtRouter.Classify(text, Time.time < _judgeFloorUntil, out string why);
        Debug.Log("[JudgeDirector] You said: \"" + text + "\" -> " +
                  (route == CourtRouter.Addressee.Judge ? "to the JUDGE" : "to SUSAN") + " (" + why + ")");
        if (route == CourtRouter.Addressee.Judge)
        {
            SendToJudgeDirectly(text);
            return;
        }

        AddLine(playerRoleName + ": " + text);
        _awaitingSusan = true;            // Susan is about to answer, the judge must not talk over her
        _susanStarted = false;
        _awaitingSince = Time.time;
    }

    private void OnCharacterTranscript(CharacterTranscriptReceived e)
    {
        if (!e.IsFinal) return;
        string text = (e.Text ?? "").Trim();
        if (text.Length == 0) return;
        if (Suppressing)
        {
            // Susan is answering something that was meant for the judge: stop her and do not pass it on.
            _susanSuppressUntil = Mathf.Max(_susanSuppressUntil, Time.time + 2f);
            InterruptSusan();
            return;
        }
        _susanBuffer = (_susanBuffer.Length == 0 ? "" : _susanBuffer + " ") + text;
        _lastPartyWasSusan = true;        // Susan spoke last
        _lastSusanFragment = Time.time;
        if (_firstLineTime < 0f) _firstLineTime = Time.time;
    }

    private void AddLine(string line)
    {
        if (logTranscript) Debug.Log("[JudgeDirector] heard: " + line);
        _lines.Add(line);
        if (_firstLineTime < 0f) _firstLineTime = Time.time;
    }

    private void Update()
    {
        bool susanTalking = SusanTalking();
        if (susanTalking) _susanStarted = true;
        if (susanTalking != _susanWasTalking && logTranscript)
            Debug.Log("[JudgeDirector] Susan " + (susanTalking ? "starts" : "stops") + " talking (measured from her speaker).");
        if (_susanWasTalking && !susanTalking) _lastSusanSpeakEnd = Time.time;
        _susanWasTalking = susanTalking;

        // Keep Susan quiet while you are speaking to the judge; give her voice back afterwards.
        if (Suppressing)
        {
            if (_prosecutor != null && _prosecutor.IsSpeaking)
            {
                _susanSuppressUntil = Mathf.Max(_susanSuppressUntil, Time.time + 1.5f);
                InterruptSusan();
            }
        }
        else if (_susanMutedByUs) MuteSusan(false);

        // Has Susan finished answering the last thing you said?
        if (_awaitingSusan)
        {
            bool answered = _susanStarted && !susanTalking && Time.time - _lastSusanSpeakEnd > 1.5f;   // longer than a pause between her sentences
            if (answered || Time.time - _awaitingSince > 12f) _awaitingSusan = false;
        }

        // Spoken to the judge: send it at once, do not wait for Susan.
        if (_mustAnswer && _lines.Count > 0)
            TrySend();
        // Susan's answer is complete when her text stopped arriving and she is not speaking any more.
        else if (_susanBuffer.Length > 0 && !susanTalking && Time.time - _lastSusanFragment > quietSeconds)
        {
            AddLine(susanRoleName + ": " + _susanBuffer);
            _susanBuffer = "";
            TrySend();
        }
        else if (_lines.Count > 0 && _susanBuffer.Length == 0 && !_awaitingSusan && !susanTalking &&
                 Time.time - _lastPlayerActivity > quietSeconds)
            TrySend();                                           // retry anything that had to wait
        else if (_lines.Count > 0 && _susanBuffer.Length == 0 && _firstLineTime > 0f &&
                 Time.time - _firstLineTime > maxWaitForSusan)
            TrySend();                                           // Susan never answered

        TakeTurns(susanTalking);
    }

    // Only one of the two speaks at a time. The judge's remark waits until you and Susan are both quiet, and while the
    // judge speaks your microphone is muted, so Susan is not triggered to answer over her.
    private void TakeTurns(bool susanTalking)
    {
        if (_judgeSpeaking)
        {
            if (_judgePaused)
            {
                // Susan got in first: the judge stays quiet and carries on once Susan has finished.
                if (!susanTalking && Time.time - _lastSusanSpeakEnd > 0.6f)
                {
                    _audio.UnPause();
                    _judgePaused = false;
                    Debug.Log("[JudgeDirector] The judge carries on.");
                }
                return;
            }
            if (susanTalking && _audio != null && _audio.isPlaying)
            {
                _audio.Pause();
                _judgePaused = true;
                Debug.Log("[JudgeDirector] Susan is talking, the judge pauses until she has finished.");
                return;
            }
            if (_audio == null || (!_audio.isPlaying && Time.time - _judgeStart > 0.3f))
            {
                _judgeSpeaking = false;
                _judgeFloorUntil = Time.time + judgeFloorSeconds;   // your next line without a name is your answer to her
                StartCoroutine(UnmuteMicSoon());
                if (susanAnswersJudge && (JudgeAsksSusan(_speakingText) || (_lastPartyWasSusan && JudgeAsksUnaddressed(_speakingText))))
                    PromptSusanToAnswer(_speakingText);
            }
            return;
        }

        if (_pendingClip == null) return;

        if (Time.time - _pendingSince > maxHoldSeconds)
        {
            Debug.Log("[JudgeDirector] The judge's remark was no longer relevant and was dropped.");
            _pendingClip = null;
            return;
        }

        bool floorFree = !susanTalking && !_awaitingSusan &&
                         Time.time - _lastSusanSpeakEnd > 0.6f &&
                         Time.time - _lastPlayerActivity > 1.5f;
        if (!floorFree) return;

        Debug.Log("[JudgeDirector] The judge speaks: " + _pendingText);
        if (_prosecutor != null)
        {
            try { _prosecutor.SendDynamicInfo("[In the courtroom] Judge Samantha says: \"" + _pendingText + "\""); }
            catch (Exception ex) { Debug.LogWarning("[JudgeDirector] Could not inform Susan: " + ex.Message); }
        }
        SetMic(true);
        _audio.Stop();
        _audio.clip = _pendingClip;
        _audio.Play();
        JudgeSpoke?.Invoke(_pendingText, _pendingClip != null ? _pendingClip.length : 0f);
        _pendingClip = null;
        _speakingText = _pendingText;
        _judgeSpeaking = true;
        _judgePaused = false;
        _judgeStart = Time.time;
    }

    private IEnumerator UnmuteMicSoon()
    {
        yield return new WaitForSeconds(0.4f);
        if (!_judgeSpeaking && _pendingClip == null) SetMic(false);
    }

    private void SetMic(bool muted)
    {
        if (muted == _micMutedByUs) return;
        var room = FindFirstObjectByType<ConvaiRoomManager>();
        if (room == null) return;
        room.SetMicMuted(muted);
        _micMutedByUs = muted;
        Debug.Log("[JudgeDirector] Your microphone is " + (muted ? "muted while the judge speaks." : "back on."));
    }

    private void TrySend()
    {
        if (_heldInContempt) { _lines.Clear(); return; }      // the trial is over
        if (_inFlight || _lines.Count == 0 || _pendingClip != null || _judgeSpeaking) return;
        string transcript = string.Join("\n", _lines);
        _lines.Clear();
        _firstLineTime = -999f;
        bool mustAnswer = _mustAnswer;
        _mustAnswer = false;
        StartCoroutine(AskJudge(transcript, mustAnswer));
    }

    [Serializable]
    private class JudgeReply
    {
        public string text;
        public string audio;
        public string sessionID;
        public int sample_rate;
    }

    private IEnumerator AskJudge(string transcript, bool mustAnswer)
    {
        _inFlight = true;
        var settings = ConvaiSettings.Instance;
        string apiKey = settings != null ? settings.ApiKey : "";
        string characterId = _self != null ? _self.CharacterId : "";
        if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(characterId))
        {
            Debug.LogWarning("[JudgeDirector] Missing API key or judge character id.");
            _inFlight = false;
            yield break;
        }

        var form = new WWWForm();
        string caseBlock = _caseFile.Length > 0 ? "[CASE FILE FOR THE CASE BEFORE YOU]\n" + _caseFile + "\n\n" : "";
        form.AddField("userText", caseBlock + "[" + (mustAnswer ? addressedInstructionsV5 : courtroomInstructionsV5) + " " + DecorumRule() + "]\n" + transcript);
        form.AddField("charID", characterId);
        form.AddField("sessionID", _sessionId);
        form.AddField("voiceResponse", "True");

        using (var request = UnityWebRequest.Post(Url, form))
        {
            request.SetRequestHeader("CONVAI-API-KEY", apiKey);
            request.timeout = 60;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("[JudgeDirector] The judge could not be reached: " + request.error);
                _inFlight = false;
                yield break;
            }

            JudgeReply reply = null;
            try { reply = JsonUtility.FromJson<JudgeReply>(request.downloadHandler.text); }
            catch (Exception ex) { Debug.LogWarning("[JudgeDirector] Unreadable reply: " + ex.Message); }

            if (reply != null)
            {
                if (!string.IsNullOrEmpty(reply.sessionID)) _sessionId = reply.sessionID;
                string said = (reply.text ?? "").Trim();
                bool silent = said.Length == 0 || said.ToUpperInvariant().TrimStart('(', '[', '*', ' ').StartsWith("SILENT");
                if (silent)
                {
                    if (logTranscript) Debug.Log("[JudgeDirector] The judge stays silent.");
                }
                else
                {
                    UpdateDecorum(said);
                    AudioClip clip = null;
                    if (!string.IsNullOrEmpty(reply.audio))
                    {
                        try { clip = WavToClip(Convert.FromBase64String(reply.audio)); }
                        catch (Exception ex) { Debug.LogWarning("[JudgeDirector] Could not read the judge's voice: " + ex.Message); }
                    }
                    if (clip != null && _audio != null)
                    {
                        _pendingClip = clip;                 // played by TakeTurns as soon as nobody else is talking
                        _pendingText = said;
                        _pendingSince = Time.time;
                        Debug.Log("[JudgeDirector] The judge has something to say and waits for her turn: " + said);
                    }
                    else Debug.LogWarning("[JudgeDirector] The judge answered but there was no voice to play.");
                }
            }
        }

        _inFlight = false;
        if (_lines.Count > 0) TrySend();
    }

    // 16-bit PCM WAV bytes -> AudioClip
    private static AudioClip WavToClip(byte[] w)
    {
        int pos = 12, channels = 1, rate = 24000, bits = 16, dataStart = -1, dataLen = 0;
        while (pos + 8 <= w.Length)
        {
            string id = Encoding.ASCII.GetString(w, pos, 4);
            int size = BitConverter.ToInt32(w, pos + 4);
            int body = pos + 8;
            if (id == "fmt ")
            {
                channels = BitConverter.ToInt16(w, body + 2);
                rate = BitConverter.ToInt32(w, body + 4);
                bits = BitConverter.ToInt16(w, body + 14);
            }
            else if (id == "data")
            {
                dataStart = body;
                dataLen = (size <= 0 || body + size > w.Length) ? w.Length - body : size;
                break;
            }
            pos = body + size + (size & 1);
        }
        if (dataStart < 0 || bits != 16 || channels < 1) return null;

        int samples = dataLen / 2;
        var data = new float[samples];
        for (int i = 0; i < samples; i++)
            data[i] = BitConverter.ToInt16(w, dataStart + i * 2) / 32768f;

        var clip = AudioClip.Create("JudgeVoice", samples / channels, channels, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

#if UNITY_EDITOR
    [MenuItem("Tools/Susan/Add Judge Director To Selected")]
    private static void AddToSelected()
    {
        var go = Selection.activeGameObject;
        if (go == null || go.GetComponent<ConvaiCharacter>() == null)
        {
            EditorUtility.DisplayDialog("Judge Director", "Select the judge (Samantha) in the Hierarchy first. Nothing was added.", "OK");
            return;
        }
        if (go.GetComponent<JudgeDirector>() == null) Undo.AddComponent<JudgeDirector>(go);
        Debug.Log("[JudgeDirector] Added to " + go.name + ".");
    }
#endif
}
