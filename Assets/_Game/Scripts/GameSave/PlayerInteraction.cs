using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInteraction : MonoBehaviour
{
    public static PlayerInteraction LocalInstance { get; private set; }

    [SerializeField] private float turnSpeed    = 5f;
    [SerializeField] private float holdDuration = 3f;

    private bool     _isLocal;
    private CampFire _nearbyFire;
    private float    _holdTimer;

    // locked by instance ID after TryLight so the UI doesn't loop before IsLit propagates
    private readonly HashSet<int> _lockedFireIds = new HashSet<int>();

    private readonly List<CampFire> _allFires    = new List<CampFire>();
    private float       _rescanTimer  = 0f;
    private const float RescanInterval = 2f;

    public float HoldProgress => _nearbyFire != null
        ? Mathf.Clamp01(_holdTimer / holdDuration)
        : 0f;

    public bool IsNearInteractable => _nearbyFire != null;

    /// <summary>Called by NetworkPlayer on the local client only.</summary>
    public void RegisterAsLocal()
    {
        _isLocal      = true;
        LocalInstance = this;
        _rescanTimer  = RescanInterval;
    }

    private void OnDisable()
    {
        if (LocalInstance == this) LocalInstance = null;
    }

    private void Update()
    {
        if (!_isLocal) return;

        _rescanTimer += Time.deltaTime;
        if (_rescanTimer >= RescanInterval)
        {
            _rescanTimer = 0f;
            RefreshFireList();
        }

        UnlockConfirmedFires();
        PickNearbyFire();
        TurnTowardFire();
        TickHold();
    }

    private void RefreshFireList()
    {
        _allFires.Clear();
        _allFires.AddRange(FindObjectsByType<CampFire>(FindObjectsSortMode.None));
    }

    private void UnlockConfirmedFires()
    {
        if (_lockedFireIds.Count == 0) return;

        var toRemove = new List<int>();
        foreach (CampFire fire in _allFires)
        {
            if (fire != null && fire.IsLit && _lockedFireIds.Contains(fire.GetInstanceID()))
                toRemove.Add(fire.GetInstanceID());
        }
        foreach (int id in toRemove)
            _lockedFireIds.Remove(id);
    }

    private void PickNearbyFire()
    {
        _nearbyFire = null;
        float closest = float.MaxValue;

        foreach (CampFire fire in _allFires)
        {
            if (fire == null) continue;
            if (fire.IsLit) continue;
            if (_lockedFireIds.Contains(fire.GetInstanceID())) continue;

            float dist = Vector3.Distance(transform.position, fire.transform.position);
            if (dist <= fire.InteractionRadius && dist < closest)
            {
                closest     = dist;
                _nearbyFire = fire;
            }
        }

        if (_nearbyFire == null)
            _holdTimer = 0f;
    }

    private void TurnTowardFire()
    {
        if (_nearbyFire == null) return;
        Vector3 dir = _nearbyFire.transform.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.Slerp(
            transform.rotation,
            Quaternion.LookRotation(dir),
            Time.deltaTime * turnSpeed);
    }

    private void TickHold()
    {
        if (_nearbyFire == null) return;

        bool holding = Keyboard.current != null && Keyboard.current.eKey.isPressed;

        if (holding)
        {
            _holdTimer += Time.deltaTime;

            if (_holdTimer >= holdDuration)
            {
                _lockedFireIds.Add(_nearbyFire.GetInstanceID());
                _nearbyFire.TryLight(transform.position);

                _nearbyFire = null;
                _holdTimer  = 0f;
            }
        }
        else
        {
            _holdTimer = 0f;
        }
    }
}
