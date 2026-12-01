using System;
using UnityEngine;

/// <summary>
/// 階段三：水系投射物腳本 (Projectile，例如：水手裡劍)
/// 飛行時繞自身 Y 軸高速旋轉，直線飛向目標敵人中心點（高度 +0.8f），
/// 抵達目標距離小於 0.4f 時觸發擊中回呼並銷毀自身。
/// </summary>
public class Projectile : MonoBehaviour
{
    [Header("=== 投射物飛行與自轉設定 ===")]
    [Tooltip("投射物直線飛行速度")]
    [SerializeField] private float speed = 18f;

    [Tooltip("判定命中的目標距離閾值（小於此距離即視為擊中）")]
    [SerializeField] private float hitDistance = 0.4f;

    [Tooltip("目標受擊中心高度偏移量（避免瞄準腳底地板）")]
    [SerializeField] private float targetHeightOffset = 0.8f;

    [Tooltip("繞自身 Y 軸高速自轉速度（度/秒）")]
    [SerializeField] private float rotationSpeed = 1080f;

    [Tooltip("自轉軸向（預設為自身 Y 軸）")]
    [SerializeField] private Vector3 rotationAxis = Vector3.up;

    [Tooltip("最長存活時間（秒），防止異常情況下殘留於場景")]
    [SerializeField] private float maxLifeTime = 5f;

    private Transform targetTransform;
    private BattleUnit legacyTargetUnit;
    private int legacyDamage = 0;
    private Action onHitCallback;
    private bool hasHit = false;

    /// <summary>
    /// 初始化水系投射物（階段三標準介面：僅負責飛行與擊中回呼，傷害由 BattleUnit 結算）
    /// </summary>
    /// <param name="target">目標 Transform</param>
    /// <param name="onHit">抵達目標時觸發的回呼</param>
    public void Initialize(Transform target, Action onHit)
    {
        targetTransform = target;
        legacyTargetUnit = null;
        legacyDamage = 0;
        onHitCallback = onHit;
        hasHit = false;
        Destroy(gameObject, maxLifeTime);
    }

    /// <summary>
    /// 舊版相容初始化介面（供既有 BattleSystem 呼叫）
    /// </summary>
    public void Initialize(BattleUnit target, int dmg, Action onHit = null)
    {
        targetTransform = target != null ? target.transform : null;
        legacyTargetUnit = target;
        legacyDamage = dmg;
        onHitCallback = onHit;
        hasHit = false;
        Destroy(gameObject, maxLifeTime);
    }

    private void Update()
    {
        if (hasHit)
        {
            return;
        }

        // 繞自身 Y 軸高速旋轉
        transform.Rotate(rotationAxis, rotationSpeed * Time.deltaTime, Space.Self);

        // 若目標已不存在，直接銷毀並觸發回呼避免協程卡死
        if (targetTransform == null)
        {
            onHitCallback?.Invoke();
            Destroy(gameObject);
            return;
        }

        // 直線飛向目標中心點（高度 +0.8f 避免射向地板）
        Vector3 targetCenter = targetTransform.position + Vector3.up * targetHeightOffset;
        transform.position = Vector3.MoveTowards(transform.position, targetCenter, speed * Time.deltaTime);

        // 抵達目標距離小於 hitDistance (0.4f) 時觸發擊中
        if (Vector3.Distance(transform.position, targetCenter) < hitDistance)
        {
            TriggerHit();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasHit || targetTransform == null)
        {
            return;
        }

        if (other.transform == targetTransform || other.transform.IsChildOf(targetTransform))
        {
            TriggerHit();
        }
    }

    private void TriggerHit()
    {
        if (hasHit)
        {
            return;
        }

        hasHit = true;

        // 僅在舊版呼叫路徑（legacyDamage > 0）時直接扣血，避免重複傷害
        if (legacyTargetUnit != null && legacyDamage > 0)
        {
            legacyTargetUnit.TakeDamage(legacyDamage);
        }

        onHitCallback?.Invoke();
        Destroy(gameObject);
    }
}
