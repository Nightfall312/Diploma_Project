using Fusion;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class NetworkRigidbody3D : NetworkBehaviour
{
    [Networked] public Vector3    NetPosition { get; set; }
    [Networked] public Quaternion NetRotation { get; set; }
    [Networked] public Vector3    NetVelocity { get; set; }

    Rigidbody _rb;
    bool      _isGrabbedLocally;

    void Awake()
    {
        _rb = GetComponent<Rigidbody>();
    }

    public Rigidbody Rigidbody => _rb;

    /// <summary>Suspends or restores network-driven kinematic override while grabbed locally.</summary>
    public void SetGrabbedLocally(bool grabbed)
    {
        _isGrabbedLocally = grabbed;

        if (_rb == null) return;

        if (Object.HasStateAuthority)
        {
            _rb.isKinematic = false;
            return;
        }

        _rb.isKinematic = true;

        if (!grabbed)
            SnapToNetworkState();
    }

    public override void Spawned()
    {
        if (Object.HasStateAuthority)
        {
            _rb.isKinematic = false;
            NetPosition     = _rb.position;
            NetRotation     = _rb.rotation;
            NetVelocity     = Vector3.zero;
        }
        else
        {
            _rb.isKinematic = true;
            SnapToNetworkState();
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (_rb == null) return;

        if (Object.HasStateAuthority)
        {
            if (_rb.isKinematic)
                _rb.isKinematic = false;

            NetPosition = _rb.position;
            NetRotation = _rb.rotation;
            NetVelocity = _rb.linearVelocity;
        }
        else
        {
            if (!_isGrabbedLocally)
            {
                if (!_rb.isKinematic)
                    _rb.isKinematic = true;
            }
        }
    }

    public override void Render()
    {
        if (Object.HasStateAuthority) return;
        if (_isGrabbedLocally) return;

        // smooth interpolation between server snapshots
        var interpolator = new NetworkBehaviourBufferInterpolator(this);

        if (interpolator.Valid)
        {
            Vector3    pos = interpolator.Vector3(nameof(NetPosition));
            Quaternion rot = interpolator.Quaternion(nameof(NetRotation));

            transform.position = pos;
            transform.rotation = rot;

            if (_rb != null)
            {
                _rb.position = pos;
                _rb.rotation = rot;
            }
        }
        else
        {
            transform.position = NetPosition;
            transform.rotation = NetRotation;

            if (_rb != null)
            {
                _rb.position = NetPosition;
                _rb.rotation = NetRotation;
            }
        }
    }

    public void SnapToNetworkState()
    {
        transform.position = NetPosition;
        transform.rotation = NetRotation;

        if (_rb != null)
        {
            _rb.position = NetPosition;
            _rb.rotation = NetRotation;
        }
    }
}
