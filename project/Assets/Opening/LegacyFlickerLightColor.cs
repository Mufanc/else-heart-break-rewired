using UnityEngine;

[RequireComponent(typeof(Light))]
public sealed class LegacyFlickerLightColor : MonoBehaviour
{
    private Light source;
    private Color authoredColor;
    private Color linearColor;
    private float lastIntensity = float.NaN;

    private void Awake()
    {
        source = GetComponent<Light>();
        authoredColor = source.color;
        linearColor = authoredColor.linear;
    }

    private void LateUpdate()
    {
        float intensity = source.intensity;

        if (intensity == lastIntensity) return;

        lastIntensity = intensity;

        if (intensity == 0)
        {
            source.color = authoredColor;

            return;
        }

        // Unity 4 linearizes the light color before multiplying by twice the intensity.
        // Unity 6 in legacy intensity mode linearizes after multiplying color and intensity.
        float scale = 2 * intensity;
        source.color = new Color(
            Mathf.LinearToGammaSpace(linearColor.r * scale) / intensity,
            Mathf.LinearToGammaSpace(linearColor.g * scale) / intensity,
            Mathf.LinearToGammaSpace(linearColor.b * scale) / intensity,
            authoredColor.a);
    }
}
