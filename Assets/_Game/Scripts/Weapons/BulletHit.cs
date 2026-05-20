using Fusion;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class BulletHit : MonoBehaviour
{
    [Tooltip("Flat damage applied on player hit.")]
    [SerializeField] float damage = 25f;

    [Tooltip("Seconds before the bullet auto-destroys if it hits nothing.")]
    [SerializeField] float lifetime = 8f;

    bool _hasHit;

    private void Start()
    {
        Destroy(gameObject, lifetime);
    }

    void OnCollisionEnter(Collision collision)
    {
        if (_hasHit) return;

        // only care about player hits
        PlayerHealth health = collision.gameObject.GetComponentInParent<PlayerHealth>();
        if (health == null) return;
        if (health.Object == null) return;

        if (health.Object.HasStateAuthority)
            health.TakeDamage(damage);
        else
            health.RPC_TakeDamageFromBullet(damage);

        _hasHit = true;
    }
}
