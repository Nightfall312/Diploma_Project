using Fusion;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ReviveProgressUI : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Root panel to activate/deactivate.")]
    [SerializeField] GameObject promptRoot;

    [Tooltip("Radial fill Image — Image Type: Filled, Fill Method: Radial 360.")]
    [SerializeField] Image progressRing;

    [Tooltip("Optional text label. May be null.")]
    [SerializeField] TMP_Text label;

    [Header("Colors")]
    [SerializeField] Color emptyColor = new Color(1f, 0.2f, 0.2f, 1f);
    [SerializeField] Color fullColor  = new Color(0.2f, 1f, 0.4f, 1f);

    [Header("Labels")]
    [SerializeField] string beingRevivedText = "Being Revived...";
    [SerializeField] string revivingText     = "Reviving...";

    void Awake()
    {
        SetVisible(false, 0f);
    }

    void Update()
    {
        // show progress when local player is being revived
        PlayerReviveController localCtrl = GetLocalReviveController();
        if (localCtrl != null
            && localCtrl.TryGetState(out PlayerReviveState localState)
            && localCtrl.TryGetReviveProgress(out float localProgress)
            && localState == PlayerReviveState.Reviving)
        {
            ShowProgress(localProgress, beingRevivedText);
            return;
        }

        // show progress when local player is reviving someone else
        PlayerReviveController targetCtrl = FindReviveTargetForLocalPlayer();
        if (targetCtrl != null && targetCtrl.TryGetReviveProgress(out float targetProgress))
        {
            ShowProgress(targetProgress, revivingText);
            return;
        }

        SetVisible(false, 0f);
    }

    void ShowProgress(float progress, string labelText)
    {
        SetVisible(true, progress);
        if (label != null) label.text = labelText;
    }

    void SetVisible(bool visible, float progress)
    {
        if (promptRoot != null)
            promptRoot.SetActive(visible);

        if (progressRing != null)
        {
            progressRing.fillAmount = progress;
            progressRing.color      = Color.Lerp(emptyColor, fullColor, progress);
        }
    }

    static PlayerReviveController GetLocalReviveController()
    {
        if (NetworkPlayer.Local == null) return null;
        return NetworkPlayer.Local.GetComponent<PlayerReviveController>();
    }

    // finds the player the local player is currently reviving
    static PlayerReviveController FindReviveTargetForLocalPlayer()
    {
        if (NetworkPlayer.Local == null) return null;

        foreach (NetworkPlayer player in NetworkPlayer.AllPlayers)
        {
            if (player == NetworkPlayer.Local) continue;

            PlayerReviveController ctrl = player.GetComponent<PlayerReviveController>();
            if (ctrl == null) continue;
            if (!ctrl.TryGetState(out PlayerReviveState state)) continue;
            if (state != PlayerReviveState.Reviving) continue;

            if (!ctrl.TryGetRevivingPlayer(out PlayerRef revivingPlayer)) continue;
            if (revivingPlayer == NetworkPlayer.Local.Object.InputAuthority)
                return ctrl;
        }

        return null;
    }
}
