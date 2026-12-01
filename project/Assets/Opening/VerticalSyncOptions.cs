using UnityEngine;
using UnityEngine.UI;

public sealed class VerticalSyncOptions : MonoBehaviour
{
    private const string Preference = "Rewired.VSync";

    private static bool Enabled => PlayerPrefs.GetInt(Preference, 0) != 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        QualitySettings.activeQualityLevelChanged -= OnQualityChanged;
        QualitySettings.activeQualityLevelChanged += OnQualityChanged;
        ApplyPreference();
    }

    private static void OnQualityChanged(int previous, int current) => ApplyPreference();

    private static void ApplyPreference() => QualitySettings.vSyncCount = Enabled ? 1 : 0;

    private void Awake()
    {
        OptionsPanel panel = GetComponent<OptionsPanel>();
        Toggle toggle = Instantiate(panel.shaderToggle, transform);
        var rect = (RectTransform)toggle.transform;
        var previousRow = (RectTransform)panel.invertCameraToggle.transform;
        float rowSpacing = previousRow.anchoredPosition.y - rect.anchoredPosition.y;

        toggle.name = "VerticalSyncToggle";
        rect.anchoredPosition += Vector2.down * rowSpacing;
        toggle.GetComponentInChildren<Text>(true).text = "Vertical Sync";
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.SetIsOnWithoutNotify(Enabled);
        toggle.onValueChanged.AddListener(SetEnabled);
    }

    private static void SetEnabled(bool enabled)
    {
        PlayerPrefs.SetInt(Preference, enabled ? 1 : 0);
        ApplyPreference();
        PlayerPrefs.Save();
    }
}
