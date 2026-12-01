using System;
using UnityEngine;

/// <summary>
/// 階段二：開局 3D 雙角色選擇與場地自動對位生成管理器 (CharacterSelectManager)
/// 負責在開局時顯示選角面板並隱藏戰鬥面板，待玩家選擇角色 A 或 B 後，
/// 依序在指定站位生成玩家與對手模型、修正水平 Y 軸朝向，並通知戰鬥系統。
/// </summary>
public class CharacterSelectManager : MonoBehaviour
{
    public static CharacterSelectManager Instance { get; private set; }

    // ==========================================
    // Inspector 可調參數設定
    // ==========================================
    [Header("=== 角色 Prefab 與英文名稱設定 ===")]
    [Tooltip("角色 A 的 3D 模型 Prefab（例如：甲賀忍蛙 forg_bone_Player）")]
    [SerializeField] private GameObject characterAPrefab;

    [Tooltip("角色 B 的 3D 模型 Prefab（例如：對手角色 seven_bone_Player）")]
    [SerializeField] private GameObject characterBPrefab;

    [Tooltip("角色 A 英文顯示名稱（避免 TextMeshPro 中文字型缺字）")]
    [SerializeField] private string characterAName = "Greninja";

    [Tooltip("角色 B 英文顯示名稱（避免 TextMeshPro 中文字型缺字）")]
    [SerializeField] private string characterBName = "Opponent";

    [Header("=== 場地站位座標標記 ===")]
    [Tooltip("玩家方生成座標點")]
    [SerializeField] private Transform playerSpawnPoint;

    [Tooltip("敵人方生成座標點")]
    [SerializeField] private Transform enemySpawnPoint;

    [Header("=== UI 面板切換設定 ===")]
    [Tooltip("開局選角 UI 面板（包含兩顆選角按鈕）")]
    [SerializeField] private GameObject selectUIPanel;

    [Tooltip("戰鬥操作 UI 面板（選角完成前保持隱藏）")]
    [SerializeField] private GameObject battleUIPanel;

    // ==========================================
    // 公開屬性與事件（供後續戰鬥系統訂閱讀取）
    // ==========================================
    /// <summary>
    /// 當前已生成的玩家方角色實例
    /// </summary>
    public GameObject SpawnedPlayer { get; private set; }

    /// <summary>
    /// 當前已生成的敵人方角色實例
    /// </summary>
    public GameObject SpawnedEnemy { get; private set; }

    /// <summary>
    /// 玩家方所選角色的英文名稱
    /// </summary>
    public string SelectedPlayerName { get; private set; } = "";

    /// <summary>
    /// 敵人方角色的英文名稱
    /// </summary>
    public string SelectedEnemyName { get; private set; } = "";

    /// <summary>
    /// 雙角色生成完畢事件：(玩家角色 GameObject, 敵人角色 GameObject)
    /// </summary>
    public event Action<GameObject, GameObject> OnCharactersSpawned;

    private bool hasSelected = false;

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
        // 開局預設狀態：顯示選角面板，隱藏戰鬥面板
        hasSelected = false;
        SetPanelActive(selectUIPanel, true);
        SetPanelActive(battleUIPanel, false);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ==========================================
    // 公開選角按鈕方法（供 Unity UI Button 綁定）
    // ==========================================
    /// <summary>
    /// 選擇角色 A 作為玩家；同時自動生成角色 B 作為對手
    /// </summary>
    public void SelectCharacterA()
    {
        SpawnCharacters(characterAPrefab, characterAName, characterBPrefab, characterBName);
    }

    /// <summary>
    /// 選擇角色 B 作為玩家；同時自動生成角色 A 作為對手
    /// </summary>
    public void SelectCharacterB()
    {
        SpawnCharacters(characterBPrefab, characterBName, characterAPrefab, characterAName);
    }

    /// <summary>
    /// 清除已生成角色並回到開局選角狀態（供重開或測試使用）
    /// </summary>
    public void ResetSelection()
    {
        if (SpawnedPlayer != null)
        {
            Destroy(SpawnedPlayer);
            SpawnedPlayer = null;
        }

        if (SpawnedEnemy != null)
        {
            Destroy(SpawnedEnemy);
            SpawnedEnemy = null;
        }

        SelectedPlayerName = "";
        SelectedEnemyName = "";
        hasSelected = false;

        SetPanelActive(selectUIPanel, true);
        SetPanelActive(battleUIPanel, false);
    }

    // ==========================================
    // 共用生成與水平朝向修正邏輯
    // ==========================================
    private void SpawnCharacters(GameObject playerPrefab, string playerName, GameObject enemyPrefab, string enemyName)
    {
        if (hasSelected)
        {
            return;
        }

        if (playerPrefab == null || enemyPrefab == null)
        {
            Debug.LogError("[CharacterSelectManager] 請先於 Inspector 指派 characterAPrefab 與 characterBPrefab！");
            return;
        }

        if (playerSpawnPoint == null || enemySpawnPoint == null)
        {
            Debug.LogError("[CharacterSelectManager] 請先於 Inspector 指派 playerSpawnPoint 與 enemySpawnPoint！");
            return;
        }

        hasSelected = true;

        // 1. 生成玩家與敵人角色至對應站位座標
        SpawnedPlayer = Instantiate(playerPrefab, playerSpawnPoint.position, playerSpawnPoint.rotation);
        SpawnedEnemy = Instantiate(enemyPrefab, enemySpawnPoint.position, enemySpawnPoint.rotation);

        SelectedPlayerName = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
        SelectedEnemyName = string.IsNullOrWhiteSpace(enemyName) ? "Enemy" : enemyName.Trim();

        SpawnedPlayer.name = $"{SelectedPlayerName}_Player";
        SpawnedEnemy.name = $"{SelectedEnemyName}_Enemy";

        // 2. 修正水平朝向：僅調整 Y 軸旋轉使雙方水平面對彼此，避免上下傾斜
        FaceTargetHorizontally(SpawnedPlayer.transform, enemySpawnPoint.position);
        FaceTargetHorizontally(SpawnedEnemy.transform, playerSpawnPoint.position);

        // 3. 切換 UI 面板狀態：隱藏選角面板，顯示戰鬥面板
        SetPanelActive(selectUIPanel, false);
        SetPanelActive(battleUIPanel, true);

        Debug.Log($"[CharacterSelectManager] 雙角色生成完成 => 玩家: {SelectedPlayerName} | 對手: {SelectedEnemyName}");

        // 4. 透過事件通知後續戰鬥系統進行初始化
        OnCharactersSpawned?.Invoke(SpawnedPlayer, SpawnedEnemy);
    }

    /// <summary>
    /// 僅沿著 Y 軸旋轉角色，使其在水平面 (XZ) 上面朝目標座標
    /// </summary>
    private static void FaceTargetHorizontally(Transform source, Vector3 targetPosition)
    {
        if (source == null)
        {
            return;
        }

        Vector3 direction = targetPosition - source.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.0001f)
        {
            source.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        }
    }

    private static void SetPanelActive(GameObject panel, bool isActive)
    {
        if (panel != null)
        {
            panel.SetActive(isActive);
        }
    }
}
