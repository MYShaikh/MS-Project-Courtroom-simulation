using Unity.XR.CoreUtils;
using UnityEngine;

// Added automatically by CaseSelector. During a trial you must stay at the State's table: if you walk right up to the judge's
// bench, the defendant or Susan (the defense attorney), you are put back at your table at once, facing the judge, and Judge
// Samantha reacts to the disorderly conduct. It counts like any other misconduct: first warning, final warning, then contempt
// of court (the trial ends and you lose). See JudgeDirector.ReportDisorderlyConduct.
public class CourtroomConductGuard : MonoBehaviour
{
    [SerializeField] private float judgeDistance = 2.0f;       // metres from the judge (she sits behind the raised bench)
    [SerializeField] private float personDistance = 1.0f;      // metres from the defendant or Susan
    [SerializeField] private float rearmSeconds = 3f;          // after being sent back, a short pause before it can happen again

    private CourtTranscript _transcript;
    private JudgeDirector _judge;
    private Transform _susan, _defendant;
    private bool _wasInTrial;
    private int _trialNumber = -1;
    private Vector3 _desk;                                     // where your head was when the trial started
    private float _deskYaw;                                    // facing the judge
    private float _armedAt;
    private XROrigin _origin;

    private XROrigin Origin => _origin != null ? _origin : (_origin = FindFirstObjectByType<XROrigin>());

    private void Start()
    {
        _transcript = FindFirstObjectByType<CourtTranscript>();
        _judge = FindFirstObjectByType<JudgeDirector>();
        var s = GameObject.Find("Susan");
        if (s != null) _susan = s.transform;
        var d = GameObject.Find("Defendant");                  // no defendant model yet; used if one is added with this name
        if (d != null) _defendant = d.transform;
    }

    private void Update()
    {
        bool inTrial = _transcript != null && _transcript.TrialInProgress;
        Transform head = Head();
        if (head == null) return;

        int trialNumber = _transcript != null ? _transcript.TrialNumber : 0;
        if (inTrial && (!_wasInTrial || trialNumber != _trialNumber))
        {
            _trialNumber = trialNumber;
            // The trial starts: this is your place at the State's table.
            _desk = head.position;
            Vector3 toJudge = _judge != null ? _judge.transform.position - _desk : head.forward;
            toJudge.y = 0f;
            _deskYaw = toJudge.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toJudge).eulerAngles.y : head.eulerAngles.y;
            _armedAt = Time.time + 1f;
            Debug.Log("[Conduct] Your place at the State's table is " + _desk.ToString("0.00") + ".");
        }
        _wasInTrial = inTrial;
        if (!inTrial || Time.time < _armedAt) return;

        string approached = null;
        if (_judge != null && Flat(head.position, _judge.transform.position) < judgeDistance) approached = "the judge's bench";
        else if (_defendant != null && Flat(head.position, _defendant.position) < personDistance) approached = "the defendant";
        else if (_susan != null && Flat(head.position, _susan.position) < personDistance) approached = "defense counsel, Susan";
        if (approached == null) return;

        SendBackToDesk(head);
        _armedAt = Time.time + rearmSeconds;
        if (_judge != null) _judge.ReportDisorderlyConduct(approached);
    }

    private void SendBackToDesk(Transform head)
    {
        var origin = Origin;
        Vector3 target = new Vector3(_desk.x, head.position.y, _desk.z);
        if (origin != null && origin.Camera != null)
        {
            origin.RotateAroundCameraUsingOriginUp(Mathf.DeltaAngle(origin.Camera.transform.eulerAngles.y, _deskYaw));
            origin.MoveCameraToWorldLocation(target);
        }
        else head.root.position += target - head.position;
        Debug.Log("[Conduct] Too close - you were sent back to the State's table.");
    }

    private Transform Head()
    {
        var origin = Origin;
        if (origin != null && origin.Camera != null) return origin.Camera.transform;
        return Camera.main != null ? Camera.main.transform : null;
    }

    private static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }
}
