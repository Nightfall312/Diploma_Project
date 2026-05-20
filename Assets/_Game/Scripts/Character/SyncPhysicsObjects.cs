using UnityEngine;

public class SyncPhysicsObject : MonoBehaviour
{
    Rigidbody          rigidbody3D;
    ConfigurableJoint  joint;

    [SerializeField] Rigidbody animatedRigidbody3D;
    [SerializeField] bool      syncAnimation = false;

    Quaternion startLocalRotation;

    void Awake()
    {
        rigidbody3D        = GetComponent<Rigidbody>();
        joint              = GetComponent<ConfigurableJoint>();
        startLocalRotation = transform.localRotation;
    }

    public void SetSyncAnimation(bool value) => syncAnimation = value;

    public Quaternion StartLocalRotation => startLocalRotation;

    public Quaternion AnimatedLocalRotation => animatedRigidbody3D != null
        ? animatedRigidbody3D.transform.localRotation
        : startLocalRotation;

    public void UpdateJointFromAnimation()
    {
        if (!syncAnimation) return;

        ConfigurableJointExtensions.SetTargetRotationLocal(
            joint,
            animatedRigidbody3D.transform.localRotation,
            startLocalRotation
        );
    }
}
