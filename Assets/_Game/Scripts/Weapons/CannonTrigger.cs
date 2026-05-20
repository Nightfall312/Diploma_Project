using System.Collections.Generic;
using UnityEngine;

public class CannonTrigger : MonoBehaviour
{
    [Tooltip("Root of the cannon group. All Shooting components on it and its children will be started.")]
    public Shooting Cannon;

    [Tooltip("Seconds a collider must wait before it can re-trigger the cannon. " +
             "Prevents players from bouncing on the trigger zone to fire infinitely.")]
    [SerializeField] float triggerCooldown = 3f;

    private Shooting[] _allCannons;
    private bool       _fired;

    private readonly Dictionary<int, float> _cooldownMap = new Dictionary<int, float>();

    private void Awake()
    {
        if (Cannon != null)
            _allCannons = Cannon.GetComponentsInChildren<Shooting>(includeInactive: true);
        else
            _allCannons = GetComponentsInChildren<Shooting>(includeInactive: true);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_fired) return;
        if (_allCannons == null || _allCannons.Length == 0) return;

        int id = other.GetInstanceID();

        if (_cooldownMap.TryGetValue(id, out float lastTime) &&
            Time.time - lastTime < triggerCooldown)
            return;

        _cooldownMap[id] = Time.time;
        _fired           = true;

        foreach (Shooting s in _allCannons)
            s.StartShooting();
    }
}
