using Fusion;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(GrabbableObject))]
public class StatueHealth : NetworkBehaviour
{
    [Header("Health")]
    [SerializeField] float maxHealth = 100f;

    [Header("Damage — collision")]
    [SerializeField] float collisionDamageThreshold  = 20f;
    [SerializeField] float collisionDamageMultiplier = 2f;

    [Header("Damage — throw")]
    [SerializeField] float throwSpeedThreshold   = 15f;
    [SerializeField] float throwDamageMultiplier = 1.5f;

    [Header("Ignore")]
    [SerializeField] LayerMask damagingLayers = ~0;

    [Networked, OnChangedRender(nameof(OnHealthChanged))]
    public float CurrentHealth { get; private set; }

    public float MaxHealth      => maxHealth;
    public float HealthFraction => Mathf.Clamp01(CurrentHealth / maxHealth);

    public static event System.Action<float> OnHealthFractionChanged;

    Rigidbody       _rigidbody;
    GrabbableObject _grabbable;

    int     _previousGrabCount;
    Vector3 _velocityBeforeRelease;

    public override void Spawned()
    {
        _rigidbody = GetComponent<Rigidbody>();
        _grabbable = GetComponent<GrabbableObject>();

        if (Object.HasStateAuthority)
            CurrentHealth = maxHealth;
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority) return;

        int currentGrabCount = _grabbable.GrabCount;

        // detect throw: just released with high velocity
        if (_previousGrabCount > 0 && currentGrabCount == 0)
        {
            float speed = _velocityBeforeRelease.magnitude;
            if (speed > throwSpeedThreshold)
            {
                float damage = (speed - throwSpeedThreshold) * throwDamageMultiplier;
                ApplyDamage(damage);
            }
        }

        _previousGrabCount = currentGrabCount;

        if (currentGrabCount > 0)
            _velocityBeforeRelease = _rigidbody.linearVelocity;
    }

    void OnCollisionEnter(Collision collision)
    {
        // Object can be null before Spawned() — physics callbacks can fire before Fusion initializes
        if (Object == null || !Object.HasStateAuthority) return;

        int colLayer = collision.gameObject.layer;
        if ((damagingLayers.value & (1 << colLayer)) == 0) return;

        float impactSpeed = collision.relativeVelocity.magnitude;
        if (impactSpeed > collisionDamageThreshold)
        {
            float damage = (impactSpeed - collisionDamageThreshold) * collisionDamageMultiplier;
            ApplyDamage(damage);
        }
    }

    void ApplyDamage(float damage)
    {
        CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
    }

    public override void Render()
    {
        OnHealthFractionChanged?.Invoke(HealthFraction);
    }

    void OnHealthChanged()
    {
        // intentionally empty — UI driven via Render() for all clients
    }
}
