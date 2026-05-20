using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerDeathManager : NetworkBehaviour
{
    [Header("Reload Delay")]
    [Tooltip("Seconds to wait after the last player dies before reloading the scene.")]
    [SerializeField] float reloadDelay = 3f;

    [Networked] int   TotalPlayers    { get; set; }
    [Networked] int   DeadPlayers     { get; set; }
    [Networked] float ReloadCountdown { get; set; }

    bool _reloadScheduled;

    public static event System.Action<float> OnAllPlayersDead;

    public static PlayerDeathManager Instance { get; private set; }

    public override void Spawned()
    {
        Instance = this;

        if (Object.HasStateAuthority)
        {
            TotalPlayers    = 0;
            DeadPlayers     = 0;
            ReloadCountdown = -1f;
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (Instance == this)
            Instance = null;
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority) return;

        if (_reloadScheduled)
        {
            ReloadCountdown -= Runner.DeltaTime;
            if (ReloadCountdown <= 0f && Runner != null)
            {
                _reloadScheduled = false;
                ReloadCountdown  = -1f;
                Runner.LoadScene(SceneRef.FromIndex(SceneManager.GetActiveScene().buildIndex));
            }
            return;
        }

        // check if all players are dead
        int activePlayers = 0;
        int totalSpawned  = 0;

        foreach (NetworkPlayer player in NetworkPlayer.AllPlayers)
        {
            totalSpawned++;

            PlayerReviveController revive = player.GetComponent<PlayerReviveController>();
            if (revive != null)
            {
                // TryGetState avoids the Fusion guard exception before Spawned() completes
                bool isSpawned = revive.TryGetState(out PlayerReviveState state);
                if (!isSpawned || state == PlayerReviveState.Active)
                    activePlayers++;
            }
            else
            {
                PlayerHealth health = player.GetComponent<PlayerHealth>();
                if (health == null || health.CurrentHealth > 0f)
                    activePlayers++;
            }
        }

        if (totalSpawned > 0 && activePlayers == 0)
        {
            _reloadScheduled = true;
            ReloadCountdown  = reloadDelay;

            RPC_BroadcastAllDead(reloadDelay);
        }
    }

    /// <summary>Call from the server side when a new player spawns.</summary>
    public void RegisterPlayer()
    {
        if (!Object.HasStateAuthority) return;
        TotalPlayers++;
    }

    /// <summary>Call from the server side when a player disconnects.</summary>
    public void UnregisterPlayer()
    {
        if (!Object.HasStateAuthority) return;
        TotalPlayers = Mathf.Max(0, TotalPlayers - 1);
    }

    /// <summary>Resets counters at the start of a new round.</summary>
    public void ResetRound()
    {
        if (!Object.HasStateAuthority) return;
        DeadPlayers      = 0;
        ReloadCountdown  = -1f;
        _reloadScheduled = false;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    void RPC_BroadcastAllDead(float delay)
    {
        OnAllPlayersDead?.Invoke(delay);
    }
}
