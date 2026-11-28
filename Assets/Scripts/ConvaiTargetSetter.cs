using System.Collections;
using Convai.Domain.DomainEvents.Session;
using Convai.Runtime.Adapters.Networking;
using Convai.Runtime.Components;
using UnityEngine;
using UnityEngine.InputSystem;

// Add this to any object in the scene (for example [Convai Manager]).
//
// Convai's room works with ONE character at a time. If two characters are registered in the room, the SDK cannot tell
// which character a speaking voice belongs to, so the voice and text still work but the lip sync data is dropped.
// So this script gives the room exactly one character: the starting character. The other character stays in the scene
// (visible, but silent) until you switch to it.
//   - Starting Character: who the player talks to when the game starts
//   - Second Character:   press 2 to switch to this one (the room disconnects and reconnects, a few seconds)
//                         press 1 to switch back to the starting character
[DefaultExecutionOrder(-1000)]
public class ConvaiTargetSetter : MonoBehaviour
{
    [SerializeField] private ConvaiCharacter startingCharacter;
    [SerializeField] private ConvaiCharacter secondCharacter;
    // Off: you talk to Susan the whole time and the judge joins in by herself (Judge Director).
    // Tick it in the Inspector if you ever want the old 1 / 2 key switching back.
    [SerializeField] private bool allowKeySwitching = false;

    private ConvaiCharacter _current;
    private bool _owned;
    private bool _switching;

    private void Awake()
    {
        _current = startingCharacter;
        _owned = Own(startingCharacter);

        // The character you talk to keeps looking at you (eyes, head and, when you walk around, her body).
        if (startingCharacter != null && startingCharacter.GetComponent<LookAtPlayer>() == null)
            startingCharacter.gameObject.AddComponent<LookAtPlayer>();
    }

    private void Start()
    {
        if (!_owned) _owned = Own(startingCharacter);
        StartCoroutine(VoiceWatchdog());
    }

    // ---- Voice watchdog --------------------------------------------------------------------------------------------
    // Convai's kit sometimes misses the character's voice track when it connects (a timing race inside the SDK, roughly
    // one start in two): everything else works, the character even "speaks", but you hear nothing. A good connection
    // always logs "Audio track subscription started" within a second or two. If that does not appear, reconnect.
    private bool _voiceTrackSeen;
    private int _voiceRetries;
    [SerializeField] private int maxVoiceRetries = 4;

    private void OnEnable() => Application.logMessageReceivedThreaded += OnLogMessage;   // Convai logs from background threads too
    private void OnDisable() => Application.logMessageReceivedThreaded -= OnLogMessage;

    private void OnLogMessage(string message, string stackTrace, LogType type)
    {
        if (message.Contains("Audio track subscription started") || message.Contains("AudioStream created successfully"))
            _voiceTrackSeen = true;
    }

    private IEnumerator VoiceWatchdog()
    {
        var room = FindFirstObjectByType<ConvaiRoomManager>();
        if (room == null) yield break;

        while (_voiceRetries <= maxVoiceRetries)
        {
            // Wait for the connection (up to 30 s).
            float waited = 0f;
            while (room.CurrentState != SessionState.Connected && waited < 30f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (room.CurrentState != SessionState.Connected) yield break;

            // Give the voice track a few seconds to show up.
            for (float t = 0f; t < 6f && !_voiceTrackSeen; t += Time.unscaledDeltaTime) yield return null;
            if (_voiceTrackSeen)
            {
                Debug.Log("[ConvaiTargetSetter] Voice track OK" + (_voiceRetries > 0 ? " after " + _voiceRetries + " reconnect(s)." : "."));
                yield break;
            }
            if (_switching) yield break;

            _voiceRetries++;
            if (_voiceRetries > maxVoiceRetries)
            {
                Debug.LogWarning("[ConvaiTargetSetter] No voice track even after " + maxVoiceRetries + " reconnects. Stop and press Play again.");
                yield break;
            }

            Debug.LogWarning("[ConvaiTargetSetter] Convai missed the voice track, reconnecting (attempt " + _voiceRetries + ").");
            _switching = true;
            room.DisconnectFromRoom();
            float w = 0f;
            while (room.CurrentState != SessionState.Disconnected && w < 10f)
            {
                w += Time.unscaledDeltaTime;
                yield return null;
            }
            yield return null;
            Own(_current);
            yield return null;
            _voiceTrackSeen = false;
            room.ConnectAsync();
            _switching = false;
        }
    }

    private void Update()
    {
        if (!allowKeySwitching) return;
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.digit1Key.wasPressedThisFrame) SwitchTo(startingCharacter);
        if (keyboard.digit2Key.wasPressedThisFrame) SwitchTo(secondCharacter);
    }

    private void SwitchTo(ConvaiCharacter target)
    {
        if (_switching || target == null || target == _current) return;
        StartCoroutine(SwitchRoutine(target));
    }

    private IEnumerator SwitchRoutine(ConvaiCharacter target)
    {
        _switching = true;
        var room = FindFirstObjectByType<ConvaiRoomManager>();
        if (room == null)
        {
            Debug.LogWarning("[ConvaiTargetSetter] No ConvaiRoomManager found, cannot switch.");
            _switching = false;
            yield break;
        }

        Debug.Log("[ConvaiTargetSetter] Switching to " + target.name + "...");
        if (room.CurrentState != SessionState.Disconnected)
        {
            room.DisconnectFromRoom();
            float waited = 0f;
            while (room.CurrentState != SessionState.Disconnected && waited < 10f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // The SDK keeps every character it has ever injected in its registry. With two in there it can no longer tell
        // which one is talking, so the new character never gets its "ready" signal and its lip sync data is dropped.
        // Switching the old character's Convai component off removes it from the registry; switching the new one on
        // puts it back. (The model stays visible, it just stops being part of the Convai conversation.)
        SetInConversation(_current, false);
        SetInConversation(target, true);
        yield return null;

        if (Own(target))
        {
            _current = target;
            yield return null;
            EnsureAudioRegistered(target);
            room.ConnectAsync();
            Debug.Log("[ConvaiTargetSetter] Reconnecting as " + target.name + ".");
        }
        _switching = false;
    }

    private static void SetInConversation(ConvaiCharacter character, bool inConversation)
    {
        if (character == null) return;
        if (character.enabled != inConversation) character.enabled = inConversation;

        // The voice output registers itself with the same registry, so give it a fresh start too.
        var audio = character.GetComponent<ConvaiAudioOutput>();
        if (audio != null && inConversation)
        {
            audio.enabled = false;
            audio.enabled = true;
        }
        Debug.Log("[ConvaiTargetSetter] " + character.name + (inConversation ? " joined" : " left") + " the Convai conversation.");
    }

    // Puts the character's speaker (its AudioSource) into Convai's registry, and says in the Console whether it is there.
    // Without it Convai logs "does not have an AudioSource assigned. Audio will NOT play!".
    private static void EnsureAudioRegistered(ConvaiCharacter character)
    {
        var manager = ConvaiManager.ActiveManager;
        var source = character.GetComponent<AudioSource>();
        if (manager == null || source == null || !manager.TryGetAgentRegistry(out var registry) || registry == null)
        {
            Debug.LogWarning("[ConvaiTargetSetter] Could not register the speaker for " + character.name +
                             " (manager " + (manager != null) + ", AudioSource " + (source != null) + ").");
            return;
        }

        registry.SetAudioSource(character.CharacterId, source);
        bool found = registry.TryGetAudioSource(character.CharacterId, out var check) && check != null;
        Debug.Log("[ConvaiTargetSetter] Speaker registered for " + character.name + " (id " + character.CharacterId + "): " + found);
    }

    // Makes this character the only one the room knows about, and the conversation target.
    private static bool Own(ConvaiCharacter character)
    {
        var manager = ConvaiManager.ActiveManager;
        if (manager == null || character == null) return false;
        manager.SetExplicitCharacters(new[] { character });
        manager.SetExplicitConversationTarget(character);
        Debug.Log("[ConvaiTargetSetter] Talking to " + character.name + ".");
        return true;
    }
}
