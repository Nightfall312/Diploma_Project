using Fusion;
using UnityEngine;

public class PlayerHealth : NetworkBehaviour
{
    [Header("Health")]
    [SerializeField] float maxHealth = 100f;

    [Header("Regeneration")]
    [SerializeField] bool enableRegen = false;
    [SerializeField] float regenPerSecond = 5f;
    [SerializeField] float regenDelay = 5f;

    [Header("Fall Damage")]
    [Tooltip("Downward speed (m/s) below which no fall damage is taken.")]
    [SerializeField] float fallDamageThreshold = 10f;
    [Tooltip("Damage per m/s of downward speed above the threshold.")]
    [SerializeField] float fallDamageMultiplier = 5f;
    [Tooltip("Maximum fall damage per landing.")]
    [SerializeField] float maxFallDamage = 80f;
    [Tooltip("Seconds after spawn during which fall damage is suppressed. Covers the initial spawn drop.")]
    [SerializeField] float fallDamageGracePeriod = 3f;

    [Networked, OnChangedRender(nameof(OnHealthChanged))]
    public float CurrentHealth { get; private set; }

    public float MaxHealth => maxHealth;
    public float HealthFraction => Mathf.Clamp01(CurrentHealth / maxHealth);

    public static event System.Action<float> OnHealthFractionChanged;
    public static event System.Action OnLocalPlayerDied;

    bool _isDead;
    float _timeSinceLastDamage;

    Rigidbody _rigidbody;
    float _previousDownwardSpeed;
    bool  _wasAirborne;
    float _spawnTime;

    public override void Spawned()
    {
        _rigidbody = GetComponent<Rigidbody>();

        if (Object.HasStateAuthority)
            CurrentHealth = maxHealth;

        _isDead                = false;
        _timeSinceLastDamage   = 0f;
        _previousDownwardSpeed = 0f;
        _wasAirborne           = false;
        _spawnTime             = Time.time;
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || _isDead) return;

        CheckFallDamage();

        if (enableRegen && CurrentHealth < maxHealth)
        {
            _timeSinceLastDamage += Runner.DeltaTime;

            if (_timeSinceLastDamage >= regenDelay)
                CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + regenPerSecond * Runner.DeltaTime);
        }
    }

    // detects landing from a fast fall and deals damage
    void CheckFallDamage()
    {
        if (_rigidbody == null) return;

        // grace period so spawn drop doesn't kill the player
        if (Time.time - _spawnTime < fallDamageGracePeriod)
        {
            _wasAirborne           = false;
            _previousDownwardSpeed = 0f;
            return;
        }

        float downwardSpeed = -_rigidbody.linearVelocity.y;

        if (downwardSpeed > fallDamageThreshold)
        {
            _wasAirborne           = true;
            _previousDownwardSpeed = downwardSpeed;
        }
        else if (_wasAirborne)
        {
            _wasAirborne = false;

            float damage = (_previousDownwardSpeed - fallDamageThreshold) * fallDamageMultiplier;
            damage = Mathf.Min(damage, maxFallDamage);

            if (damage > 0f)
                ApplyDamage(damage);

            _previousDownwardSpeed = 0f;
        }
    }

    public override void Render()
    {
        if (!Object.HasInputAuthority) return;
        OnHealthFractionChanged?.Invoke(HealthFraction);
    }

    // Reduces health by amount. Call only on state authority.
    public void TakeDamage(float amount)
    {
        if (!Object.HasStateAuthority || _isDead) return;
        _timeSinceLastDamage = 0f;
        ApplyDamage(amount);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TakeDamageFromBullet(float amount)
    {
        TakeDamage(amount);
    }

    // Heals by amount, clamped to max. Call only on state authority.
    public void Heal(float amount)
    {
        if (!Object.HasStateAuthority || _isDead) return;
        CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
    }

    // Fully resets health and revives the player. Call only on state authority.
    public void ResetHealth()
    {
        if (!Object.HasStateAuthority) return;

        CurrentHealth          = maxHealth;
        _isDead                = false;
        _timeSinceLastDamage   = 0f;
        _previousDownwardSpeed = 0f;
        _wasAirborne           = false;
        _spawnTime             = Time.time;
    }

    void ApplyDamage(float amount)
    {
        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);

        if (CurrentHealth <= 0f && !_isDead)
        {
            _isDead = true;

            if (Object.HasInputAuthority)
                OnLocalPlayerDied?.Invoke();
        }
    }

    void OnHealthChanged()
    {
        // intentionally empty — UI driven via Render() for smooth interpolation
    }
}
