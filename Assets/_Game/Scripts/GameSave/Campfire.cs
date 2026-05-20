using Fusion;
using UnityEngine;

public class CampFire : NetworkBehaviour
{
    [Header("Effects")]
    [SerializeField] private GameObject firePrefab;
    [SerializeField] private Light fireLight;

    [Header("Settings")]
    [SerializeField] private float interactionRadius = 3f;
    [SerializeField] private float fireLightIntensity = 3f;
    [SerializeField] private Color fireLightColor = new Color(1f, 0.5f, 0.1f);

    [Header("Checkpoint")]
    [SerializeField] private string campfireId = "campfire_01";

    [Networked, OnChangedRender(nameof(OnIsLitChanged))]
    private NetworkBool NetIsLit { get; set; }

    private GameObject _fireInstance;
    private bool       _isSpawned;
    private bool       _isLitLocally;

    public float InteractionRadius => interactionRadius;

    // returns _isLitLocally when offline so non-networked scenes work
    public bool IsLit => _isSpawned ? NetIsLit : _isLitLocally;

    public override void Spawned()
    {
        _isSpawned = true;

        if (fireLight != null)
        {
            fireLight.color     = fireLightColor;
            fireLight.intensity = 0f;
            fireLight.enabled   = false;
        }

        if (NetIsLit) ShowFire();

        // re-light if this campfire was the saved checkpoint
        if (Object.HasStateAuthority &&
            CheckpointManager.Instance != null &&
            CheckpointManager.Instance.HasCheckpoint &&
            CheckpointManager.Instance.CheckpointCampfireId == campfireId)
        {
            NetIsLit = true;
        }
    }

    /// <summary>Called by PlayerInteraction when the hold completes.</summary>
    public void TryLight(Vector3 playerPosition)
    {
        if (IsLit) return;

        if (_isSpawned)
        {
            RPC_RequestLight(playerPosition);
        }
        else
        {
            // offline path
            _isLitLocally = true;
            ShowFire();
            CheckpointManager.Instance?.SetCheckpoint(playerPosition, campfireId);
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestLight(Vector3 playerPosition)
    {
        if (NetIsLit) return;
        NetIsLit = true;
        CheckpointManager.Instance?.SetCheckpoint(playerPosition, campfireId);
    }

    private void OnIsLitChanged()
    {
        if (NetIsLit) ShowFire();
    }

    private void ShowFire()
    {
        if (_fireInstance == null && firePrefab != null)
            _fireInstance = Instantiate(firePrefab, transform.position, Quaternion.identity, transform);

        if (fireLight != null)
        {
            fireLight.enabled   = true;
            fireLight.intensity = fireLightIntensity;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, interactionRadius);
    }
}
