using UnityEngine;

public class ArmController : MonoBehaviour
{
    [Header("Upper arm joint (mouse drives this)")]
    [SerializeField] ConfigurableJoint upperArmJoint;
    [SerializeField] SyncPhysicsObject upperArmSync;

    [Header("Forearm joint (driven to complete two-bone IK)")]
    [SerializeField] ConfigurableJoint forearmJoint;
    [SerializeField] SyncPhysicsObject forearmSync;

    [Header("Hand Rigidbody (for grab detection position)")]
    [SerializeField] Rigidbody handRb;

    [Header("Shoulder pivot (world-space origin for the arm sphere)")]
    [SerializeField] Transform shoulderPivot;

    [Header("Body root (used to clamp arm to frontal hemisphere)")]
    [Tooltip("Assign the character's root/body transform. The hand target will never go behind this transform's forward direction.")]
    [SerializeField] Transform bodyRoot;

    [Header("Arm reach radius (meters from shoulder to hand target)")]
    [SerializeField] float armReach = 0.35f;

    [Header("Mouse sensitivity (degrees per pixel)")]
    [SerializeField] float mouseSensitivity = 0.2f;
    [SerializeField] float minPitchDeg = -60f;
    [SerializeField] float maxPitchDeg = 80f;
    [Tooltip("Max yaw deviation (degrees) from the arm's initial side offset. Prevents arm from swinging behind the back.")]
    [SerializeField] float maxYawOffsetDeg = 60f;

    [Header("Resting pose (no mouse button held)")]
    [Tooltip("How quickly the arm blends toward the straight-down resting position (degrees per second).")]
    [SerializeField] float restBlendSpeed = 180f;

    float _yawDeg;
    float _pitchDeg;
    float _initialYawOffset;
    float _initialPitchOffset;
    Vector3 _handTarget;
    Quaternion _upperArmStartLocalRot;
    Quaternion _forearmStartLocalRot;
    bool _initialized;
    bool _hasValidTarget;

    public Vector3   HandTarget      => _handTarget;
    public Rigidbody HandRigidbody   => handRb;
    public bool      HasValidTarget  => _hasValidTarget;

    public Transform UpperArmTransform => upperArmJoint != null ? upperArmJoint.transform : null;
    public Transform ForearmTransform  => forearmJoint  != null ? forearmJoint.transform  : null;

    public void Initialize(float yawOffsetDeg, float pitchOffsetDeg)
    {
        _initialYawOffset   = yawOffsetDeg;
        _initialPitchOffset = pitchOffsetDeg;
        _yawDeg             = yawOffsetDeg;
        _pitchDeg           = pitchOffsetDeg;

        if (upperArmJoint != null)
            _upperArmStartLocalRot = upperArmJoint.transform.localRotation;

        if (forearmJoint != null)
            _forearmStartLocalRot = forearmJoint.transform.localRotation;

        if (shoulderPivot != null)
            _handTarget = shoulderPivot.position + shoulderPivot.forward * armReach;

        _initialized = true;
    }

    public void AddMouseDelta(Vector2 pixelDelta)
    {
        _yawDeg   += pixelDelta.x * mouseSensitivity;
        _pitchDeg -= pixelDelta.y * mouseSensitivity;
        _pitchDeg  = Mathf.Clamp(_pitchDeg, minPitchDeg, maxPitchDeg);
        _yawDeg    = Mathf.Clamp(_yawDeg,
                                  _initialYawOffset - maxYawOffsetDeg,
                                  _initialYawOffset + maxYawOffsetDeg);
    }

    public void ComputeHandTarget(Quaternion cameraRotation)
    {
        if (!_initialized || shoulderPivot == null) return;

        Quaternion armRot = cameraRotation * Quaternion.Euler(_pitchDeg, _yawDeg, 0f);
        _handTarget = shoulderPivot.position + armRot * Vector3.forward * armReach;

        // clamp to frontal hemisphere so hand can't go behind the body
        if (bodyRoot != null)
        {
            Vector3 bodyFwd  = bodyRoot.forward;
            Vector3 toTarget = _handTarget - shoulderPivot.position;

            if (Vector3.Dot(toTarget.normalized, bodyFwd) < 0f)
            {
                Vector3 projected = Vector3.ProjectOnPlane(toTarget, bodyFwd);
                if (projected.sqrMagnitude < 0.001f) projected = shoulderPivot.right * 0.01f;
                toTarget    = (projected.normalized * 0.95f + bodyFwd * 0.05f).normalized * armReach;
                _handTarget = shoulderPivot.position + toTarget;
            }
        }

        _hasValidTarget = true;
    }

    public void SetHandTarget(Vector3 worldTarget) => _handTarget = worldTarget;

    public void OverrideHandTargetToGrabPoint(Vector3 grabWorldPoint) => _handTarget = grabWorldPoint;

    public void UpdateArm()
    {
        if (!_initialized || upperArmJoint == null || shoulderPivot == null) return;

        upperArmSync?.SetSyncAnimation(false);
        forearmSync?.SetSyncAnimation(false);

        DriveJointToward(upperArmJoint, shoulderPivot.position, _handTarget,
                         shoulderPivot.forward, _upperArmStartLocalRot);

        if (forearmJoint != null)
        {
            ConfigurableJointExtensions.SetTargetRotationLocal(
                forearmJoint, _forearmStartLocalRot, _forearmStartLocalRot);
        }
    }

    public void DriveToRest()
    {
        if (!_initialized || upperArmJoint == null) return;

        upperArmSync?.SetSyncAnimation(false);
        forearmSync?.SetSyncAnimation(false);

        _yawDeg   = Mathf.MoveTowards(_yawDeg,   _initialYawOffset,   restBlendSpeed * Time.fixedDeltaTime);
        _pitchDeg = Mathf.MoveTowards(_pitchDeg, _initialPitchOffset, restBlendSpeed * Time.fixedDeltaTime);

        ConfigurableJointExtensions.SetTargetRotationLocal(
            upperArmJoint, _upperArmStartLocalRot, _upperArmStartLocalRot);

        if (forearmJoint != null)
            ConfigurableJointExtensions.SetTargetRotationLocal(
                forearmJoint, _forearmStartLocalRot, _forearmStartLocalRot);
    }

    JointDrive _upperArmDefaultDrive;
    JointDrive _forearmDefaultDrive;
    bool       _drivesStored;

    // stiffens the arm while grabbing so it stays on the contact point
    public void SetGrabMode(bool grabbing)
    {
        if (upperArmJoint == null) return;

        if (grabbing && !_drivesStored)
        {
            _upperArmDefaultDrive = upperArmJoint.slerpDrive;
            _forearmDefaultDrive  = forearmJoint != null ? forearmJoint.slerpDrive : default;
            _drivesStored         = true;

            JointDrive softDrive = new JointDrive
            {
                positionSpring = 240f,
                positionDamper = 28f,
                maximumForce   = float.MaxValue
            };
            upperArmJoint.slerpDrive = softDrive;
            if (forearmJoint != null) forearmJoint.slerpDrive = softDrive;
        }
        else if (!grabbing && _drivesStored)
        {
            upperArmJoint.slerpDrive = _upperArmDefaultDrive;
            if (forearmJoint != null) forearmJoint.slerpDrive = _forearmDefaultDrive;
            _drivesStored = false;
        }
    }

    void DriveJointToward(ConfigurableJoint joint, Vector3 origin, Vector3 target,
                          Vector3 perpRef, Quaternion startLocalRot)
    {
        Vector3 toTarget = target - origin;
        if (toTarget.sqrMagnitude < 0.0001f) return;
        DriveJointTowardDir(joint, toTarget.normalized, perpRef, startLocalRot);
    }

    void DriveJointTowardDir(ConfigurableJoint joint, Vector3 dir,
                             Vector3 perpRef, Quaternion startLocalRot)
    {
        Vector3 armUp = dir;

        if (Mathf.Abs(Vector3.Dot(armUp, perpRef)) > 0.98f)
            perpRef = Mathf.Abs(armUp.y) < 0.9f ? Vector3.up : Vector3.right;

        Vector3 armFwd = Vector3.Cross(armUp, perpRef);
        if (armFwd.sqrMagnitude < 0.0001f) return;

        armFwd = armFwd.normalized;
        Quaternion targetWorldRot = Quaternion.LookRotation(armFwd, armUp);

        Transform  parent         = joint.transform.parent;
        Quaternion targetLocalRot = parent != null
            ? Quaternion.Inverse(parent.rotation) * targetWorldRot
            : targetWorldRot;

        ConfigurableJointExtensions.SetTargetRotationLocal(joint, targetLocalRot, startLocalRot);
    }

    public void RestoreAnimationSync()
    {
        upperArmSync?.SetSyncAnimation(false);
        forearmSync?.SetSyncAnimation(false);
        _yawDeg   = _initialYawOffset;
        _pitchDeg = _initialPitchOffset;
    }
}
