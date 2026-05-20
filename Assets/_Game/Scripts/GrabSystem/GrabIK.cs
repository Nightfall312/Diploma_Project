using Fusion;
using UnityEngine;

public class GrabIK : MonoBehaviour
{
    [SerializeField] Animator animator;

    [SerializeField] HandGrabber leftHandGrabber;
    [SerializeField] HandGrabber rightHandGrabber;

    [SerializeField] ArmController leftArmController;
    [SerializeField] ArmController rightArmController;

    [Range(0f, 1f)]
    [SerializeField] float ikWeight = 1f;

    // disabled on proxy players — IK would fight the joint-driven arm pose
    public bool EnableIK { get; set; } = true;

    void OnAnimatorIK(int layerIndex)
    {
        if (animator == null) return;

        if (!EnableIK)
        {
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand,  0f);
            animator.SetIKRotationWeight(AvatarIKGoal.LeftHand,  0f);
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
            animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
            return;
        }

        UpdateHandIK(AvatarIKGoal.LeftHand,  leftHandGrabber,  leftArmController);
        UpdateHandIK(AvatarIKGoal.RightHand, rightHandGrabber, rightArmController);
    }

    // IK targets the grab contact point while grabbing, otherwise follows the hand target
    void UpdateHandIK(AvatarIKGoal goal, HandGrabber grabber, ArmController armController)
    {
        if (armController != null && !armController.HasValidTarget)
        {
            animator.SetIKPositionWeight(goal, 0f);
            animator.SetIKRotationWeight(goal, 0f);
            return;
        }

        Vector3 targetPos;

        if (grabber != null && grabber.IsGrabbing)
        {
            targetPos = grabber.GrabPoint;
        }
        else if (armController != null)
        {
            targetPos = armController.HandTarget;
        }
        else
        {
            animator.SetIKPositionWeight(goal, 0f);
            animator.SetIKRotationWeight(goal, 0f);
            return;
        }

        animator.SetIKPositionWeight(goal, ikWeight);
        animator.SetIKRotationWeight(goal, 0f);
        animator.SetIKPosition(goal, targetPos);
    }
}
