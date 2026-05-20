using System.Collections.Generic;
using Fusion;
using UnityEngine;

public class RagdollController : MonoBehaviour
{
    [Header("Noodle Balance")]
    [Tooltip("Spring strength of the mainJoint slerp drive that keeps the body upright. " +
             "Lower = wobblier. HFF uses roughly 600–900.")]
    [SerializeField] float uprightSpring = 700f;
    [Tooltip("Damper of the upright slerp drive.")]
    [SerializeField] float uprightDamper = 35f;

    [Header("Dynamic Strength Scaling")]
    [Tooltip("Root speed (m/s) at which muscles begin to scale down.")]
    [SerializeField] float velocityLimpThreshold = 4f;
    [Tooltip("Root speed (m/s) at which muscles reach minimum strength.")]
    [SerializeField] float velocityFullLimpSpeed = 9f;
    [Tooltip("Minimum muscle strength fraction (0–1) at full limp speed.")]
    [SerializeField] [Range(0f, 1f)] float minMuscleStrength = 0.08f;
    [Tooltip("How quickly the muscle scale smooths toward its target each fixed tick.")]
    [SerializeField] float muscleScaleSmoothing = 6f;

    [Header("Root references (auto-found if empty)")]
    [SerializeField] Rigidbody         rootRb;
    [SerializeField] ConfigurableJoint mainJoint;

    public float MuscleStrength { get; private set; } = 1f;

    bool  _forceCollapsed;
    float _recoveryProgress = 1f;
    float _recoverySpeed;
    float _muscleScaleTarget = 1f;

    // cached so FixedUpdate can skip proxy instances
    NetworkObject _netObject;

    struct BoneRecord
    {
        public ConfigurableJoint joint;
        public JointDrive        savedSlerpDrive;
        public Rigidbody         rigidbody;
    }

    readonly List<BoneRecord> _bones = new List<BoneRecord>();

    void Awake()
    {
        if (rootRb    == null) rootRb    = GetComponent<Rigidbody>();
        if (mainJoint == null) mainJoint = GetComponent<ConfigurableJoint>();

        _netObject = GetComponentInParent<NetworkObject>();

        CollectBones();
        ApplyUprightDrive();
    }

    void FixedUpdate()
    {
        // proxies have kinematic Rigidbodies, drives have no effect there
        bool isProxy = _netObject != null && !_netObject.HasStateAuthority;
        if (isProxy) return;

        if (_forceCollapsed)
        {
            MuscleStrength = 0f;
            ApplyScaledLimbDrives(0f);

            if (mainJoint != null)
                mainJoint.slerpDrive = new JointDrive
                {
                    positionSpring = 0f,
                    positionDamper = 0f,
                    maximumForce   = float.MaxValue
                };
            return;
        }

        // gradual recovery after revive
        if (_recoveryProgress < 1f)
        {
            _recoveryProgress = Mathf.MoveTowards(
                _recoveryProgress, 1f, _recoverySpeed * Time.fixedDeltaTime);

            MuscleStrength = _recoveryProgress;
            ApplyScaledLimbDrives(MuscleStrength);

            if (mainJoint != null)
                mainJoint.slerpDrive = new JointDrive
                {
                    positionSpring = uprightSpring * _recoveryProgress,
                    positionDamper = uprightDamper * Mathf.Sqrt(_recoveryProgress),
                    maximumForce   = float.MaxValue
                };
            return;
        }

        // normal: muscles weaken at high speed (gets floppy when hit)
        float speed = rootRb != null ? rootRb.linearVelocity.magnitude : 0f;

        _muscleScaleTarget = speed <= velocityLimpThreshold
            ? 1f
            : Mathf.Lerp(1f, minMuscleStrength,
                  Mathf.InverseLerp(velocityLimpThreshold, velocityFullLimpSpeed, speed));

        MuscleStrength = Mathf.Lerp(MuscleStrength, _muscleScaleTarget,
                                    muscleScaleSmoothing * Time.fixedDeltaTime);

        ApplyScaledLimbDrives(MuscleStrength);
    }

    // Sets all child ragdoll Rigidbodies to kinematic or not. Used on proxy clients. 
    public void SetChildrenKinematic(bool kinematic)
    {
        foreach (BoneRecord b in _bones)
        {
            if (b.rigidbody != null)
                b.rigidbody.isKinematic = kinematic;
        }
    }

    // Collapse (dead) or begin gradual recovery (revived). Called by PlayerReviveController. 
    public void SetCollapsed(bool collapsed, float recoverySpeed = 0.35f)
    {
        _forceCollapsed = collapsed;

        if (collapsed)
        {
            MuscleStrength    = 0f;
            _recoveryProgress = 0f;

            ApplyScaledLimbDrives(0f);
            if (mainJoint != null)
                mainJoint.slerpDrive = new JointDrive
                {
                    positionSpring = 0f,
                    positionDamper = 0f,
                    maximumForce   = float.MaxValue
                };
        }
        else
        {
            _recoverySpeed    = recoverySpeed;
            _recoveryProgress = MuscleStrength;
        }
    }

    // Returns a scaled slerp drive for the main upright joint based on strength fraction 
    public JointDrive GetScaledMainDrive(float strengthFraction)
    {
        return new JointDrive
        {
            positionSpring = uprightSpring * strengthFraction,
            positionDamper = uprightDamper * Mathf.Sqrt(strengthFraction),
            maximumForce   = float.MaxValue
        };
    }

    void ApplyUprightDrive()
    {
        if (mainJoint == null) return;
        mainJoint.slerpDrive = new JointDrive
        {
            positionSpring = uprightSpring,
            positionDamper = uprightDamper,
            maximumForce   = float.MaxValue
        };
    }

    void ApplyScaledLimbDrives(float t)
    {
        foreach (BoneRecord b in _bones)
        {
            if (b.joint == null) continue;
            JointDrive d = b.savedSlerpDrive;
            b.joint.slerpDrive = new JointDrive
            {
                positionSpring = d.positionSpring * t,
                positionDamper = d.positionDamper * Mathf.Sqrt(t),
                maximumForce   = float.MaxValue
            };
        }
    }

    void CollectBones()
    {
        _bones.Clear();
        ConfigurableJoint[] joints = GetComponentsInChildren<ConfigurableJoint>(true);
        foreach (ConfigurableJoint j in joints)
        {
            if (j == mainJoint) continue;
            _bones.Add(new BoneRecord
            {
                joint           = j,
                savedSlerpDrive = j.slerpDrive,
                rigidbody       = j.GetComponent<Rigidbody>(),
            });
        }
    }
}
