using System.Collections.Generic;
using Convai.Modules.LipSync;
using Convai.Runtime.Components;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Mouth movement for a character that is not driven by Convai's own lip sync (put it on the same object as the Convai Character).
// While the character is speaking it opens and closes the mouth following the loudness of the voice. It stays out of the
// way whenever Convai's own lip sync is moving the face, so you keep the real lip sync wherever it works.
[DefaultExecutionOrder(1000)]
public class SimpleMouth : MonoBehaviour
{
    [SerializeField] [Range(0f, 100f)] private float maxOpen = 55f;   // strongest mouth opening (55 = normal)
    [SerializeField] private float speed = 14f;                       // how quickly the mouth opens and closes

    private struct Target
    {
        public SkinnedMeshRenderer Renderer;
        public int Index;
    }

    // The lips only really part when several of these shapes work together (checked by rendering the model).
    private static readonly string[] ShapeNames =
    {
        "V_Lip_Open", "Mouth_Drop_Lower", "Jaw_Open", "V_Open", "Mouth_Up_Upper_L", "Mouth_Up_Upper_R", "V_Wide", "V_Tight_O"
    };

    private readonly Dictionary<string, List<Target>> _shapes = new Dictionary<string, List<Target>>();
    private ConvaiCharacter _character;
    private ConvaiLipSyncComponent _lipSync;
    private AudioSource _audio;
    private float _current;
    private float _seed;
    private bool _wasSpeaking;
    private bool _wrote;
    private readonly float[] _samples = new float[256];

    // Optional: another script (the Judge Director) can supply the voice loudness (0..1+) and brightness (0 = round
    // "oo" sounds, 1 = sharp "ee/s" sounds) straight from the audio data, which is more reliable than listening.
    public System.Func<float> LevelSource;
    public System.Func<float> BrightnessSource;

    private void Awake()
    {
        _character = GetComponent<ConvaiCharacter>();
        _lipSync = GetComponent<ConvaiLipSyncComponent>();
        _audio = GetComponent<AudioSource>();

        // Every part of the face (skin, brows, eyelids, hair...) that has one of these shapes follows the same values,
        // exactly like Convai's own lip sync does.
        foreach (var n in ShapeNames) _shapes[n] = new List<Target>();
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.sharedMesh == null) continue;
            foreach (var n in ShapeNames)
            {
                int i = r.sharedMesh.GetBlendShapeIndex(n);
                if (i >= 0) _shapes[n].Add(new Target { Renderer = r, Index = i });
            }
        }

        _seed = Random.value * 100f;
        Debug.Log("[SimpleMouth] " + name + ": ready, lip shapes on " + _shapes["V_Lip_Open"].Count +
                  " mesh(es), jaw on " + _shapes["Jaw_Open"].Count + ".");
    }

    private void LateUpdate()
    {
        if (_character == null) return;

        bool sdkDriving = _lipSync != null && _lipSync.IsTalking;
        // Also counts as speaking when a voice is simply playing from this character's speaker (the judge's voice
        // comes from the Judge Director, not from the live Convai conversation).
        bool audioPlaying = _audio != null && _audio.isPlaying;
        bool speaking = (_character.IsSpeaking || audioPlaying) && !sdkDriving;

        if (speaking != _wasSpeaking)
        {
            _wasSpeaking = speaking;
            if (speaking) Debug.Log("[SimpleMouth] " + name + ": speaking, loudness " + Loudness().ToString("F3") + ".");
        }

        float target = 0f;
        if (speaking)
        {
            float level = Loudness();
            float beat = Mathf.PerlinNoise(_seed, Time.time * 7f);
            // With a level source the mouth closes in the pauses; without one it keeps a gentle rhythm when it hears nothing.
            target = (level > 0.004f || LevelSource != null) ? Mathf.Clamp01(level * 10f) : beat;
        }

        _current = Mathf.Lerp(_current, target, 1f - Mathf.Exp(-speed * Time.deltaTime));

        if (sdkDriving) return;

        if (speaking || _current > 0.02f)
        {
            float shape = BrightnessSource != null ? BrightnessSource() : Mathf.PerlinNoise(_seed + 50f, Time.time * 3f);
            float o = _current * (maxOpen / 55f);
            Set("V_Lip_Open", o * 100f);
            Set("Mouth_Drop_Lower", o * 90f);
            Set("Jaw_Open", o * 70f);
            Set("V_Open", o * 60f);
            Set("Mouth_Up_Upper_L", o * 50f);
            Set("Mouth_Up_Upper_R", o * 50f);
            Set("V_Wide", o * shape * 35f);              // bright "ee" / "s" sounds pull the mouth wide
            Set("V_Tight_O", o * (1f - shape) * 25f);    // deep "oo" sounds round the lips
            _wrote = true;
        }
        else if (_wrote)
        {
            foreach (var n in ShapeNames) Set(n, 0f);
            _wrote = false;
        }
    }

    private float Loudness()
    {
        if (LevelSource != null) return LevelSource();
        if (_audio == null || !_audio.isPlaying) return 0f;
        _audio.GetOutputData(_samples, 0);
        float sum = 0f;
        for (int i = 0; i < _samples.Length; i++) sum += _samples[i] * _samples[i];
        return Mathf.Sqrt(sum / _samples.Length);
    }

    private void Set(string shapeName, float value)
    {
        value = Mathf.Clamp(value, 0f, 100f);
        foreach (var t in _shapes[shapeName])
            if (t.Renderer != null) t.Renderer.SetBlendShapeWeight(t.Index, value);
    }

#if UNITY_EDITOR
    [MenuItem("Tools/Susan/Add Simple Mouth To Selected")]
    private static void AddToSelected()
    {
        int added = 0;
        foreach (var go in Selection.gameObjects)
        {
            if (go.GetComponent<ConvaiCharacter>() == null) continue;
            if (go.GetComponent<SimpleMouth>() == null)
            {
                Undo.AddComponent<SimpleMouth>(go);
                added++;
            }
        }
        if (added == 0)
            EditorUtility.DisplayDialog("Simple Mouth",
                "Select one or both characters (Susan, Samantha) in the Hierarchy first. Nothing was added.", "OK");
        else
            Debug.Log("[SimpleMouth] Added to " + added + " character(s).");
    }
#endif
}
