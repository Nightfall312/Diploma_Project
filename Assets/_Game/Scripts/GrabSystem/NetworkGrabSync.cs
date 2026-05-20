using Fusion;
using UnityEngine;

public class NetworkGrabSync : NetworkBehaviour
{
    [Networked] public bool    IsLeftGrabbing  { get; set; }
    [Networked] public bool    IsRightGrabbing { get; set; }
    [Networked] public Vector3 LeftGrabPoint   { get; set; }
    [Networked] public Vector3 RightGrabPoint  { get; set; }

    [Networked] public Vector3 NetLeftHandTarget   { get; set; }
    [Networked] public Vector3 NetRightHandTarget  { get; set; }
    [Networked] public bool    NetLeftTargetValid  { get; set; }
    [Networked] public bool    NetRightTargetValid { get; set; }
    [Networked] public bool    NetIsLeftGrabHeld   { get; set; }
    [Networked] public bool    NetIsRightGrabHeld  { get; set; }

    // physical arm bone world-space transforms — snapshotted on host, applied on proxies
    [Networked] public Vector3    NetLeftUpperArmPos  { get; set; }
    [Networked] public Quaternion NetLeftUpperArmRot  { get; set; }
    [Networked] public Vector3    NetLeftForearmPos   { get; set; }
    [Networked] public Quaternion NetLeftForearmRot   { get; set; }
    [Networked] public Vector3    NetLeftHandPos      { get; set; }
    [Networked] public Quaternion NetLeftHandRot      { get; set; }

    [Networked] public Vector3    NetRightUpperArmPos { get; set; }
    [Networked] public Quaternion NetRightUpperArmRot { get; set; }
    [Networked] public Vector3    NetRightForearmPos  { get; set; }
    [Networked] public Quaternion NetRightForearmRot  { get; set; }
    [Networked] public Vector3    NetRightHandPos     { get; set; }
    [Networked] public Quaternion NetRightHandRot     { get; set; }

    // body bone world-space transforms — replicated so clients show the real ragdoll pose
    [Networked] public Vector3    NetHipsPos     { get; set; }
    [Networked] public Quaternion NetHipsRot     { get; set; }
    [Networked] public Vector3    NetSpinePos    { get; set; }
    [Networked] public Quaternion NetSpineRot    { get; set; }
    [Networked] public Vector3    NetSpine1Pos   { get; set; }
    [Networked] public Quaternion NetSpine1Rot   { get; set; }
    [Networked] public Vector3    NetSpine2Pos   { get; set; }
    [Networked] public Quaternion NetSpine2Rot   { get; set; }
    [Networked] public Vector3    NetNeckPos     { get; set; }
    [Networked] public Quaternion NetNeckRot     { get; set; }
    [Networked] public Vector3    NetHeadPos     { get; set; }
    [Networked] public Quaternion NetHeadRot     { get; set; }

    HandGrabber _leftGrabber;
    HandGrabber _rightGrabber;

    // physical "kid" arm bones — snapshotted on host
    Transform _leftUpperArm;
    Transform _leftForearm;
    Transform _leftHand;
    Transform _rightUpperArm;
    Transform _rightForearm;
    Transform _rightHand;

    // physical "kid" body bones — snapshotted on host
    Transform _phyHips;
    Transform _phySpine;
    Transform _phySpine1;
    Transform _phySpine2;
    Transform _phyNeck;
    Transform _phyHead;

    // "kid animated" arm bones — written on proxies
    Transform _animLeftUpperArm;
    Transform _animLeftForearm;
    Transform _animLeftHand;
    Transform _animRightUpperArm;
    Transform _animRightForearm;
    Transform _animRightHand;

    // "kid animated" body bones — written on proxies
    Transform _animHips;
    Transform _animSpine;
    Transform _animSpine1;
    Transform _animSpine2;
    Transform _animNeck;
    Transform _animHead;

    bool _isSpawned;

    // bone transforms stashed in Render(), applied in LateUpdate
    // (NetworkBehaviourBufferInterpolator is only valid inside Fusion's Render callback)
    bool       _pendingBonesReady;
    Vector3    _pendingLeftUpperArmPos,  _pendingLeftForearmPos,   _pendingLeftHandPos;
    Quaternion _pendingLeftUpperArmRot,  _pendingLeftForearmRot,   _pendingLeftHandRot;
    Vector3    _pendingRightUpperArmPos, _pendingRightForearmPos,  _pendingRightHandPos;
    Quaternion _pendingRightUpperArmRot, _pendingRightForearmRot,  _pendingRightHandRot;

    Vector3    _pendingHipsPos;
    Quaternion _pendingHipsRot;
    Vector3    _pendingSpinePos,  _pendingSpine1Pos,  _pendingSpine2Pos,  _pendingNeckPos,  _pendingHeadPos;
    Quaternion _pendingSpineRot,  _pendingSpine1Rot,  _pendingSpine2Rot,  _pendingNeckRot,  _pendingHeadRot;

    public override void Spawned()
    {
        _isSpawned = true;

        if (!Object.HasStateAuthority)
            _pendingBonesReady = false;
    }

    // Called by NetworkPlayer once grabbers are set up
    public void Initialize(HandGrabber left, HandGrabber right)
    {
        _leftGrabber  = left;
        _rightGrabber = right;
    }

    // summary>Registers the physical and animated arm bones for host snapshot and proxy apply
    public void RegisterArmBones(
        Transform leftUpper,  Transform leftFore,  Transform leftHand,
        Transform rightUpper, Transform rightFore, Transform rightHand,
        Transform animLeftUpper,  Transform animLeftFore,  Transform animLeftHand,
        Transform animRightUpper, Transform animRightFore, Transform animRightHand)
    {
        _leftUpperArm  = leftUpper;
        _leftForearm   = leftFore;
        _leftHand      = leftHand;
        _rightUpperArm = rightUpper;
        _rightForearm  = rightFore;
        _rightHand     = rightHand;

        _animLeftUpperArm  = animLeftUpper;
        _animLeftForearm   = animLeftFore;
        _animLeftHand      = animLeftHand;
        _animRightUpperArm = animRightUpper;
        _animRightForearm  = animRightFore;
        _animRightHand     = animRightHand;
    }

    // summary>Registers the physical and animated body bones (spine chain + neck + head)
    public void RegisterBodyBones(
        Transform phyHips,  Transform phySpine,  Transform phySpine1,  Transform phySpine2,  Transform phyNeck,  Transform phyHead,
        Transform animHips, Transform animSpine, Transform animSpine1, Transform animSpine2, Transform animNeck, Transform animHead)
    {
        _phyHips   = phyHips;
        _phySpine  = phySpine;
        _phySpine1 = phySpine1;
        _phySpine2 = phySpine2;
        _phyNeck   = phyNeck;
        _phyHead   = phyHead;

        _animHips   = animHips;
        _animSpine  = animSpine;
        _animSpine1 = animSpine1;
        _animSpine2 = animSpine2;
        _animNeck   = animNeck;
        _animHead   = animHead;
    }

    // Pushes arm input state from the current input packet into networked properties
    public void SyncArmState(NetworkInputData input)
    {
        if (!Object.HasStateAuthority) return;
        NetLeftHandTarget   = input.leftHandTarget;
        NetRightHandTarget  = input.rightHandTarget;
        NetLeftTargetValid  = input.leftTargetValid;
        NetRightTargetValid = input.rightTargetValid;
        NetIsLeftGrabHeld   = input.isLeftGrabHeld;
        NetIsRightGrabHeld  = input.isRightGrabHeld;
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority) return;

        if (_leftGrabber != null)
        {
            IsLeftGrabbing = _leftGrabber.IsGrabbing;
            LeftGrabPoint  = _leftGrabber.IsGrabbing ? _leftGrabber.GrabPoint : Vector3.zero;
        }

        if (_rightGrabber != null)
        {
            IsRightGrabbing = _rightGrabber.IsGrabbing;
            RightGrabPoint  = _rightGrabber.IsGrabbing ? _rightGrabber.GrabPoint : Vector3.zero;
        }

        // snapshot physical arm bones each tick
        if (_leftUpperArm  != null) { NetLeftUpperArmPos  = _leftUpperArm.position;  NetLeftUpperArmRot  = _leftUpperArm.rotation;  }
        if (_leftForearm   != null) { NetLeftForearmPos   = _leftForearm.position;   NetLeftForearmRot   = _leftForearm.rotation;   }
        if (_leftHand      != null) { NetLeftHandPos      = _leftHand.position;      NetLeftHandRot      = _leftHand.rotation;      }
        if (_rightUpperArm != null) { NetRightUpperArmPos = _rightUpperArm.position; NetRightUpperArmRot = _rightUpperArm.rotation; }
        if (_rightForearm  != null) { NetRightForearmPos  = _rightForearm.position;  NetRightForearmRot  = _rightForearm.rotation;  }
        if (_rightHand     != null) { NetRightHandPos     = _rightHand.position;     NetRightHandRot     = _rightHand.rotation;     }

        // snapshot physical body bones so proxies get the actual ragdoll pose
        if (_phyHips   != null) { NetHipsPos   = _phyHips.position;   NetHipsRot   = _phyHips.rotation;   }
        if (_phySpine  != null) { NetSpinePos  = _phySpine.position;  NetSpineRot  = _phySpine.rotation;  }
        if (_phySpine1 != null) { NetSpine1Pos = _phySpine1.position; NetSpine1Rot = _phySpine1.rotation; }
        if (_phySpine2 != null) { NetSpine2Pos = _phySpine2.position; NetSpine2Rot = _phySpine2.rotation; }
        if (_phyNeck   != null) { NetNeckPos   = _phyNeck.position;   NetNeckRot   = _phyNeck.rotation;   }
        if (_phyHead   != null) { NetHeadPos   = _phyHead.position;   NetHeadRot   = _phyHead.rotation;   }
    }

    // stash interpolated bone transforms for proxies — must be done in Render(), not LateUpdate
    public override void Render()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;
        if (Object.HasStateAuthority) return;

        var interp = new NetworkBehaviourBufferInterpolator(this);

        if (interp.Valid)
        {
            _pendingLeftUpperArmPos  = interp.Vector3   (nameof(NetLeftUpperArmPos));
            _pendingLeftUpperArmRot  = interp.Quaternion(nameof(NetLeftUpperArmRot));
            _pendingLeftForearmPos   = interp.Vector3   (nameof(NetLeftForearmPos));
            _pendingLeftForearmRot   = interp.Quaternion(nameof(NetLeftForearmRot));
            _pendingLeftHandPos      = interp.Vector3   (nameof(NetLeftHandPos));
            _pendingLeftHandRot      = interp.Quaternion(nameof(NetLeftHandRot));
            _pendingRightUpperArmPos = interp.Vector3   (nameof(NetRightUpperArmPos));
            _pendingRightUpperArmRot = interp.Quaternion(nameof(NetRightUpperArmRot));
            _pendingRightForearmPos  = interp.Vector3   (nameof(NetRightForearmPos));
            _pendingRightForearmRot  = interp.Quaternion(nameof(NetRightForearmRot));
            _pendingRightHandPos     = interp.Vector3   (nameof(NetRightHandPos));
            _pendingRightHandRot     = interp.Quaternion(nameof(NetRightHandRot));

            _pendingSpinePos  = interp.Vector3   (nameof(NetSpinePos));
            _pendingSpineRot  = interp.Quaternion(nameof(NetSpineRot));
            _pendingSpine1Pos = interp.Vector3   (nameof(NetSpine1Pos));
            _pendingSpine1Rot = interp.Quaternion(nameof(NetSpine1Rot));
            _pendingSpine2Pos = interp.Vector3   (nameof(NetSpine2Pos));
            _pendingSpine2Rot = interp.Quaternion(nameof(NetSpine2Rot));
            _pendingNeckPos   = interp.Vector3   (nameof(NetNeckPos));
            _pendingNeckRot   = interp.Quaternion(nameof(NetNeckRot));
            _pendingHeadPos   = interp.Vector3   (nameof(NetHeadPos));
            _pendingHeadRot   = interp.Quaternion(nameof(NetHeadRot));
            _pendingHipsPos   = interp.Vector3   (nameof(NetHipsPos));
            _pendingHipsRot   = interp.Quaternion(nameof(NetHipsRot));
        }
        else
        {
            _pendingLeftUpperArmPos  = NetLeftUpperArmPos;
            _pendingLeftUpperArmRot  = NetLeftUpperArmRot;
            _pendingLeftForearmPos   = NetLeftForearmPos;
            _pendingLeftForearmRot   = NetLeftForearmRot;
            _pendingLeftHandPos      = NetLeftHandPos;
            _pendingLeftHandRot      = NetLeftHandRot;
            _pendingRightUpperArmPos = NetRightUpperArmPos;
            _pendingRightUpperArmRot = NetRightUpperArmRot;
            _pendingRightForearmPos  = NetRightForearmPos;
            _pendingRightForearmRot  = NetRightForearmRot;
            _pendingRightHandPos     = NetRightHandPos;
            _pendingRightHandRot     = NetRightHandRot;

            _pendingSpinePos  = NetSpinePos;
            _pendingSpineRot  = NetSpineRot;
            _pendingSpine1Pos = NetSpine1Pos;
            _pendingSpine1Rot = NetSpine1Rot;
            _pendingSpine2Pos = NetSpine2Pos;
            _pendingSpine2Rot = NetSpine2Rot;
            _pendingNeckPos   = NetNeckPos;
            _pendingNeckRot   = NetNeckRot;
            _pendingHeadPos   = NetHeadPos;
            _pendingHeadRot   = NetHeadRot;
            _pendingHipsPos   = NetHipsPos;
            _pendingHipsRot   = NetHipsRot;
        }

        _pendingBonesReady = true;
    }

    // applies host ragdoll pose to both skeletons after the Animator has run
    void LateUpdate()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;
        if (Object.HasStateAuthority) return;
        if (!_pendingBonesReady) return;

        ApplyBone(_animLeftUpperArm,  _pendingLeftUpperArmPos,  _pendingLeftUpperArmRot);
        ApplyBone(_animLeftForearm,   _pendingLeftForearmPos,   _pendingLeftForearmRot);
        ApplyBone(_animLeftHand,      _pendingLeftHandPos,      _pendingLeftHandRot);
        ApplyBone(_animRightUpperArm, _pendingRightUpperArmPos, _pendingRightUpperArmRot);
        ApplyBone(_animRightForearm,  _pendingRightForearmPos,  _pendingRightForearmRot);
        ApplyBone(_animRightHand,     _pendingRightHandPos,     _pendingRightHandRot);

        ApplyBone(_leftUpperArm,  _pendingLeftUpperArmPos,  _pendingLeftUpperArmRot);
        ApplyBone(_leftForearm,   _pendingLeftForearmPos,   _pendingLeftForearmRot);
        ApplyBone(_leftHand,      _pendingLeftHandPos,      _pendingLeftHandRot);
        ApplyBone(_rightUpperArm, _pendingRightUpperArmPos, _pendingRightUpperArmRot);
        ApplyBone(_rightForearm,  _pendingRightForearmPos,  _pendingRightForearmRot);
        ApplyBone(_rightHand,     _pendingRightHandPos,     _pendingRightHandRot);

        // overwrite animation-copy pass with actual physics-driven body pose
        ApplyBone(_animHips,   _pendingHipsPos,   _pendingHipsRot);
        ApplyBone(_animSpine,  _pendingSpinePos,  _pendingSpineRot);
        ApplyBone(_animSpine1, _pendingSpine1Pos, _pendingSpine1Rot);
        ApplyBone(_animSpine2, _pendingSpine2Pos, _pendingSpine2Rot);
        ApplyBone(_animNeck,   _pendingNeckPos,   _pendingNeckRot);
        ApplyBone(_animHead,   _pendingHeadPos,   _pendingHeadRot);

        ApplyBone(_phyHips,   _pendingHipsPos,   _pendingHipsRot);
        ApplyBone(_phySpine,  _pendingSpinePos,  _pendingSpineRot);
        ApplyBone(_phySpine1, _pendingSpine1Pos, _pendingSpine1Rot);
        ApplyBone(_phySpine2, _pendingSpine2Pos, _pendingSpine2Rot);
        ApplyBone(_phyNeck,   _pendingNeckPos,   _pendingNeckRot);
        ApplyBone(_phyHead,   _pendingHeadPos,   _pendingHeadRot);

        _pendingBonesReady = false;
    }

    static void ApplyBone(Transform t, Vector3 pos, Quaternion rot)
    {
        if (t == null) return;
        t.SetPositionAndRotation(pos, rot);
    }

    public void SetArmBonesKinematic(bool kinematic) { }
    public void SetBodyBonesKinematic(bool kinematic) { }
}
