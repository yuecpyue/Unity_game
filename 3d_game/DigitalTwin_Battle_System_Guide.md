# 數位孿生 3D 回合制對戰系統 — 階段一至五完整實作整理與操作說明

本文件整理了依序執行 `Misson2/misson1.txt` 至 `Misson2/misson5.txt` 所完成的所有程式架構、檔案清單、設計避坑細節，以及在 Unity 場景中的建置與測試對照表。

---

## 一、系統整體架構與資料流

```mermaid
flowchart LR
    CWA["中央氣象署 API / weather.json"] --> WTM["WeatherTwinManager (階段一)"]
    WTM -->|"GetSkillMultiplier(SkillType)"| TBM["TurnBattleManager (階段四)"]
    WTM -->|"OnWeatherUpdated(GameWeather)"| EWB["EnvironmentWeatherBinder (階段五)"]
    CSM["CharacterSelectManager (階段二)"] -->|"OnCharactersSpawned(Player, Enemy)"| TBM
    TBM -->|"ExecuteNormalAttack / ExecuteWaterAttack"| BU["BattleUnit & Projectile (階段三)"]
    TBM -->|"OnBattleStateChanged(PlayerAction)"| TC["TrainerCommander (階段五)"]
```

---

## 二、各階段完成內容與檔案清單

### 階段一（`misson1.txt`）：中央氣象署 API 串接、本機備案與 Demo 切換機制

| 檔案路徑 | 類型 | 處理狀態 | 核心功能摘要 |
| :--- | :--- | :--- | :--- |
| `Assets/Script/CwaModels.cs` | C# 腳本 | 已驗證保留 | 定義 `[Serializable]` 四層 JSON 模型：`CwaResponse`、`Records`、`Station`、`ObsTime`、`WeatherElement`，欄位名稱與大小寫嚴格對應 CWA `O-A0003-001` API。 |
| `Assets/Script/WeatherTwinManager.cs` | C# 腳本 | 新建 | 實作 CWA API 輪詢與本機 `weather.json` 備案通道、英文 UI 顯示、技能倍率查詢與四個 Demo 覆寫按鈕方法。 |
| `Assets/StreamingAssets/weather.json` | JSON 檔 | 已更新並驗證 | 提供符合官方四層結構的本機測試資料（預設測站 `臺北`、天氣 `陰`、氣溫 `21.3`、濕度 `78`），已以 `ConvertFrom-Json` 驗證格式。 |

**關鍵設計重點**：
- **公開列舉**：`GameWeather { Sunny, Cloudy, Rainy }` 與 `SkillType { Normal, Water }`。
- **天氣倍率規則（`GetSkillMultiplier(SkillType)`）**：
  - 含「雨」→ `Rainy`：`Water` = `1.5f`、`Normal` = `1.0f`，UI 文字變為青藍色（`Color.cyan`）。
  - 含「陰」或「雲」→ `Cloudy`：`Normal` = `1.5f`、`Water` = `1.0f`，UI 文字變為亮灰色（`new Color(0.8f, 0.8f, 0.8f)`）。
  - 其他（含「晴」）→ `Sunny`：雙方皆 `1.0f`，UI 文字變為黃白色（`new Color(1f, 0.95f, 0.7f)`）。
- **TMP 中文字型避坑**：所有輸出到 `weatherStatusText`（`TextMeshProUGUI`）的文字皆轉為純英文（如 `Station: Taipei | Weather: Cloudy | Temp: 21.3C | [BUFF] Normal Skill x1.5`），避免預設字型出現缺字方塊。
- **Demo 即時切換**：提供 `SetDemoModeOff()`、`SetDemoRainy()`、`SetDemoCloudy()`、`SetDemoSunny()`，開啟 Demo 時會暫停背景輪詢覆蓋，並加上 `[ContextMenu("Refresh Now")]` 方便手動刷新。
- **事件通知**：對外提供 `event Action<GameWeather> OnWeatherUpdated` 供階段五環境連動訂閱。

---

### 階段二（`misson2.txt`）：開局 3D 雙角色選擇與場地生成系統

| 檔案路徑 | 類型 | 處理狀態 | 核心功能摘要 |
| :--- | :--- | :--- | :--- |
| `Assets/Script/CharacterSelectManager.cs` | C# 腳本 | 新建 | 控制開局選角 UI 顯示、雙角色於站位動態生成、水平 Y 軸朝向修正，以及生成完畢事件通知。 |

**關鍵設計重點**：
- **開局面板切換**：`Start()` 顯示 `selectUIPanel`、隱藏 `battleUIPanel`。
- **選角按鈕方法**：
  - `SelectCharacterA()`：於 `playerSpawnPoint` 生成 `characterAPrefab`，同時於 `enemySpawnPoint` 生成 `characterBPrefab`。
  - `SelectCharacterB()`：於 `playerSpawnPoint` 生成 `characterBPrefab`，同時於 `enemySpawnPoint` 生成 `characterAPrefab`。
  - 內含 `hasSelected` 防連點機制，以及 `ResetSelection()` 供重開測試清除生成物件。
- **水平朝向修正**：`FaceTargetHorizontally()` 將方向向量 Y 軸歸零後計算 `Quaternion.LookRotation`，確保兩隻角色僅旋轉 Y 軸水平面對彼此，不產生上下傾斜。
- **對外傳遞**：生成後隱藏 `selectUIPanel`、顯示 `battleUIPanel`，透過 `OnCharactersSpawned` 事件與 `SpawnedPlayer` / `SpawnedEnemy`、`SelectedPlayerName` / `SelectedEnemyName` 傳遞給戰鬥系統。

---

### 階段三（`misson3.txt`）：角色戰鬥單位、Animator 動畫連動與雙系技能演出

| 檔案路徑 | 類型 | 處理狀態 | 核心功能摘要 |
| :--- | :--- | :--- | :--- |
| `Assets/Script/Projectile.cs` | C# 腳本 | 已更新 | 水系投射物繞自身 Y 軸高速自轉（`Vector3.up`），直線飛向目標中心（高度 `+0.8f`），小於 `0.4f` 觸發擊中回呼並銷毀。 |
| `Assets/Script/BattleUnit.cs` | C# 腳本 | 已更新 | 角色血量/UI 管理、強制關閉 Root Motion、全模型 0.15 秒受擊閃白、`Attack`/`Hit`/`Die` 動畫觸發與雙系技能協程。 |
| `Assets/Script/BattleSystem.cs` | C# 腳本 | 微調相容 | 移除第 215 與 280 行未使用的 `bool isDead =` 接取，確保 `TakeDamage(int)` 改為 `void` 後舊腳本仍可無誤編譯。 |

**關鍵設計重點**：
- **模型與動畫限制補償**：
  - 於 `Awake()` / `Start()` 強制執行 `animator.applyRootMotion = false`，所有衝刺與退回完全由程式控制。
  - 安全檢查 `Animator` 參數後觸發 `Attack`、`Hit`、`Die`。
  - 透過 `GetComponentsInChildren<Renderer>(true)` 快取所有 `MeshRenderer` 與 `SkinnedMeshRenderer` 材質原色（同時相容 URP `_BaseColor` 與 Standard `_Color`），受擊時統一變白 `0.15f` 秒後還原。
- **血量與受擊（`TakeDamage(int damage)`）**：扣血並更新綁定的 `hpSlider` 與純英文 `hpText`，血量歸零觸發 `Die`、否則觸發 `Hit`。
- **雙系技能協程**：
  - `ExecuteNormalAttack(BattleUnit target, float weatherMultiplier, Action<string> onLogUpdate)`：衝刺停在目標前方 `meleeStopDistance`（`1.8f`）→ 觸發 `Attack` → 等 `0.4f` 秒 → 套用 `weatherMultiplier` 扣血並回傳英文戰報 → 平滑退回起點。
  - `ExecuteWaterAttack(BattleUnit target, float weatherMultiplier, Action<string> onLogUpdate)`：原地觸發 `Attack` → 等 `0.25f` 秒 → 於 `firePoint` 生成 `waterProjectilePrefab` → 等投射物抵達目標 → 套用 `weatherMultiplier` 扣血並回傳英文戰報。

---

### 階段四（`misson4.txt`）：完整回合制戰鬥狀態機與 UI 互動整合

| 檔案路徑 | 類型 | 處理狀態 | 核心功能摘要 |
| :--- | :--- | :--- | :--- |
| `Assets/Script/TurnBattleManager.cs` | C# 腳本 | 新建 | 串聯階段一～三的完整回合制 FSM、按鈕防呆鎖定、50% 機率敵人 AI、純英文戰報與場景重開功能。 |

**關鍵設計重點**：
- **8 階段狀態機**：於類別內定義 `TurnBattleManager.BattleState { CharacterSelect, BattleStart, PlayerTurn, PlayerAction, EnemyTurn, EnemyAction, Win, Lose }`（避免與舊版 `BattleSystem.cs` 的全域 `BattleState` 命名衝突），並提供 `OnBattleStateChanged` 事件。
- **跨階段自動串接**：訂閱 `CharacterSelectManager.OnCharactersSpawned` 觸發 `InitializeBattle(playerObj, enemyObj)`，自動綁定雙方 `BattleUnit` 與血條/名稱 UI。
- **防呆機制**：提供 `OnNormalSkillButton()` 與 `OnWaterSkillButton()`；僅於 `PlayerTurn` 開放按鈕可點擊，點擊後立即切換為 `PlayerAction` 並鎖定按鈕。
- **天氣連動與敵人 AI**：無論玩家或敵人（50% 機率選擇 `Normal` 或 `Water`）攻擊前，皆向 `WeatherTwinManager.GetSkillMultiplier(SkillType)` 查詢即時倍率。
- **勝負與重開**：任一方血量歸零即進入 `Win` 或 `Lose` 並顯示純英文結果；提供 `RestartBattle()` 重新載入場景。

---

### 階段五（`misson5.txt`）：數位孿生擴充架構（現實掃描場地環境連動與訓練家本尊站位）

| 檔案路徑 | 類型 | 處理狀態 | 核心功能摘要 |
| :--- | :--- | :--- | :--- |
| `Assets/Script/EnvironmentWeatherBinder.cs` | C# 腳本 | 新建 | 低耦合訂閱 `WeatherTwinManager.OnWeatherUpdated`，依 `Sunny` / `Cloudy` / `Rainy` 自動過渡主光源顏色/強度、霧氣與雨滴粒子特效。 |
| `Assets/Script/TrainerCommander.cs` | C# 腳本 | 新建 | 於 `trainerSpawnPoint` 生成訓練家本尊模型並修正水平朝向，監聽 `TurnBattleManager.OnBattleStateChanged` 在 `PlayerAction` 時觸發 `Command` 或 `Wave` 動畫。 |

---

## 三、Unity 場景建置與測試檢查總表

### 1. 角色與投射物 Prefab 設定
1. 開啟兩隻角色 Prefab（例如 `Assets/model/forg_bone_Player.prefab` 與 `Assets/model/seven_bone_Player.prefab`）：
   - 確認 `Animator` 對應的 Controller 內含 Trigger 參數：`Attack`、`Hit`、`Die`（並取消勾選 `Apply Root Motion`）。
   - 在角色根節點下建立子物件 `FirePoint`（位於手掌或胸口前方）。
   - 掛載 `BattleUnit.cs`，填入純英文 `Unit Name`（如 `Greninja` / `Opponent`），指派 `Fire Point` 與 `Water Projectile Prefab`（如 `Assets/PokemonArena/Prefabs/WaterShuriken.prefab`，須掛有 `Projectile.cs`）。

### 2. 場景物件與腳本掛載
1. **站位標記**：建立 `PlayerSpawnPoint`、`EnemySpawnPoint`、`TrainerSpawnPoint`（位於玩家側後方）。
2. **核心管理器**（建議各自建立空物件掛載）：
   - `WeatherTwinManager`：掛載 `WeatherTwinManager.cs`，填入 CWA `Api Key`（或勾選 `Use Local File` 讀取 `StreamingAssets/weather.json`），綁定頂部 `WeatherStatusText`。
   - `CharacterSelectManager`：掛載 `CharacterSelectManager.cs`，綁定兩隻角色 Prefab、站位標記、`SelectUIPanel`、`BattleUIPanel`。
   - `TurnBattleManager`：掛載 `TurnBattleManager.cs`，綁定 `PlayerHPSlider`、`EnemyHPSlider`、`PlayerHPText`、`EnemyHPText`、`BattleLogText`、`Btn_NormalSkill`、`Btn_WaterSkill`、`Btn_Restart`。
   - `EnvironmentWeatherBinder`：掛載 `EnvironmentWeatherBinder.cs`，綁定場景主光源 `Directional Light` 與雨滴 `ParticleSystem`。
   - `TrainerCommander`：掛載 `TrainerCommander.cs`，綁定訓練家本尊 `Prefab`、`TrainerSpawnPoint` 與 `EnemySpawnPoint`（作為 `Look At Target`）。

### 3. UI 面板與按鈕事件（所有 TMP 文字須為英文）
- **頂部常駐列**：`WeatherStatusText` + 4 顆 Demo 按鈕（`SetDemoModeOff`、`SetDemoRainy`、`SetDemoCloudy`、`SetDemoSunny`）。
- **開局面板 `SelectUIPanel`**：`Btn_SelectCharA` → `SelectCharacterA`；`Btn_SelectCharB` → `SelectCharacterB`。
- **戰鬥面板 `BattleUIPanel`**（開局由程式自動隱藏）：
  - `Btn_NormalSkill` → `TurnBattleManager.OnNormalSkillButton`
  - `Btn_WaterSkill` → `TurnBattleManager.OnWaterSkillButton`
  - `Btn_Restart` → `TurnBattleManager.RestartBattle`

### 4. 驗收測試流程
1. 按 Play 確認畫面先顯示 `SelectUIPanel` 且頂部顯示即時或本機天氣狀態。
2. 點擊 `Demo Rainy` / `Demo Cloudy` / `Demo Sunny`，確認頂部文字顏色、倍率提示、場景光照霧氣與雨滴特效同步變化。
3. 點擊任一選角按鈕，確認雙方角色與訓練家站位正確且水平面向對方，並切換顯示 `BattleUIPanel`。
4. 輪流點擊 `Normal Attack` 與 `Water Shuriken`：
   - 確認玩家攻擊期間技能按鈕鎖定（不可連點），訓練家觸發指揮手勢。
   - 確認在 `Rainy` 下 `Water` 傷害為 `75`（`50 x 1.5`）、在 `Cloudy` 下 `Normal` 傷害為 `75`（`50 x 1.5`）。
   - 確認敵人會閃白 `0.15s` 並播放 `Hit`（歸零時播放 `Die`），且敵人回合會隨機 50% 反擊。
5. 測試 `Win` / `Lose` 結算與點擊 `Restart` 重新載入場景是否正常。
