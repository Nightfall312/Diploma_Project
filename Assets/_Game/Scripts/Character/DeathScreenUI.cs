using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DeathScreenUI : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] GameObject deathPanel;
    [SerializeField] GameObject allDeadPanel;

    [Header("Text")]
    [SerializeField] TextMeshProUGUI deathLabel;
    [SerializeField] TextMeshProUGUI spectatorLabel;
    [SerializeField] TextMeshProUGUI countdownLabel;

    [Header("Fade")]
    [SerializeField] CanvasGroup deathPanelGroup;
    [Tooltip("How fast the panel fades in on death.")]
    [SerializeField] float fadeInDuration = 0.6f;

    [Header("Spectator Camera")]
    [SerializeField] ThirdPersonCamera thirdPersonCamera;

    void Awake()
    {
        deathPanel?.SetActive(false);
        allDeadPanel?.SetActive(false);
    }

    void OnEnable()
    {
        PlayerHealth.OnLocalPlayerDied              += HandleLocalDeath;
        PlayerDeathManager.OnAllPlayersDead         += HandleAllDead;
        PlayerReviveController.OnPlayerStateChanged += HandlePlayerStateChanged;
    }

    void OnDisable()
    {
        PlayerHealth.OnLocalPlayerDied              -= HandleLocalDeath;
        PlayerDeathManager.OnAllPlayersDead         -= HandleAllDead;
        PlayerReviveController.OnPlayerStateChanged -= HandlePlayerStateChanged;
    }

    void HandleLocalDeath()
    {
        deathPanel?.SetActive(true);
        StartCoroutine(FadeInPanel());
        StartCoroutine(SwitchToSpectator());
    }

    void HandleAllDead(float delay)
    {
        allDeadPanel?.SetActive(true);
        StartCoroutine(RunCountdown(delay));
    }

    void HandlePlayerStateChanged(PlayerReviveController ctrl, PlayerReviveState newState)
    {
        // only care if this is the local player coming back to life
        if (ctrl.Object == null || !ctrl.Object.HasInputAuthority) return;
        if (newState != PlayerReviveState.Active) return;

        deathPanel?.SetActive(false);
        allDeadPanel?.SetActive(false);

        if (deathPanelGroup != null)
            deathPanelGroup.alpha = 0f;

        if (spectatorLabel != null)
            spectatorLabel.gameObject.SetActive(false);

        if (thirdPersonCamera != null && NetworkPlayer.Local != null)
            thirdPersonCamera.SetTarget(NetworkPlayer.Local.transform);
    }

    IEnumerator FadeInPanel()
    {
        if (deathPanelGroup == null) yield break;

        deathPanelGroup.alpha = 0f;
        float elapsed = 0f;

        while (elapsed < fadeInDuration)
        {
            elapsed += Time.deltaTime;
            deathPanelGroup.alpha = Mathf.Clamp01(elapsed / fadeInDuration);
            yield return null;
        }

        deathPanelGroup.alpha = 1f;
    }

    IEnumerator SwitchToSpectator()
    {
        yield return new WaitForSeconds(0.5f);

        Transform spectateTarget = FindSpectateTarget();

        if (spectateTarget != null && thirdPersonCamera != null)
        {
            thirdPersonCamera.SetTarget(spectateTarget);

            if (spectatorLabel != null)
                spectatorLabel.gameObject.SetActive(true);
        }
    }

    IEnumerator RunCountdown(float total)
    {
        float remaining = total;

        while (remaining > 0f)
        {
            if (countdownLabel != null)
                countdownLabel.text = $"Respawning in {Mathf.CeilToInt(remaining)}…";

            yield return null;
            remaining -= Time.deltaTime;
        }

        if (countdownLabel != null)
            countdownLabel.text = "Respawning…";
    }

    // picks the nearest alive player to spectate
    Transform FindSpectateTarget()
    {
        NetworkPlayer[] allPlayers = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
        NetworkPlayer local = NetworkPlayer.Local;

        Transform best = null;
        float bestDist = float.MaxValue;

        foreach (NetworkPlayer p in allPlayers)
        {
            if (p == local) continue;

            PlayerHealth ph = p.GetComponent<PlayerHealth>();
            if (ph != null && ph.CurrentHealth <= 0f) continue;

            float dist = local != null
                ? Vector3.Distance(local.transform.position, p.transform.position)
                : 0f;

            if (dist < bestDist)
            {
                bestDist = dist;
                best = p.transform;
            }
        }

        // fall back to any other player if everyone is dead
        if (best == null)
        {
            foreach (NetworkPlayer p in allPlayers)
            {
                if (p != local)
                {
                    best = p.transform;
                    break;
                }
            }
        }

        return best;
    }
}
