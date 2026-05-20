using Fusion;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class GrabbableObject : NetworkBehaviour
{
    [Networked] public PlayerRef GrabbedBy          { get; set; }
    [Networked] public int       NetworkedGrabCount  { get; set; }

    // local count — only valid on state authority where joints are created
    int _localGrabCount;

    NetworkRigidbody3D _netRb;

    public int GrabCount => _localGrabCount;

    void Awake()
    {
        _netRb = GetComponent<NetworkRigidbody3D>();
    }

    public override void FixedUpdateNetwork()
    {
        if (_netRb == null) return;
        if (!Object.HasStateAuthority) return;

        bool shouldBeGrabbed = NetworkedGrabCount > 0;
        _netRb.SetGrabbedLocally(shouldBeGrabbed);
    }

    /// <summary>Called when a hand attaches to this object. Runs on state authority only.</summary>
    public void OnGrabbed()
    {
        _localGrabCount++;
        _netRb?.SetGrabbedLocally(true);

        if (Object != null && Object.HasStateAuthority)
        {
            GrabbedBy          = Runner.LocalPlayer;
            NetworkedGrabCount = _localGrabCount;
        }
    }

    /// <summary>Called when a hand releases this object. Runs on state authority only.</summary>
    public void OnReleased()
    {
        _localGrabCount = Mathf.Max(0, _localGrabCount - 1);

        if (_localGrabCount == 0)
        {
            _netRb?.SetGrabbedLocally(false);

            if (Object != null && Object.HasStateAuthority)
            {
                GrabbedBy          = PlayerRef.None;
                NetworkedGrabCount = 0;
            }
        }
        else if (Object != null && Object.HasStateAuthority)
        {
            NetworkedGrabCount = _localGrabCount;
        }
    }
}
