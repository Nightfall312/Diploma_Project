using UnityEngine;
using UnityEngine.UI;

// show progress while holding interaction
public class InteractionProgressUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject promptRoot;
    [SerializeField] private Image progressRing;
    [SerializeField] private Image promptIcon;

    [Header("Colors")]
    [SerializeField] private Color idleColor   = new Color(1f, 1f, 1f, 0.4f);
    [SerializeField] private Color activeColor = new Color(1f, 0.6f, 0.1f, 1f);

    private PlayerInteraction _playerInteraction;

    private void Update()
    {
        // lazily resolve the local PlayerInteraction
        if (_playerInteraction == null)
            _playerInteraction = PlayerInteraction.LocalInstance;

        bool show = _playerInteraction != null && _playerInteraction.IsNearInteractable;

        if (promptRoot != null)
            promptRoot.SetActive(show);

        if (!show) return;

        float progress = _playerInteraction.HoldProgress;

        if (progressRing != null)
        {
            progressRing.fillAmount = progress;
            progressRing.color      = Color.Lerp(idleColor, activeColor, progress);
        }

        if (promptIcon != null)
            promptIcon.color = Color.Lerp(idleColor, activeColor, progress);
    }
}
