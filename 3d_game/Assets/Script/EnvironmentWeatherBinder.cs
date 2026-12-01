using System;
using UnityEngine;

/// <summary>
/// 階段五：現實掃描場地的天氣視覺連動器 (EnvironmentWeatherBinder)
/// 低耦合訂閱 WeatherTwinManager 的即時天氣狀態（Sunny / Cloudy / Rainy），
/// 自動平滑調整場景主光源顏色與強度、霧氣顏色與雨滴粒子特效，讓虛擬場地同步真實世界氣象。
/// </summary>
public class EnvironmentWeatherBinder : MonoBehaviour
{
    [Serializable]
    private struct WeatherAtmosphereProfile
    {
        public Color lightColor;
        public float lightIntensity;
        public Color fogColor;
        public float fogDensity;
        public bool enableRain;
    }

    // ==========================================
    // Inspector 可調參數設定
    // ==========================================
    [Header("=== 天氣資料與環境元件引用（留空將自動搜尋） ===")]
    [Tooltip("數位孿生天氣管理器")]
    [SerializeField] private WeatherTwinManager weatherManager;

    [Tooltip("場景主光源 (Directional Light)")]
    [SerializeField] private Light mainDirectionalLight;

    [Tooltip("場景上方的雨滴粒子系統 (ParticleSystem)")]
    [SerializeField] private ParticleSystem rainParticleSystem;

    [Header("=== 環境氛圍過渡與霧氣控制 ===")]
    [Tooltip("是否同步修改 RenderSettings.fog 顏色與濃度")]
    [SerializeField] private bool controlSceneFog = true;

    [Tooltip("燈光與霧氣顏色平滑過渡速度（設為 0 表示立即切換）")]
    [SerializeField] private float transitionSpeed = 3f;

    [Header("=== 各天氣環境視覺參數（預設符合數位孿生規範） ===")]
    [SerializeField] private WeatherAtmosphereProfile sunnyProfile = new WeatherAtmosphereProfile
    {
        lightColor = new Color(1f, 0.96f, 0.86f),
        lightIntensity = 1.2f,
        fogColor = new Color(0.95f, 0.92f, 0.85f),
        fogDensity = 0.004f,
        enableRain = false
    };

    [SerializeField] private WeatherAtmosphereProfile cloudyProfile = new WeatherAtmosphereProfile
    {
        lightColor = new Color(0.75f, 0.78f, 0.82f),
        lightIntensity = 0.7f,
        fogColor = new Color(0.72f, 0.74f, 0.78f),
        fogDensity = 0.008f,
        enableRain = false
    };

    [SerializeField] private WeatherAtmosphereProfile rainyProfile = new WeatherAtmosphereProfile
    {
        lightColor = new Color(0.45f, 0.55f, 0.70f),
        lightIntensity = 0.5f,
        fogColor = new Color(0.32f, 0.38f, 0.48f),
        fogDensity = 0.015f,
        enableRain = true
    };

    private WeatherAtmosphereProfile targetProfile;
    private bool hasTargetProfile = false;

    private void Start()
    {
        if (weatherManager == null)
        {
            weatherManager = WeatherTwinManager.Instance ?? FindFirstObjectByType<WeatherTwinManager>();
        }

        if (mainDirectionalLight == null)
        {
            mainDirectionalLight = FindMainDirectionalLight();
        }

        if (weatherManager != null)
        {
            weatherManager.OnWeatherUpdated += HandleWeatherUpdated;
            ApplyWeatherVisuals(weatherManager.CurrentWeather, immediate: true);
        }
        else
        {
            Debug.LogWarning("[EnvironmentWeatherBinder] 找不到 WeatherTwinManager，先套用預設 Sunny 環境。");
            ApplyWeatherVisuals(GameWeather.Sunny, immediate: true);
        }
    }

    private void Update()
    {
        if (!hasTargetProfile || transitionSpeed <= 0f)
        {
            return;
        }

        float t = Time.deltaTime * transitionSpeed;

        if (mainDirectionalLight != null)
        {
            mainDirectionalLight.color = Color.Lerp(mainDirectionalLight.color, targetProfile.lightColor, t);
            mainDirectionalLight.intensity = Mathf.Lerp(mainDirectionalLight.intensity, targetProfile.lightIntensity, t);
        }

        if (controlSceneFog)
        {
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, targetProfile.fogColor, t);
            RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, targetProfile.fogDensity, t);
        }
    }

    private void OnDestroy()
    {
        if (weatherManager != null)
        {
            weatherManager.OnWeatherUpdated -= HandleWeatherUpdated;
        }
    }

    private void HandleWeatherUpdated(GameWeather newWeather)
    {
        ApplyWeatherVisuals(newWeather, immediate: transitionSpeed <= 0f);
    }

    /// <summary>
    /// 依據指定天氣切換主光源、霧氣與雨滴粒子特效
    /// </summary>
    public void ApplyWeatherVisuals(GameWeather weather, bool immediate = false)
    {
        targetProfile = GetProfile(weather);
        hasTargetProfile = true;

        if (controlSceneFog)
        {
            RenderSettings.fog = true;
        }

        if (immediate)
        {
            if (mainDirectionalLight != null)
            {
                mainDirectionalLight.color = targetProfile.lightColor;
                mainDirectionalLight.intensity = targetProfile.lightIntensity;
            }

            if (controlSceneFog)
            {
                RenderSettings.fogColor = targetProfile.fogColor;
                RenderSettings.fogDensity = targetProfile.fogDensity;
            }
        }

        UpdateRainParticles(targetProfile.enableRain);

        Debug.Log($"[EnvironmentWeatherBinder] 環境視覺同步完成 => 天氣: {weather} | 光源強度: {targetProfile.lightIntensity} | 下雨特效: {targetProfile.enableRain}");
    }

    private WeatherAtmosphereProfile GetProfile(GameWeather weather)
    {
        switch (weather)
        {
            case GameWeather.Rainy:
                return rainyProfile;
            case GameWeather.Cloudy:
                return cloudyProfile;
            case GameWeather.Sunny:
            default:
                return sunnyProfile;
        }
    }

    private void UpdateRainParticles(bool shouldRain)
    {
        if (rainParticleSystem == null)
        {
            return;
        }

        if (shouldRain)
        {
            if (!rainParticleSystem.gameObject.activeSelf)
            {
                rainParticleSystem.gameObject.SetActive(true);
            }

            if (!rainParticleSystem.isPlaying)
            {
                rainParticleSystem.Play(true);
            }
        }
        else
        {
            if (rainParticleSystem.isPlaying)
            {
                rainParticleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private static Light FindMainDirectionalLight()
    {
        if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
        {
            return RenderSettings.sun;
        }

        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (Light light in lights)
        {
            if (light.type == LightType.Directional)
            {
                return light;
            }
        }

        return null;
    }

    // ==========================================
    // Inspector 右鍵快速預覽測試
    // ==========================================
    [ContextMenu("Preview Sunny")]
    private void PreviewSunny() => ApplyWeatherVisuals(GameWeather.Sunny, true);

    [ContextMenu("Preview Cloudy")]
    private void PreviewCloudy() => ApplyWeatherVisuals(GameWeather.Cloudy, true);

    [ContextMenu("Preview Rainy")]
    private void PreviewRainy() => ApplyWeatherVisuals(GameWeather.Rainy, true);
}
