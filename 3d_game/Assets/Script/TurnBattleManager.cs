using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 階段四：完整回合制戰鬥狀態機與 UI 互動整合管理器 (TurnBattleManager)
/// 串聯 WeatherTwinManager（即時天氣倍率）、CharacterSelectManager（開局生成）與 BattleUnit（雙系技能演出），
/// 控制完整戰鬥狀態流轉、按鈕防呆鎖定、敵人 50% AI 決策與重新開始機制。
/// </summary>
public class TurnBattleManager : MonoBehaviour
{
    /// <summary>
    /// 階段四完整回合制戰鬥狀態機列舉（定義於類別內以避免與舊版腳本命名衝突）
    /// </summary>
    public enum BattleState
    {
        CharacterSelect,
        BattleStart,
        PlayerTurn,
        PlayerAction,
        EnemyTurn,
        EnemyAction,
        Win,
        Lose
    }

    public static TurnBattleManager Instance { get; private set; }

    // ==========================================
    // Inspector 系統與 UI 綁定設定
    // ==========================================
    [Header("=== 跨階段系統引用（留空將自動搜尋） ===")]
    [Tooltip("開局選角管理器")]
    [SerializeField] private CharacterSelectManager characterSelectManager;

    [Tooltip("數位孿生天氣管理器")]
    [SerializeField] private WeatherTwinManager weatherManager;

    [Header("=== 戰鬥血條與資訊 UI（純英文顯示） ===")]
    [Tooltip("玩家血條 Slider")]
    [SerializeField] private Slider playerHPSlider;

    [Tooltip("敵人血條 Slider")]
    [SerializeField] private Slider enemyHPSlider;

    [Tooltip("玩家名稱與血量文字 (TextMeshProUGUI)")]
    [SerializeField] private TextMeshProUGUI playerHPText;

    [Tooltip("敵人名稱與血量文字 (TextMeshProUGUI)")]
    [SerializeField] private TextMeshProUGUI enemyHPText;

    [Tooltip("中央英文戰報與狀態提示文字框 (TextMeshProUGUI)")]
    [SerializeField] private TextMeshProUGUI battleLogText;

    [Header("=== 玩家技能與重開按鈕 ===")]
    [Tooltip("一般系技能按鈕 (Normal Skill)")]
    [SerializeField] private Button normalSkillButton;

    [Tooltip("水系技能按鈕 (Water Skill)")]
    [SerializeField] private Button waterSkillButton;

    [Tooltip("重新開始按鈕（可選，亦可在 Inspector OnClick 直接綁定 RestartBattle）")]
    [SerializeField] private Button restartButton;

    [Header("=== 狀態觀察（唯讀參考） ===")]
    [SerializeField] private BattleState currentState = BattleState.CharacterSelect;

    public BattleState CurrentState => currentState;
    public BattleUnit PlayerUnit => playerUnit;
    public BattleUnit EnemyUnit => enemyUnit;

    /// <summary>
    /// 戰鬥狀態切換事件（供後續特效/音效或外部系統訂閱）
    /// </summary>
    public event Action<BattleState> OnBattleStateChanged;

    private BattleUnit playerUnit;
    private BattleUnit enemyUnit;
    private Coroutine activeBattleCoroutine;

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
        SetState(BattleState.CharacterSelect);
        SetSkillButtonsInteractable(false);

        if (characterSelectManager == null)
        {
            characterSelectManager = CharacterSelectManager.Instance ?? FindFirstObjectByType<CharacterSelectManager>();
        }

        if (weatherManager == null)
        {
            weatherManager = WeatherTwinManager.Instance ?? FindFirstObjectByType<WeatherTwinManager>();
        }

        if (restartButton != null)
        {
            restartButton.onClick.RemoveListener(RestartBattle);
            restartButton.onClick.AddListener(RestartBattle);
        }

        if (characterSelectManager != null)
        {
            characterSelectManager.OnCharactersSpawned += InitializeBattle;

            // 若選角早於此處 Start 完成，立即補行初始化
            if (characterSelectManager.SpawnedPlayer != null && characterSelectManager.SpawnedEnemy != null)
            {
                InitializeBattle(characterSelectManager.SpawnedPlayer, characterSelectManager.SpawnedEnemy);
            }
        }
        else
        {
            Debug.LogWarning("[TurnBattleManager] 場景中找不到 CharacterSelectManager，等待外部呼叫 InitializeBattle。");
        }
    }

    private void OnDestroy()
    {
        if (characterSelectManager != null)
        {
            characterSelectManager.OnCharactersSpawned -= InitializeBattle;
        }

        if (restartButton != null)
        {
            restartButton.onClick.RemoveListener(RestartBattle);
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    // ==========================================
    // 戰鬥初始化（由選角完成事件自動觸發）
    // ==========================================
    /// <summary>
    /// 接收選角生成的玩家與敵人物件，綁定 BattleUnit 與雙方血條 UI 後開啟戰鬥流程
    /// </summary>
    public void InitializeBattle(GameObject playerObj, GameObject enemyObj)
    {
        if (playerObj == null || enemyObj == null)
        {
            Debug.LogError("[TurnBattleManager] InitializeBattle 失敗：playerObj 或 enemyObj 為 null！");
            return;
        }

        playerUnit = playerObj.GetComponent<BattleUnit>() ?? playerObj.GetComponentInChildren<BattleUnit>();
        enemyUnit = enemyObj.GetComponent<BattleUnit>() ?? enemyObj.GetComponentInChildren<BattleUnit>();

        if (playerUnit == null || enemyUnit == null)
        {
            Debug.LogError("[TurnBattleManager] 生成的角色物件上缺少 BattleUnit 元件！");
            return;
        }

        // 依選角名稱與 UI 血條完成綁定
        string pName = characterSelectManager != null && !string.IsNullOrWhiteSpace(characterSelectManager.SelectedPlayerName)
            ? characterSelectManager.SelectedPlayerName
            : playerUnit.UnitName;
        string eName = characterSelectManager != null && !string.IsNullOrWhiteSpace(characterSelectManager.SelectedEnemyName)
            ? characterSelectManager.SelectedEnemyName
            : enemyUnit.UnitName;

        playerUnit.SetupUnit(pName, playerHPSlider, playerHPText);
        enemyUnit.SetupUnit(eName, enemyHPSlider, enemyHPText);

        if (activeBattleCoroutine != null)
        {
            StopCoroutine(activeBattleCoroutine);
        }

        activeBattleCoroutine = StartCoroutine(BattleStartRoutine());
    }

    private IEnumerator BattleStartRoutine()
    {
        SetState(BattleState.BattleStart);
        SetSkillButtonsInteractable(false);

        UpdateBattleLog($"Battle Start! {playerUnit.UnitName} VS {enemyUnit.UnitName}");
        Debug.Log($"[TurnBattleManager] 戰鬥開始：{playerUnit.UnitName} (HP {playerUnit.MaxHP}) VS {enemyUnit.UnitName} (HP {enemyUnit.MaxHP})");

        yield return new WaitForSeconds(1.2f);
        EnterPlayerTurn();
    }

    // ==========================================
    // 玩家回合與 UI 技能按鈕防呆綁定
    // ==========================================
    private void EnterPlayerTurn()
    {
        SetState(BattleState.PlayerTurn);
        SetSkillButtonsInteractable(true);
        UpdateBattleLog($"Your Turn! Choose Normal or Water Skill for {playerUnit.UnitName}.");
    }

    /// <summary>
    /// 發動一般系技能（供 UI Button OnClick 綁定）
    /// </summary>
    public void OnNormalSkillButton()
    {
        TryStartPlayerAction(SkillType.Normal);
    }

    /// <summary>
    /// 發動水系技能（供 UI Button OnClick 綁定）
    /// </summary>
    public void OnWaterSkillButton()
    {
        TryStartPlayerAction(SkillType.Water);
    }

    private void TryStartPlayerAction(SkillType skillType)
    {
        // 嚴格防呆：僅允許於 PlayerTurn 狀態發動，點擊後立刻鎖定按鈕並轉入 PlayerAction
        if (currentState != BattleState.PlayerTurn)
        {
            return;
        }

        if (playerUnit == null || enemyUnit == null)
        {
            Debug.LogError("[TurnBattleManager] 尚未綁定 playerUnit 或 enemyUnit，無法執行攻擊！");
            return;
        }

        SetSkillButtonsInteractable(false);
        SetState(BattleState.PlayerAction);
        activeBattleCoroutine = StartCoroutine(PlayerActionRoutine(skillType));
    }

    private IEnumerator PlayerActionRoutine(SkillType skillType)
    {
        string prepAction = skillType == SkillType.Water ? "Water Shuriken" : "Normal Tackle";
        UpdateBattleLog($"{playerUnit.UnitName} prepares {prepAction}...");

        yield return StartCoroutine(ExecuteSkillRoutine(playerUnit, enemyUnit, skillType));

        // 檢查敵人是否陣亡
        if (enemyUnit.IsDead || enemyUnit.CurrentHP <= 0)
        {
            EnterBattleResult(isWin: true);
            yield break;
        }

        // 敵人存活則等待 0.8 秒後進入敵人回合
        yield return new WaitForSeconds(0.8f);
        activeBattleCoroutine = StartCoroutine(EnemyTurnRoutine());
    }

    // ==========================================
    // 敵人回合 AI 邏輯
    // ==========================================
    private IEnumerator EnemyTurnRoutine()
    {
        SetState(BattleState.EnemyTurn);
        SetSkillButtonsInteractable(false);

        UpdateBattleLog($"Enemy Turn! {enemyUnit.UnitName} is thinking...");
        yield return new WaitForSeconds(1.0f);

        SetState(BattleState.EnemyAction);

        // 從一般系與水系中隨機挑選一招（50% 機率）
        SkillType chosenSkill = UnityEngine.Random.value < 0.5f ? SkillType.Normal : SkillType.Water;
        string skillLabel = chosenSkill == SkillType.Water ? "Water Shuriken" : "Normal Tackle";
        UpdateBattleLog($"{enemyUnit.UnitName} attacks with {skillLabel}!");

        yield return StartCoroutine(ExecuteSkillRoutine(enemyUnit, playerUnit, chosenSkill));

        // 檢查玩家是否陣亡
        if (playerUnit.IsDead || playerUnit.CurrentHP <= 0)
        {
            EnterBattleResult(isWin: false);
            yield break;
        }

        yield return new WaitForSeconds(0.5f);
        EnterPlayerTurn();
    }

    // ==========================================
    // 共用技能倍率查詢與攻擊執行
    // ==========================================
    private IEnumerator ExecuteSkillRoutine(BattleUnit attacker, BattleUnit defender, SkillType skillType)
    {
        float weatherMultiplier = GetWeatherSkillMultiplier(skillType);

        if (skillType == SkillType.Water)
        {
            yield return StartCoroutine(attacker.ExecuteWaterAttack(defender, weatherMultiplier, UpdateBattleLog));
        }
        else
        {
            yield return StartCoroutine(attacker.ExecuteNormalAttack(defender, weatherMultiplier, UpdateBattleLog));
        }
    }

    private float GetWeatherSkillMultiplier(SkillType skillType)
    {
        if (weatherManager == null)
        {
            weatherManager = WeatherTwinManager.Instance ?? FindFirstObjectByType<WeatherTwinManager>();
        }

        return weatherManager != null ? weatherManager.GetSkillMultiplier(skillType) : 1.0f;
    }

    // ==========================================
    // 勝負結算與重新開始機制
    // ==========================================
    private void EnterBattleResult(bool isWin)
    {
        SetSkillButtonsInteractable(false);

        if (isWin)
        {
            SetState(BattleState.Win);
            UpdateBattleLog($"[VICTORY] {playerUnit.UnitName} defeated {enemyUnit.UnitName}!");
            Debug.Log($"[TurnBattleManager] 戰鬥勝利！{playerUnit.UnitName} 擊敗 {enemyUnit.UnitName}。");
        }
        else
        {
            SetState(BattleState.Lose);
            UpdateBattleLog($"[DEFEAT] {playerUnit.UnitName} was defeated by {enemyUnit.UnitName}...");
            Debug.Log($"[TurnBattleManager] 戰鬥失敗！{playerUnit.UnitName} 已被擊倒。");
        }
    }

    /// <summary>
    /// 重新載入當前場景，方便展示與重複測試不同選角/天氣組合
    /// </summary>
    public void RestartBattle()
    {
        Scene currentScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(currentScene.buildIndex);
    }

    // ==========================================
    // 狀態與 UI 輔助方法
    // ==========================================
    private void SetState(BattleState newState)
    {
        currentState = newState;
        OnBattleStateChanged?.Invoke(currentState);
    }

    private void SetSkillButtonsInteractable(bool interactable)
    {
        if (normalSkillButton != null)
        {
            normalSkillButton.interactable = interactable;
        }

        if (waterSkillButton != null)
        {
            waterSkillButton.interactable = interactable;
        }
    }

    private void UpdateBattleLog(string message)
    {
        if (battleLogText != null)
        {
            battleLogText.text = message;
        }

        Debug.Log($"[BattleLog] {message}");
    }
}
