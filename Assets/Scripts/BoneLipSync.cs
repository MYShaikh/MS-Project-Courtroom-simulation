using UnityEngine;

public class BoneLipSync : MonoBehaviour
{
    [Header("Bones")]
    public Transform mandible;
    public Transform upperLips;

    [Header("Settings")]
    public float sensitivity = 150f;
    public float maxJawAngle = 20f;
    public float smoothSpeed = 10f;

    [Header("Debug - Watch These In Play Mode")]
    public float currentRMS;
    public float currentAngle;
    public bool audioSourceIsPlaying;

    private Quaternion mandibleRestRot;
    private Quaternion upperLipsRestRot;
    private AudioSource audioSource;
    private float[] spectrumData = new float[256];

    void Start()
    {
        audioSource = GetComponent<AudioSource>();

        // Wait a frame for animator to settle
        Invoke(nameof(CaptureRestPose), 0.5f);
    }

    void CaptureRestPose()
    {
        if (mandible != null) mandibleRestRot = mandible.localRotation;
        if (upperLips != null) upperLipsRestRot = upperLips.localRotation;
        Debug.Log("Rest pose captured!");
    }

    void LateUpdate()
    {
        // Use spectrum data instead of OnAudioFilterRead
        audioSource.GetSpectrumData(spectrumData, 0, FFTWindow.Rectangular);

        float sum = 0;
        foreach (var s in spectrumData) sum += s;
        currentRMS = sum / spectrumData.Length;
        audioSourceIsPlaying = audioSource.isPlaying;

        float targetAngle = Mathf.Clamp(currentRMS * sensitivity * 1000f, 
                                         0, maxJawAngle);
        currentAngle = Mathf.Lerp(currentAngle, targetAngle, 
                                   Time.deltaTime * smoothSpeed);

        if (mandible != null)
            mandible.localRotation = mandibleRestRot * 
                                     Quaternion.Euler(currentAngle, 0, 0);
    }
}