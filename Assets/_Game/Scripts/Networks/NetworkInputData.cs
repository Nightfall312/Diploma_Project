using Fusion;
using UnityEngine;

public struct NetworkInputData : INetworkInput
{
    public Vector2     movementInput;
    public NetworkBool isJumpPressed;
    public NetworkBool isLeftGrabHeld;
    public NetworkBool isRightGrabHeld;
    public NetworkBool isBendPressed;
    public float       cameraYaw;
    public float       cameraPitch;

    // world-space hand target positions (only valid when grab is held)
    public Vector3     leftHandTarget;
    public Vector3     rightHandTarget;

    // flags so the server knows the targets are not just default Vector3.zero
    public NetworkBool leftTargetValid;
    public NetworkBool rightTargetValid;
}
