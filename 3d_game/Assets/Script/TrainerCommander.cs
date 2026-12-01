using UnityEngine;

/// <summary>
/// 階段五：訓練家本尊站位與指揮動畫連動 (TrainerCommander)
/// 在玩家側後方的 trainerSpawnPoint 生成訓練家本尊 3D 模型，
/// 並低耦合監聽 TurnBattleManager 戰鬥狀態：每當玩家發動攻擊（進入 PlayerAction），
/// 自動觸發訓練家模型的指揮手勢動畫（Command 或 Wave）。
/// </summary>
public class TrainerCommander : MonoBehaviour
{
    // ==========================================
    // Inspector 可調參數設定
    // ==========================================
    [Header("=== 訓練家本尊模型與站位設定 ===")]
    [Tooltip("訓練家本尊 3D 模型 Prefab（需包含 Animator 元件）")]
    [SerializeField] private GameObject trainerPrefab;

    [Tooltip("訓練家站位座標點（建議設於玩家角色側後方）")]
    [SerializeField] private Transform trainerSpawnPoint;

    [Tooltip("訓練家水平面朝目標（建議拖入 EnemySpawnPoint，留空則依站位旋轉）")]
    [SerializeField] private Transform lookAtTarget;

    [Header("=== 戰鬥狀態監聽與動畫設定 ===")]
    [Tooltip("回合制戰鬥管理器（留空將自動搜尋）")]
    [SerializeField] private TurnBattleManager battleManager;

    [Tooltip("主要指揮手勢 Animator Trigger 名稱")]
    [SerializeField] private string commandTriggerName = "Command";

    [Tooltip("備援指揮手勢 Animator Trigger 名稱（當 Animator 僅設定 Wave 時自動使用）")]
    [SerializeField] private string fallbackTriggerName = "Wave";

    [Tooltip("若未透過 Prefab 生成，可直接指定場上既有的訓練家 Animator")]
    [SerializeField] private Animator trainerAnimator;

    public GameObject SpawnedTrainer { get; private set; }

    private void Start()
    {
        SpawnTrainerModel();

        if (battleManager == null)
        {
            battleManager = TurnBattleManager.Instance ?? FindFirstObjectByType<TurnBattleManager>();
        }

        if (battleManager != null)
        {
            battleManager.OnBattleStateChanged += HandleBattleStateChanged;
        }
        else
        {
            Debug.LogWarning("[TrainerCommander] 找不到 TurnBattleManager，無法自動監聽玩家攻擊指揮動畫。");
        }
    }

    private void OnDestroy()
    {
        if (battleManager != null)
        {
            battleManager.OnBattleStateChanged -= HandleBattleStateChanged;
        }
    }

    /// <summary>
    /// 在 trainerSpawnPoint 生成訓練家本尊模型並修正朝向與 RootMotion
    /// </summary>
    private void SpawnTrainerModel()
    {
        if (trainerPrefab != null && trainerSpawnPoint != null)
        {
            SpawnedTrainer = Instantiate(trainerPrefab, trainerSpawnPoint.position, trainerSpawnPoint.rotation);
            SpawnedTrainer.name = "Trainer_Commander";

            if (lookAtTarget != null)
            {
                FaceTargetHorizontally(SpawnedTrainer.transform, lookAtTarget.position);
            }

            trainerAnimator = SpawnedTrainer.GetComponentInChildren<Animator>();
        }
        else if (trainerAnimator != null && lookAtTarget != null)
        {
            FaceTargetHorizontally(trainerAnimator.transform, lookAtTarget.position);
        }

        // 遵循專案規範：強制關閉 Root Motion 避免站位偏移
        if (trainerAnimator != null)
        {
            trainerAnimator.applyRootMotion = false;
        }
    }

    private void HandleBattleStateChanged(TurnBattleManager.BattleState newState)
    {
        // 每當玩家按下技能按鈕並進入 PlayerAction 時，觸發訓練家指揮手勢
        if (newState == TurnBattleManager.BattleState.PlayerAction)
        {
            TriggerCommandAnimation();
        }
    }

    /// <summary>
    /// 觸發訓練家指揮動畫（優先 Command，若無則嘗試 Wave）
    /// </summary>
    [ContextMenu("Test Command Animation")]
    public void TriggerCommandAnimation()
    {
        if (trainerAnimator == null)
        {
            return;
        }

        if (TrySetTrigger(trainerAnimator, commandTriggerName))
        {
            return;
        }

        if (!TrySetTrigger(trainerAnimator, fallbackTriggerName))
        {
            Debug.LogWarning($"[TrainerCommander] 訓練家 Animator 缺少 '{commandTriggerName}' 與 '{fallbackTriggerName}' Trigger 參數。");
        }
    }

    private static bool TrySetTrigger(Animator anim, string triggerName)
    {
        if (anim == null || string.IsNullOrWhiteSpace(triggerName))
        {
            return false;
        }

        foreach (AnimatorControllerParameter param in anim.parameters)
        {
            if (param.name == triggerName && param.type == AnimatorControllerParameterType.Trigger)
            {
                anim.SetTrigger(triggerName);
                return true;
            }
        }

        return false;
    }

    private static void FaceTargetHorizontally(Transform source, Vector3 targetPosition)
    {
        Vector3 dir = targetPosition - source.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
        {
            source.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
    }
}
