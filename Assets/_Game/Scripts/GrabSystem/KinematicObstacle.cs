using UnityEngine;

// tracks velocity of DOTween-animated kinematic obstacles for momentum transfer on grab
public class KinematicObstacle : MonoBehaviour
{
    [SerializeField] float momentumTransferScale = 1.2f;
    [SerializeField] float angularMomentumScale  = 1.0f;
    [SerializeField] float maxTransferSpeed      = 12f;

    Vector3    _prevPosition;
    Quaternion _prevRotation;

    public Vector3 LinearVelocity  { get; private set; }
    public Vector3 AngularVelocity { get; private set; }

    /// <summary>Returns the full velocity (linear + tangential) at a world-space point.</summary>
    public Vector3 GetVelocityAtPoint(Vector3 worldPoint)
    {
        Vector3 tangential = Vector3.Cross(AngularVelocity, worldPoint - transform.position);
        Vector3 total      = LinearVelocity + tangential;

        Vector3 scaled = total * momentumTransferScale + tangential * (angularMomentumScale - 1f);
        if (scaled.sqrMagnitude > maxTransferSpeed * maxTransferSpeed)
            scaled = scaled.normalized * maxTransferSpeed;

        return scaled;
    }

    void Awake()
    {
        _prevPosition = transform.position;
        _prevRotation = transform.rotation;
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        LinearVelocity = (transform.position - _prevPosition) / dt;

        Quaternion deltaRot = transform.rotation * Quaternion.Inverse(_prevRotation);
        deltaRot.ToAngleAxis(out float angleDeg, out Vector3 axis);
        if (angleDeg > 180f) angleDeg -= 360f;
        AngularVelocity = axis * (angleDeg * Mathf.Deg2Rad / dt);

        _prevPosition = transform.position;
        _prevRotation = transform.rotation;
    }
}
