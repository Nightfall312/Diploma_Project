using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CheckpointNotificationUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI notificationText;
    [SerializeField] private Image backgroundPanel;
    [SerializeField] private float displayDuration = 2.5f;
    [SerializeField] private float fadeDuration = 0.4f;

    private Coroutine _activeCoroutine;

    private void Start()
    {
        SetAlpha(0f);

        if (CheckpointManager.Instance != null)
            CheckpointManager.Instance.OnCheckpointSaved += ShowNotification;
    }

    private void OnDestroy()
    {
        if (CheckpointManager.Instance != null)
            CheckpointManager.Instance.OnCheckpointSaved -= ShowNotification;
    }

    private void ShowNotification()
    {
        if (_activeCoroutine != null)
            StopCoroutine(_activeCoroutine);

        _activeCoroutine = StartCoroutine(NotificationRoutine());
    }

    private IEnumerator NotificationRoutine()
    {
        yield return StartCoroutine(FadeTo(1f, fadeDuration));
        yield return new WaitForSeconds(displayDuration);
        yield return StartCoroutine(FadeTo(0f, fadeDuration));
    }

    private IEnumerator FadeTo(float targetAlpha, float duration)
    {
        float startAlpha = notificationText.color.a;
        float elapsed    = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            SetAlpha(Mathf.Lerp(startAlpha, targetAlpha, t));
            yield return null;
        }

        SetAlpha(targetAlpha);
    }

    private void SetAlpha(float alpha)
    {
        if (notificationText != null)
        {
            Color c = notificationText.color;
            c.a = alpha;
            notificationText.color = c;
        }

        if (backgroundPanel != null)
        {
            Color c = backgroundPanel.color;
            c.a = alpha * 0.65f;
            backgroundPanel.color = c;
        }
    }
}
