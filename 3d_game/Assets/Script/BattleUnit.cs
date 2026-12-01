using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 階段三：角色戰鬥單位、Animator 動畫連動與雙系技能演出 (BattleUnit)
/// 掛載於兩隻 3D 角色 Prefab 上，負責血量/UI 管理、受擊全模型閃白回饋、
/// 強制關閉 RootMotion 的協程位移與雙系技能（Normal 衝刺 / Water 投射物）演出。
/// </summary>
public class BattleUnit : MonoBehaviour
{
    /// <summary>
    /// 儲存材質實例與原始顏色屬性，供受擊閃白後精準還原
    /// </summary>
    private struct MaterialColorCache
    {
        public Material Material;
        public string ColorProperty;
        public Color OriginalColor;
    }

    // ==========================================
    // Inspector 可調參數設定
    // ==========================================
    [Header("=== 角色基本數值 ===")]
    [Tooltip("英文角色名稱（避免 TextMeshPro 中文字型缺字）")]
    [SerializeField] private string unitName = "Greninja";

    [Tooltip("最大血量")]
    [SerializeField] private int maxHP = 300;

    [Tooltip("基礎攻擊力")]
    [SerializeField] private int baseAttack = 50;

    [Tooltip("目前剩餘血量（執行期間於 Inspector 觀察）")]
    [SerializeField] private int currentHP;

    [Header("=== 投射物與位移參數 ===")]
    [Tooltip("手掌或胸口前方的投射物發射點空物件")]
    [SerializeField] private Transform firePoint;

    [Tooltip("水系技能投射物 Prefab（例如：WaterShuriken）")]
    [SerializeField] private GameObject waterProjectilePrefab;

    [Tooltip("近戰衝刺移動速度")]
    [SerializeField] private float dashSpeed = 12f;

    [Tooltip("近戰停在敵人面前的安全距離（避免非標準體型穿模）")]
    [SerializeField] private float meleeStopDistance = 1.8f;

    [Header("=== 動畫與 UI 元件綁定 ===")]
    [Tooltip("角色 Animator（留空時自動從自身或子物件取得，並強制關閉 applyRootMotion）")]
    [SerializeField] private Animator animator;

    [Tooltip("綁定的血條 Slider（可於 Inspector 指派或由戰鬥管理器動態綁定）")]
    [SerializeField] private Slider hpSlider;

    [Tooltip("綁定的血量 TextMeshProUGUI（僅顯示英文以避免缺字）")]
    [SerializeField] private TextMeshProUGUI hpText;

    // 公開唯讀屬性
    public string UnitName => unitName;
    public int MaxHP => maxHP;
    public int CurrentHP => currentHP;
    public int BaseAttack => baseAttack;
    public int Damage => baseAttack; // 相容舊版系統讀取
    public bool IsDead => currentHP <= 0;

    private readonly List<MaterialColorCache> materialCaches = new List<MaterialColorCache>();
    private Coroutine hitFlashCoroutine;

    private const float HitFlashDuration = 0.15f;

    private void Awake()
    {
        currentHP = maxHP;

        // 自動搜尋 Animator 並強制關閉 applyRootMotion，禁止依賴動畫自帶位移
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (animator != null)
        {
            animator.applyRootMotion = false;
        }

        CacheAllRendererMaterials();
    }

    private void Start()
    {
        if (animator != null)
        {
            animator.applyRootMotion = false;
        }

        if (currentHP <= 0)
        {
            currentHP = maxHP;
        }

        UpdateHealthUI();
    }

    // ==========================================
    // UI 綁定與初始化輔助方法
    // ==========================================
    /// <summary>
    /// 由外部戰鬥系統動態綁定玩家/敵人血條與英文名稱
    /// </summary>
    public void SetupUnit(string displayName, Slider slider, TextMeshProUGUI text, GameObject overrideWaterPrefab = null)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            unitName = displayName.Trim();
        }

        if (overrideWaterPrefab != null)
        {
            waterProjectilePrefab = overrideWaterPrefab;
        }

        BindHealthUI(slider, text);
    }

    /// <summary>
    /// 綁定並立即刷新 UI 血條與血量文字
    /// </summary>
    public void BindHealthUI(Slider slider, TextMeshProUGUI text)
    {
        hpSlider = slider;
        hpText = text;
        UpdateHealthUI();
    }

    /// <summary>
    /// 同步更新 UI Slider 與 TextMeshProUGUI（純英文格式）
    /// </summary>
    public void UpdateHealthUI()
    {
        if (hpSlider != null)
        {
            hpSlider.minValue = 0;
            hpSlider.maxValue = maxHP;
            hpSlider.value = currentHP;
        }

        if (hpText != null)
        {
            hpText.text = $"{unitName}\nHP: {currentHP} / {maxHP}";
        }
    }

    // ==========================================
    // 血量扣減與受擊回饋（動畫 + 材質閃白）
    // ==========================================
    /// <summary>
    /// 承受傷害：扣血、更新血條 UI、觸發 Hit 或 Die 動畫，並啟動 0.15 秒全模型閃白
    /// </summary>
    public void TakeDamage(int damage)
    {
        if (IsDead)
        {
            return;
        }

        int actualDamage = Mathf.Max(0, damage);
        currentHP = Mathf.Clamp(currentHP - actualDamage, 0, maxHP);

        UpdateHealthUI();

        Debug.Log($"[BattleUnit] {unitName} 受到 {actualDamage} 點傷害！剩餘 HP: {currentHP}/{maxHP}");

        // 啟動 0.15 秒全模型閃白協程
        if (hitFlashCoroutine != null)
        {
            StopCoroutine(hitFlashCoroutine);
            RestoreAllMaterialColors();
        }
        hitFlashCoroutine = StartCoroutine(HitFlashRoutine());

        // 依剩餘血量觸發 Die 或 Hit 動畫
        if (currentHP <= 0)
        {
            TriggerAnimator("Die");
        }
        else
        {
            TriggerAnimator("Hit");
        }
    }

    /// <summary>
    /// 快取模型身上所有 MeshRenderer 與 SkinnedMeshRenderer 的材質原色（相容 URP _BaseColor 與 Standard _Color）
    /// </summary>
    private void CacheAllRendererMaterials()
    {
        materialCaches.Clear();
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);

        foreach (Renderer rend in renderers)
        {
            if (!(rend is MeshRenderer) && !(rend is SkinnedMeshRenderer))
            {
                continue;
            }

            Material[] mats = rend.materials;
            foreach (Material mat in mats)
            {
                if (mat == null)
                {
                    continue;
                }

                if (mat.HasProperty("_BaseColor"))
                {
                    materialCaches.Add(new MaterialColorCache
                    {
                        Material = mat,
                        ColorProperty = "_BaseColor",
                        OriginalColor = mat.GetColor("_BaseColor")
                    });
                }
                else if (mat.HasProperty("_Color"))
                {
                    materialCaches.Add(new MaterialColorCache
                    {
                        Material = mat,
                        ColorProperty = "_Color",
                        OriginalColor = mat.GetColor("_Color")
                    });
                }
            }
        }
    }

    private IEnumerator HitFlashRoutine()
    {
        if (materialCaches.Count == 0)
        {
            hitFlashCoroutine = null;
            yield break;
        }

        // 所有材質變為純白
        for (int i = 0; i < materialCaches.Count; i++)
        {
            MaterialColorCache entry = materialCaches[i];
            if (entry.Material != null)
            {
                entry.Material.SetColor(entry.ColorProperty, Color.white);
            }
        }

        yield return new WaitForSeconds(HitFlashDuration);

        // 恢復各自原始顏色
        RestoreAllMaterialColors();
        hitFlashCoroutine = null;
    }

    private void RestoreAllMaterialColors()
    {
        for (int i = 0; i < materialCaches.Count; i++)
        {
            MaterialColorCache entry = materialCaches[i];
            if (entry.Material != null)
            {
                entry.Material.SetColor(entry.ColorProperty, entry.OriginalColor);
            }
        }
    }

    // ==========================================
    // 雙系技能執行協程（階段三核心介面）
    // ==========================================
    /// <summary>
    /// 技能一：一般系技能（Normal Skill - 衝刺攻擊）
    /// 記錄初始座標 -> 平滑衝刺至目標前方 meleeStopDistance -> 觸發 Attack -> 等待 0.4s -> 結算傷害與戰報 -> 平滑退回
    /// </summary>
    public IEnumerator ExecuteNormalAttack(BattleUnit target, float weatherMultiplier, Action<string> onLogUpdate)
    {
        yield return StartCoroutine(ExecuteNormalAttackInternal(target, weatherMultiplier, onLogUpdate, applyDamageInternally: true, onHitOverride: null));
    }

    private IEnumerator ExecuteNormalAttackInternal(BattleUnit target, float weatherMultiplier, Action<string> onLogUpdate, bool applyDamageInternally, Action onHitOverride)
    {
        if (target == null)
        {
            yield break;
        }

        Vector3 originPosition = transform.position;
        Vector3 targetPosition = target.transform.position;

        // 計算停留在目標前方安全距離的座標（維持地面高度，避免穿模）
        Vector3 dirFromTarget = originPosition - targetPosition;
        dirFromTarget.y = 0f;
        if (dirFromTarget.sqrMagnitude < 0.0001f)
        {
            dirFromTarget = -target.transform.forward;
            dirFromTarget.y = 0f;
        }
        dirFromTarget.Normalize();

        Vector3 dashStopPos = targetPosition + dirFromTarget * meleeStopDistance;
        dashStopPos.y = originPosition.y;

        // 水平面向目標
        FaceTargetHorizontally(targetPosition);

        // 1. 平滑衝刺至目標前方安全距離
        yield return StartCoroutine(MoveToPositionRoutine(dashStopPos, dashSpeed));

        // 2. 觸發攻擊動畫並等待揮擊判定時機
        TriggerAnimator("Attack");
        yield return new WaitForSeconds(0.4f);

        // 3. 結算傷害與英文戰報（含 Cloudy x1.5 加成提示）
        if (applyDamageInternally)
        {
            int finalDamage = Mathf.RoundToInt(baseAttack * weatherMultiplier);
            target.TakeDamage(finalDamage);

            string buffHint = weatherMultiplier > 1.01f ? $" [BUFF Cloudy x{weatherMultiplier:0.0}]" : "";
            onLogUpdate?.Invoke($"{unitName} used Normal Tackle!{buffHint} Dealt {finalDamage} DMG to {target.UnitName}!");
        }
        else
        {
            onHitOverride?.Invoke();
        }

        // 略作停頓呈現打擊節奏
        yield return new WaitForSeconds(0.2f);

        // 4. 平滑退回初始座標並保持面向目標
        yield return StartCoroutine(MoveToPositionRoutine(originPosition, dashSpeed));
        FaceTargetHorizontally(targetPosition);
    }

    /// <summary>
    /// 技能二：水系技能（Water Skill - 遠程投射物）
    /// 原地觸發 Attack -> 等待 0.25s 配合揮手 -> 在 firePoint 生成投射物飛向目標 -> 等待擊中 -> 結算傷害與戰報
    /// </summary>
    public IEnumerator ExecuteWaterAttack(BattleUnit target, float weatherMultiplier, Action<string> onLogUpdate)
    {
        if (target == null)
        {
            yield break;
        }

        // 水平面向目標並觸發攻擊動畫
        FaceTargetHorizontally(target.transform.position);
        TriggerAnimator("Attack");

        // 等待 0.25 秒配合手部揮動前搖
        yield return new WaitForSeconds(0.25f);

        Vector3 spawnPos = firePoint != null
            ? firePoint.position
            : transform.position + Vector3.up * 1.0f + transform.forward * 0.8f;

        bool hitCompleted = false;

        if (waterProjectilePrefab != null)
        {
            GameObject projObj = Instantiate(waterProjectilePrefab, spawnPos, Quaternion.LookRotation(transform.forward));
            Projectile proj = projObj.GetComponent<Projectile>();
            if (proj == null)
            {
                proj = projObj.AddComponent<Projectile>();
            }

            proj.Initialize(target.transform, () => hitCompleted = true);

            // 等待投射物擊中目標（含超時防護）
            float timeout = 4.0f;
            while (!hitCompleted && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
        }
        else
        {
            Debug.LogWarning($"[BattleUnit] {unitName} 尚未設定 waterProjectilePrefab，改以延遲方式結算水系傷害。");
            yield return new WaitForSeconds(0.35f);
        }

        // 計算最終傷害並呼叫目標扣血
        int finalDamage = Mathf.RoundToInt(baseAttack * weatherMultiplier);
        target.TakeDamage(finalDamage);

        // 傳送純英文戰報（含 Rainy x1.5 加成提示）
        string buffHint = weatherMultiplier > 1.01f ? $" [BUFF Rainy x{weatherMultiplier:0.0}]" : "";
        onLogUpdate?.Invoke($"{unitName} used Water Shuriken!{buffHint} Dealt {finalDamage} DMG to {target.UnitName}!");

        // 收招緩衝
        yield return new WaitForSeconds(0.25f);
    }

    // ==========================================
    // 舊版相容協程（避免既有機制編譯錯誤）
    // ==========================================
    public IEnumerator MeleeAttackCoroutine(BattleUnit target, Action onHitCallback)
    {
        yield return StartCoroutine(ExecuteNormalAttackInternal(target, 1.0f, null, applyDamageInternally: false, onHitOverride: onHitCallback));
    }

    public IEnumerator RangedAttackCoroutine(BattleUnit target, GameObject overrideProjectilePrefab, Action onHitCallback)
    {
        if (overrideProjectilePrefab != null && waterProjectilePrefab == null)
        {
            waterProjectilePrefab = overrideProjectilePrefab;
        }
        yield return StartCoroutine(ExecuteWaterAttack(target, 1.0f, _ => onHitCallback?.Invoke()));
    }

    // ==========================================
    // 移動、朝向與 Animator 輔助工具
    // ==========================================
    private IEnumerator MoveToPositionRoutine(Vector3 destination, float speed)
    {
        float moveSpeed = Mathf.Max(0.1f, speed);
        while (Vector3.Distance(transform.position, destination) > 0.05f)
        {
            transform.position = Vector3.MoveTowards(transform.position, destination, moveSpeed * Time.deltaTime);
            yield return null;
        }
        transform.position = destination;
    }

    private void FaceTargetHorizontally(Vector3 targetPosition)
    {
        Vector3 dir = targetPosition - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
    }

    private void TriggerAnimator(string triggerName)
    {
        if (animator == null)
        {
            return;
        }

        foreach (AnimatorControllerParameter param in animator.parameters)
        {
            if (param.name == triggerName && param.type == AnimatorControllerParameterType.Trigger)
            {
                animator.SetTrigger(triggerName);
                return;
            }
        }
    }
}
