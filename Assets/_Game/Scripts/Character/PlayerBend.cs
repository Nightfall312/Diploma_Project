using UnityEngine;

public class PlayerBend : MonoBehaviour
{
    [Header("Spine joint")]
    [SerializeField] ConfigurableJoint spineJoint;
    [SerializeField] SyncPhysicsObject spineSync;

    [Header("Bend settings")]
    [SerializeField] float bendAngleDegrees = 30f;
    [SerializeField] float bendSmoothing    = 6f;

    float _currentBendAngle = 0f;

    public void UpdateBend(bool isBending)
    {
        if (spineJoint == null || spineSync == null) return;

        float targetAngle = isBending ? bendAngleDegrees : 0f;
        _currentBendAngle = Mathf.Lerp(_currentBendAngle, targetAngle, bendSmoothing * Time.fixedDeltaTime);

        if (!isBending && _currentBendAngle < 0.5f)
        {
            spineSync.SetSyncAnimation(true);
            return;
        }

        spineSync.SetSyncAnimation(false);

        Quaternion baseLocalRot   = spineSync.AnimatedLocalRotation;
        Quaternion targetLocalRot = baseLocalRot * Quaternion.Euler(_currentBendAngle, 0f, 0f);

        ConfigurableJointExtensions.SetTargetRotationLocal(
            spineJoint, targetLocalRot, spineSync.StartLocalRotation);
    }
}
