using UnityEngine;
using UnityEngine.InputSystem;
using Convai.Runtime.Components;

public class ConvaiInput : MonoBehaviour
{
    public Key talkKey = Key.O;
    private ConvaiCharacter convaiCharacter;

    void Start()
    {
        convaiCharacter = GetComponent<ConvaiCharacter>();
    }

    void Update()
    {
        if (Keyboard.current[talkKey].wasPressedThisFrame)
        {
            Debug.Log("Started listening...");
            // We'll add the correct method once we find it
        }

        if (Keyboard.current[talkKey].wasReleasedThisFrame)
        {
            Debug.Log("Stopped listening...");
        }
    }
}