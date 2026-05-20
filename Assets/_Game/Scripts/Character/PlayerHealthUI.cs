using UnityEngine;
using UnityEngine.UI;

public class PlayerHealthUI : MonoBehaviour
{
    [SerializeField] Slider healthSlider;
    [SerializeField] Image fillImage;

    [Header("Colors")]
    [SerializeField] Color fullHealthColor = Color.green;
    [SerializeField] Color lowHealthColor  = Color.red;

    [Header("Smooth Fill")]
    [Tooltip("How fast the slider visually catches up to the true value. Set to 0 for instant.")]
    [SerializeField] float smoothSpeed = 8f;

    float _targetFraction = 1f;

    void OnEnable()
    {
        PlayerHealth.OnHealthFractionChanged += SetTargetFraction;
    }

    void OnDisable()
    {
        PlayerHealth.OnHealthFractionChanged -= SetTargetFraction;
    }

    void Update()
    {
        if (healthSlider == null) return;

        float current = smoothSpeed > 0f
            ? Mathf.Lerp(healthSlider.value, _targetFraction, Time.deltaTime * smoothSpeed)
            : _targetFraction;

        healthSlider.value = current;

        if (fillImage != null)
            fillImage.color = Color.Lerp(lowHealthColor, fullHealthColor, current);
    }

    void SetTargetFraction(float fraction)
    {
        _targetFraction = fraction;
    }
}
