using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using TMPro;

/// <summary>
/// 遊戲內統一判定後的天氣狀態列舉
/// </summary>
public enum GameWeather
{
    Sunny,
    Cloudy,
    Rainy
}

/// <summary>
/// 戰鬥技能屬性列舉（供倍率計算使用）
/// </summary>
public enum SkillType
{
    Normal,
    Water
}

/// <summary>
/// 階段一：數位孿生天氣資料通道與雙軌 Demo 驗證管理器 (WeatherTwinManager)
/// 負責向中央氣象署 (CWA) API 或本機 StreamingAssets/weather.json 取得氣象資料，
/// 轉換為遊戲天氣狀態與技能屬性倍率，並提供即時 Demo 覆寫機制與英文 UI 更新。
/// </summary>
public class WeatherTwinManager : MonoBehaviour
{
    public static WeatherTwinManager Instance { get; private set; }

    // ==========================================
    // Inspector 可調參數設定
    // ==========================================
    [Header("=== 中央氣象署 (CWA) API 設定 ===")]
    [Tooltip("CWA 開放資料平臺授權碼 (API Key)，若留空將自動改用本機 weather.json")]
    [SerializeField] private string apiKey = "";

    [Tooltip("測站名稱（官方 API 預設為『臺北』，請勿使用簡體或異體字『台北』）")]
    [SerializeField] private string stationName = "臺北";

    [Header("=== 本機測試與輪詢設定 ===")]
    [Tooltip("勾選時改從 Application.streamingAssetsPath + '/weather.json' 讀取本機測試檔")]
    [SerializeField] private bool useLocalFile = false;

    [Tooltip("定時輪詢間隔（秒），預設 300 秒")]
    [SerializeField] private float pollInterval = 300f;

    [Header("=== UI 顯示元件 ===")]
    [Tooltip("畫面頂部常駐天氣顯示文字 (TextMeshProUGUI，僅顯示英文以避免缺字)")]
    [SerializeField] private TextMeshProUGUI weatherStatusText;

    [Header("=== 即時狀態觀察（唯讀參考） ===")]
    [SerializeField] private GameWeather currentWeather = GameWeather.Sunny;
    [SerializeField] private bool isDemoMode = false;
    [SerializeField] private float currentTemperature = 21.3f;
    [SerializeField] private float currentHumidity = 78f;

    // 公開唯讀屬性，供其他戰鬥/環境/音效系統讀取
    public GameWeather CurrentWeather => currentWeather;
    public bool IsDemoMode => isDemoMode;
    public float CurrentTemperature => currentTemperature;
    public float CurrentHumidity => currentHumidity;
    public string CurrentStationEnglish { get; private set; } = "Taipei";
    public string LastObsDateTime { get; private set; } = "";

    /// <summary>
    /// 天氣狀態更新事件（供後續階段的特效、音效、戰鬥系統訂閱）
    /// </summary>
    public event Action<GameWeather> OnWeatherUpdated;

    private Coroutine pollCoroutine;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }
    }

    private void Start()
    {
        // 啟動定時氣象輪詢協程
        pollCoroutine = StartCoroutine(WeatherPollingRoutine());
    }

    private void OnDestroy()
    {
        if (pollCoroutine != null)
        {
            StopCoroutine(pollCoroutine);
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ==========================================
    // 定時輪詢與手動刷新
    // ==========================================
    private IEnumerator WeatherPollingRoutine()
    {
        while (true)
        {
            // 若處於 Demo 覆寫模式，暫停背景輪詢覆蓋畫面，保留展示狀態
            if (!isDemoMode)
            {
                yield return StartCoroutine(FetchWeatherRoutine());
            }

            yield return new WaitForSeconds(Mathf.Max(5f, pollInterval));
        }
    }

    /// <summary>
    /// 在 Inspector 右鍵點選元件標題選擇 "Refresh Now" 可立即手動刷新
    /// </summary>
    [ContextMenu("Refresh Now")]
    public void RefreshNow()
    {
        isDemoMode = false;
        TriggerImmediateFetch();
    }

    // ==========================================
    // 核心資料擷取流程 (CWA API + 本機備案)
    // ==========================================
    /// <summary>
    /// 非同步抓取氣象資料（支援 CWA 線上 API 與本機 StreamingAssets/weather.json）
    /// </summary>
    public IEnumerator FetchWeatherRoutine()
    {
        string jsonText = null;
        string localPath = Path.Combine(Application.streamingAssetsPath, "weather.json");

        // 若勾選本機檔案或尚未設定 API Key，直接讀取本機備案
        if (useLocalFile || string.IsNullOrWhiteSpace(apiKey))
        {
            if (string.IsNullOrWhiteSpace(apiKey) && !useLocalFile)
            {
                Debug.LogWarning("[WeatherTwinManager] 未填寫 CWA API Key，自動切換讀取本機 weather.json。");
            }

            yield return StartCoroutine(ReadLocalJsonCoroutine(localPath, result => jsonText = result));
        }
        else
        {
            // 組合 CWA 新版 O-A0003-001 API 網址
            string cleanKey = apiKey.Trim();
            string cleanStation = string.IsNullOrWhiteSpace(stationName) ? "臺北" : stationName.Trim();
            string url = $"https://opendata.cwa.gov.tw/api/v1/rest/datastore/O-A0003-001?Authorization={UnityWebRequest.EscapeURL(cleanKey)}&StationName={UnityWebRequest.EscapeURL(cleanStation)}";

            Debug.Log($"[WeatherTwinManager] 正在向中央氣象署請求即時天氣... (測站: {cleanStation})");

            using (UnityWebRequest webReq = UnityWebRequest.Get(url))
            {
                webReq.timeout = 10;
                yield return webReq.SendWebRequest();

                if (webReq.result == UnityWebRequest.Result.Success)
                {
                    jsonText = webReq.downloadHandler.text;
                }
                else
                {
                    Debug.LogError($"[WeatherTwinManager] CWA API 請求失敗: {webReq.error}，自動切換至本機 weather.json 備案。");
                    yield return StartCoroutine(ReadLocalJsonCoroutine(localPath, result => jsonText = result));
                }
            }
        }

        // 解析 JSON 並更新天氣狀態
        if (!string.IsNullOrEmpty(jsonText))
        {
            ParseAndApplyWeatherJson(jsonText);
        }
        else
        {
            Debug.LogWarning("[WeatherTwinManager] 未能取得有效天氣 JSON 資料，維持目前狀態並更新 UI。");
            ApplyWeatherState(currentWeather, currentTemperature, currentHumidity, CurrentStationEnglish);
        }
    }

    private IEnumerator ReadLocalJsonCoroutine(string localPath, Action<string> onComplete)
    {
        if (File.Exists(localPath))
        {
            onComplete?.Invoke(File.ReadAllText(localPath));
            yield break;
        }

        // 支援 Android / WebGL 等須透過 UnityWebRequest 讀取 StreamingAssets 的平台
        using (UnityWebRequest req = UnityWebRequest.Get(localPath))
        {
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.Success)
            {
                onComplete?.Invoke(req.downloadHandler.text);
            }
            else
            {
                Debug.LogError($"[WeatherTwinManager] 無法讀取本機測試檔 ({localPath}): {req.error}");
                onComplete?.Invoke(null);
            }
        }
    }

    private void LoadLocalFileInEditor()
    {
        string localPath = Path.Combine(Application.streamingAssetsPath, "weather.json");
        if (File.Exists(localPath))
        {
            string json = File.ReadAllText(localPath);
            ParseAndApplyWeatherJson(json);
            Debug.Log("[WeatherTwinManager] Editor 模式已同步讀取本機 weather.json 並更新 UI。");
        }
        else
        {
            Debug.LogError($"[WeatherTwinManager] 找不到本機檔案: {localPath}");
        }
    }

    // ==========================================
    // JSON 解析與天氣狀態判定
    // ==========================================
    private void ParseAndApplyWeatherJson(string json)
    {
        try
        {
            CwaResponse response = JsonUtility.FromJson<CwaResponse>(json);

            if (response != null &&
                response.records != null &&
                response.records.Station != null &&
                response.records.Station.Count > 0)
            {
                Station station = response.records.Station[0];
                string rawWeather = station.WeatherElement != null ? station.WeatherElement.Weather : "";
                float temp = station.WeatherElement != null ? station.WeatherElement.AirTemperature : 0f;
                float humidity = station.WeatherElement != null ? station.WeatherElement.RelativeHumidity : 0f;

                LastObsDateTime = station.ObsTime != null ? station.ObsTime.DateTime : "";
                string stationEng = ConvertStationToEnglish(station.StationName);
                GameWeather mappedWeather = MapRawWeatherToGameWeather(rawWeather);

                ApplyWeatherState(mappedWeather, temp, humidity, stationEng);
            }
            else
            {
                Debug.LogError("[WeatherTwinManager] JSON 解析完成，但 records.Station 為空或格式不符！");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[WeatherTwinManager] JSON 解析發生例外: {ex.Message}");
        }
    }

    /// <summary>
    /// 將 CWA 中文天氣現象映射為遊戲天氣列舉
    /// 包含「雨」-> Rainy；包含「陰」或「雲」-> Cloudy；其餘（含「晴」）-> Sunny
    /// </summary>
    private GameWeather MapRawWeatherToGameWeather(string rawWeather)
    {
        if (string.IsNullOrEmpty(rawWeather))
        {
            return GameWeather.Sunny;
        }

        if (rawWeather.Contains("雨"))
        {
            return GameWeather.Rainy;
        }

        if (rawWeather.Contains("陰") || rawWeather.Contains("雲"))
        {
            return GameWeather.Cloudy;
        }

        return GameWeather.Sunny;
    }

    // ==========================================
    // 技能倍率查詢（供戰鬥系統呼叫）
    // ==========================================
    /// <summary>
    /// 依據當前天氣狀態回傳對應技能類型的傷害倍率
    /// - Rainy : Water = 1.5f, Normal = 1.0f
    /// - Cloudy: Normal = 1.5f, Water = 1.0f
    /// - Sunny : 雙方皆為 1.0f
    /// </summary>
    public float GetSkillMultiplier(SkillType skillType)
    {
        switch (currentWeather)
        {
            case GameWeather.Rainy:
                return skillType == SkillType.Water ? 1.5f : 1.0f;

            case GameWeather.Cloudy:
                return skillType == SkillType.Normal ? 1.5f : 1.0f;

            case GameWeather.Sunny:
            default:
                return 1.0f;
        }
    }

    // ==========================================
    // 畫面即時 Demo 覆寫機制（供 UI 按鈕綁定）
    // ==========================================
    /// <summary>
    /// 關閉 Demo 模式，重新向 API 或本機 JSON 抓取真實氣象資料
    /// </summary>
    public void SetDemoModeOff()
    {
        isDemoMode = false;
        Debug.Log("[WeatherTwinManager] 關閉 Demo 模式，重新抓取真實/本機氣象資料...");
        TriggerImmediateFetch();
    }

    private void TriggerImmediateFetch()
    {
        if (Application.isPlaying)
        {
            StartCoroutine(FetchWeatherRoutine());
        }
        else
        {
            LoadLocalFileInEditor();
        }
    }

    /// <summary>
    /// 強制鎖定為 Rainy 模式（Water x1.5）
    /// </summary>
    public void SetDemoRainy()
    {
        isDemoMode = true;
        ApplyWeatherState(GameWeather.Rainy, currentTemperature, currentHumidity, CurrentStationEnglish);
    }

    /// <summary>
    /// 強制鎖定為 Cloudy 模式（Normal x1.5）
    /// </summary>
    public void SetDemoCloudy()
    {
        isDemoMode = true;
        ApplyWeatherState(GameWeather.Cloudy, currentTemperature, currentHumidity, CurrentStationEnglish);
    }

    /// <summary>
    /// 強制鎖定為 Sunny 模式（Normal/Water 皆 x1.0）
    /// </summary>
    public void SetDemoSunny()
    {
        isDemoMode = true;
        ApplyWeatherState(GameWeather.Sunny, currentTemperature, currentHumidity, CurrentStationEnglish);
    }

    // ==========================================
    // 狀態套用與 UI 英文格式化更新
    // ==========================================
    private void ApplyWeatherState(GameWeather weather, float temperature, float humidity, string stationEnglish)
    {
        currentWeather = weather;
        currentTemperature = temperature;
        currentHumidity = humidity;
        CurrentStationEnglish = string.IsNullOrEmpty(stationEnglish) ? "Taipei" : stationEnglish;

        UpdateWeatherUI();
        OnWeatherUpdated?.Invoke(currentWeather);

        Debug.Log($"[WeatherTwinManager] 天氣更新 => 測站: {CurrentStationEnglish} | 天氣: {currentWeather} | " +
                  $"Demo: {isDemoMode} | Water x{GetSkillMultiplier(SkillType.Water):0.0}, Normal x{GetSkillMultiplier(SkillType.Normal):0.0}");
    }

    /// <summary>
    /// 更新畫面頂部 TextMeshProUGUI 文字與顏色（嚴格使用純英文以避免缺字方塊）
    /// </summary>
    private void UpdateWeatherUI()
    {
        if (weatherStatusText == null)
        {
            return;
        }

        string weatherLabel;
        string buffTag;
        Color targetColor;

        switch (currentWeather)
        {
            case GameWeather.Rainy:
                weatherLabel = "Rainy";
                buffTag = "[BUFF] Water Skill x1.5";
                targetColor = Color.cyan;
                break;

            case GameWeather.Cloudy:
                weatherLabel = "Cloudy";
                buffTag = "[BUFF] Normal Skill x1.5";
                targetColor = new Color(0.8f, 0.8f, 0.8f);
                break;

            case GameWeather.Sunny:
            default:
                weatherLabel = "Sunny";
                buffTag = "[NORMAL] All Skills x1.0";
                targetColor = new Color(1f, 0.95f, 0.7f);
                break;
        }

        string modeTag = isDemoMode ? " [DEMO]" : "";
        weatherStatusText.color = targetColor;
        weatherStatusText.text =
            $"Station: {CurrentStationEnglish}{modeTag} | Weather: {weatherLabel} | Temp: {currentTemperature:F1}C | {buffTag}";
    }

    /// <summary>
    /// 將中文測站名稱轉為純英文，避免 TextMeshPro 預設字型缺字
    /// </summary>
    private static string ConvertStationToEnglish(string cwaStation)
    {
        if (string.IsNullOrEmpty(cwaStation)) return "Taipei";

        if (cwaStation.Contains("臺北") || cwaStation.Contains("台北")) return "Taipei";
        if (cwaStation.Contains("新北")) return "New Taipei";
        if (cwaStation.Contains("桃園")) return "Taoyuan";
        if (cwaStation.Contains("臺中") || cwaStation.Contains("台中")) return "Taichung";
        if (cwaStation.Contains("臺南") || cwaStation.Contains("台南")) return "Tainan";
        if (cwaStation.Contains("高雄")) return "Kaohsiung";
        if (cwaStation.Contains("花蓮")) return "Hualien";
        if (cwaStation.Contains("基隆")) return "Keelung";
        if (cwaStation.Contains("新竹")) return "Hsinchu";
        if (cwaStation.Contains("宜蘭")) return "Yilan";

        return "Taipei";
    }
}
