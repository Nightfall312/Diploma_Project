using UnityEngine;
using Fusion;

[RequireComponent(typeof(Rigidbody))]
public class StatueGroundDrag : MonoBehaviour
{
    [Tooltip("Damping coefficient applied to lateral velocity every FixedUpdate while grounded. " +
             "Higher = stops sooner. 0 = no extra drag, 1 = instant stop.")]
    [SerializeField] [Range(0f, 1f)] float groundDampFactor = 0.96f;

    [Tooltip("Minimum speed (m/s) below which lateral velocity is zeroed outright to prevent perpetual micro-sliding.")]
    [SerializeField] float stopThreshold = 0.02f;

    [Tooltip("Distance below the bottom of the collider to test for ground contact.")]
    [SerializeField] float groundCheckDistance = 0.08f;

    [Tooltip("Layers that count as ground. Exclude the Statue's own layer.")]
    [SerializeField] LayerMask groundLayers = ~0;

    Rigidbody     _rb;
    Collider      _col;
    bool          _isGrounded;
    NetworkObject _networkObject;

    void Awake()
    {
        _rb           = GetComponent<Rigidbody>();
        _col          = GetComponent<Collider>();
        _networkObject = GetComponent<NetworkObject>();
    }

    void FixedUpdate()
    {
        // only state authority simulates Rigidbody physics
        if (_networkObject != null && !_networkObject.HasStateAuthority)
            return;

        CheckGrounded();

        if (!_isGrounded) return;

        Vector3 vel     = _rb.linearVelocity;
        Vector3 lateral = new Vector3(vel.x, 0f, vel.z);

        if (lateral.magnitude < stopThreshold)
        {
            _rb.linearVelocity = new Vector3(0f, vel.y, 0f);
            return;
        }

        lateral            *= groundDampFactor;
        _rb.linearVelocity  = new Vector3(lateral.x, vel.y, lateral.z);
    }

    void CheckGrounded()
    {
        if (_col == null)
        {
            _isGrounded = false;
            return;
        }

        Vector3 origin = _col.bounds.center;
        float   halfH  = _col.bounds.extents.y;

        _isGrounded = Physics.Raycast(
            origin, Vector3.down, halfH + groundCheckDistance,
            groundLayers, QueryTriggerInteraction.Ignore);
    }
}
