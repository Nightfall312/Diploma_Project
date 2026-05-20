using Fusion;
using UnityEngine;

public enum PlayerReviveState : byte
{
    Active   = 0,
    Dead     = 1,
    Reviving = 2,
}

[RequireComponent(typeof(PlayerHealth))]
public class PlayerReviveController : NetworkBehaviour
{
    [Header("Revive")]
    [Tooltip("Seconds of continuous grab needed to complete a revive.")]
    [SerializeField] float reviveDuration = 2.5f;

    [Tooltip("Health restored when revive completes (0 = keep current HP).")]
    [SerializeField] float reviveHealth = 50f;

    [Header("Recovery")]
    [Tooltip("How fast joint strength returns to full after revive (fraction per second). " +
             "Lower = slower, more floppy stand-up.")]
    [SerializeField] float recoverySpeed = 0.35f;

    [Networked, OnChangedRender(nameof(OnStateChanged))]
    public PlayerReviveState State { get; private set; }

    [Networked, OnChangedRender(nameof(OnProgressChanged))]
    public float ReviveProgress { get; private set; }

    [Networked]
    public PlayerRef RevivingPlayer { get; private set; }

    public static event System.Action<PlayerReviveController, PlayerReviveState> OnPlayerStateChanged;
    public static event System.Action<float> OnLocalReviveProgress;

    PlayerHealth      _health;
    RagdollController _ragdoll;
    Rigidbody         _rootRb;

    bool _isSpawned;

    public bool IsInputEnabled => State == PlayerReviveState.Active;

    // safe accessors — avoid Fusion's guard exception before Spawned() runs
    public bool TryGetState(out PlayerReviveState state)
    {
        if (!_isSpawned) { state = PlayerReviveState.Active; return false; }
        state = State;
        return true;
    }

    public bool TryGetReviveProgress(out float progress)
    {
        if (!_isSpawned) { progress = 0f; return false; }
        progress = ReviveProgress;
        return true;
    }

    public bool TryGetRevivingPlayer(out PlayerRef revivingPlayer)
    {
        if (!_isSpawned) { revivingPlayer = PlayerRef.None; return false; }
        revivingPlayer = RevivingPlayer;
        return true;
    }

    public override void Spawned()
    {
        _health  = GetComponent<PlayerHealth>();
        _ragdoll = GetComponentInChildren<RagdollController>();
        _rootRb  = GetComponent<Rigidbody>();

        if (Object.HasStateAuthority)
        {
            State          = PlayerReviveState.Active;
            ReviveProgress = 0f;
            RevivingPlayer = PlayerRef.None;
        }

        // mark spawned before OnStateChanged so networked properties are safe to read
        _isSpawned = true;
        OnStateChanged();
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority) return;

        switch (State)
        {
            case PlayerReviveState.Active:
                if (_health != null && _health.CurrentHealth <= 0f)
                    TransitionToDead();
                break;

            case PlayerReviveState.Dead:
                PlayerRef grabber = FindGrabbingAlivePlayer();
                if (grabber != PlayerRef.None)
                {
                    RevivingPlayer = grabber;
                    ReviveProgress = 0f;
                    State          = PlayerReviveState.Reviving;
                }
                break;

            case PlayerReviveState.Reviving:
                if (!IsRevivingPlayerStillGrabbing())
                {
                    RevivingPlayer = PlayerRef.None;
                    ReviveProgress = 0f;
                    State          = PlayerReviveState.Dead;
                }
                else
                {
                    ReviveProgress += Runner.DeltaTime / reviveDuration;
                    if (ReviveProgress >= 1f)
                        CompleteRevive();
                }
                break;
        }
    }

    void TransitionToDead()
    {
        State          = PlayerReviveState.Dead;
        ReviveProgress = 0f;
        RevivingPlayer = PlayerRef.None;
    }

    void CompleteRevive()
    {
        if (_health != null)
            _health.ResetHealth();

        RevivingPlayer = PlayerRef.None;
        ReviveProgress = 0f;
        State          = PlayerReviveState.Active;
    }

    // scans alive players to find one whose hand is grabbing our root Rigidbody
    PlayerRef FindGrabbingAlivePlayer()
    {
        foreach (NetworkPlayer player in NetworkPlayer.AllPlayers)
        {
            if (player.Object == Object) continue;

            PlayerReviveController otherRevive = player.GetComponent<PlayerReviveController>();
            if (otherRevive != null && otherRevive.State != PlayerReviveState.Active) continue;

            if (IsPlayerGrabbingUs(player))
                return player.Object.InputAuthority;
        }

        return PlayerRef.None;
    }

    bool IsRevivingPlayerStillGrabbing()
    {
        foreach (NetworkPlayer player in NetworkPlayer.AllPlayers)
        {
            if (player.Object.InputAuthority != RevivingPlayer) continue;

            PlayerReviveController otherRevive = player.GetComponent<PlayerReviveController>();
            if (otherRevive != null && otherRevive.State != PlayerReviveState.Active)
                return false;

            return IsPlayerGrabbingUs(player);
        }

        return false;
    }

    bool IsPlayerGrabbingUs(NetworkPlayer player)
    {
        return (player.LeftHandGrabber  != null && player.LeftHandGrabber.GrabbedRigidbody  == _rootRb)
            || (player.RightHandGrabber != null && player.RightHandGrabber.GrabbedRigidbody == _rootRb);
    }

    void OnStateChanged()
    {
        if (!_isSpawned) return;

        OnPlayerStateChanged?.Invoke(this, State);

        switch (State)
        {
            case PlayerReviveState.Dead:
            case PlayerReviveState.Reviving:
                _ragdoll?.SetCollapsed(true);
                break;

            case PlayerReviveState.Active:
                _ragdoll?.SetCollapsed(false, recoverySpeed);
                break;
        }
    }

    void OnProgressChanged()
    {
        if (Object.HasInputAuthority)
            OnLocalReviveProgress?.Invoke(ReviveProgress);
    }
}
