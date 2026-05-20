using UnityEngine;

public class LavaDamageZone : MonoBehaviour
{
    [Tooltip("Damage applied per second while a player is inside the zone.")]
    [SerializeField] float damagePerSecond = 40f;

    void OnTriggerStay(Collider other)
    {
        PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
        if (health == null) return;

        // only state authority applies damage so it's never double-applied
        if (health.Object == null || !health.Object.HasStateAuthority) return;

        // skip already dead players
        PlayerReviveController revive = health.GetComponent<PlayerReviveController>();
        if (revive != null && revive.State != PlayerReviveState.Active) return;

        health.TakeDamage(damagePerSecond * Time.fixedDeltaTime);
    }
}
