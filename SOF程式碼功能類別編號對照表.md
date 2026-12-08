# SOF 程式碼功能類別編號對照表

專案：摸魚獵人（Slack Off Fisher）
用途：寫 md 時只要引用編號（例如 `A3`），不用讀程式碼就知道那支腳本負責什麼。
編號只用在 md 和程式碼開頭註解，**檔名不加編號**。

> 標記說明：**【定案】** 已確認；**【暫定】** 編號或歸屬待確認；**待寫** 尚未實作。

---

## 類別說明

| 類別 | 名稱 | 放什麼 | 資料夾 |
| --- | --- | --- | --- |
| A | 全域管理 | 全遊戲唯一的管理者：狀態、進度、玩家資料 | `A_Global` |
| B | UI | 所有玩家看得到、點得到的介面 | `B_UI` |
| C | 魚叉與魚 | 投擲、投擲物、魚的行為與生成 | `C_Fishing` |
| D | 資料（Data） | ScriptableObject 資料定義與資料庫 | `D_Data` |

---

## A 全域管理【定案】

| 編號 | 腳本 | 負責什麼 | 重點介面 | 狀態 |
| --- | --- | --- | --- | --- |
| A1 | `GameManager` | 遊戲狀態（介面 / 捕魚）、左手 Menu 鍵退出捕魚 | `CurrentState`、`OnStateChanged` 事件、`EnterFishing()`、`ExitFishing()` | 待寫 |
| A2 | `ProgressProcessor` | 圖鑑收集進度、解鎖進度（捕獲史詩以上解鎖炸彈） | 訂閱 `FishEvents.OnFishCaught` | 待寫 |
| A3 | `PlayerStatusController` | 金錢、背包、已解鎖工具；依狀態開關面板、手把射線、`ThrowController.InputEnabled` | 訂閱 `FishEvents.OnFishCaught` 入背包；訂閱 `GameManager.OnStateChanged` | 待寫 |
| A4 | `FishEvents` | 全域「捕獲」廣播（靜態類別，不用掛物件）；放 A 是因為要跨 B、D 傳遞資料 | `FishEvents.OnFishCaught`、`RaiseCaught(FishData)` | 已完成 |
| A5 | `AudioManager` | 背景音樂與各種音效 | 待定 | 待寫 |

---

## B UI【暫定編號】

| 編號 | 腳本 | 負責什麼 | 狀態 |
| --- | --- | --- | --- |
| B1 | `MenuManager` | 交互面板（背包 / 交易 / 圖鑑 / 選擇捕魚），不切場景 | 待寫 |
| B2 | `InventoryPanel` | 背包畫面（已捕獲魚獲清單） | 待寫 |
| B3 | `CodexPanel` | 圖鑑畫面（共 15 項） | 待寫 |
| B4 | `ShopController` | 賣魚、依固定順序解鎖工具 | 待寫 |
| B5 | `WeaponSelector` | 捕魚模式中以搖桿左右切換工具，呼叫 `ThrowController.SetTool` | 待寫 |
| B6 | `CapturedFishDemonstrator` | 擊殺時彈出「獲得魚獲」提示 | 待寫 |

---

## C 魚叉與魚【暫定編號】

| 編號 | 腳本 | 負責什麼 | 重點介面 | 狀態 |
| --- | --- | --- | --- | --- |
| C1 | `ThrowController` | 瞄準、投擲、取消；手速計算（最近 0.1 秒平均速度 × 力道倍率）；狀態 Ready / Aiming / Flying | `InputEnabled`、`SetTool(ToolData)`、`OnThrowFinished(bool)`、`OnAimCancelled` | 已完成基本版 |
| C2 | `Projectile` | 投擲物飛行、命中與範圍判定、結算；同檔定義 `IDamageable` 介面 | `Launch()`、`SetHeld()`；範圍工具 = `areaRadius > 0` | 已完成基本版 |
| C3 | `Fish` | 一條魚的一生：游動、扣血、翻肚、30 秒存留 | `Init(RarityData)`、`TakeDamage()`、`OnKilled`、`OnDespawned` | 已完成基本版 |
| C4 | `FishSpawner` | 自動生魚補魚（測試用簡單版） | `maxFish`、`spawnInterval`、`spawnRadius` | 已完成基本版 |

炸彈不編號：建一份 `areaRadius > 0` 的工具資料即可，爆炸特效日後以附加程式碼處理。

---

## D 資料（Data）【暫定編號】

| 編號 | 腳本 | 負責什麼 | 建立方式 | 狀態 |
| --- | --- | --- | --- | --- |
| D1 | `FishData` | 一種魚的資料（名稱、稀有度、賣價、圖示）；同檔定義 `Rarity` 列舉 | Create > FishHunter > Fish Data | 已完成 |
| D2 | `RarityData` | 一個稀有度的資料（模型、體型、血量、游速、出現權重），共 4 份 | Create > FishHunter > Rarity Data | 已完成 |
| D3 | `FishDatabase` | 魚的總表，負責抽稀有度與抽魚種；全遊戲一份 | Create > FishHunter > Fish Database | 已完成 |
| D4 | `ToolData` | 一種工具的資料（力道、傷害、範圍） | Create > FishHunter > Tool Data | 已完成 |

目前只有普通和史詩各 1 種魚資料、木製魚叉 1 份工具資料。

---

## 呼叫關係

```
GameManager(A1) ──OnStateChanged──→ PlayerStatusController(A3) ──InputEnabled──→ ThrowController(C1)
                                                                                      │ 生成 / Launch
FishSpawner(C4) ──→ Fish(C3) ←── Projectile(C2) ←─────────────────────────────────────┘
                     │
                     └─ 擊殺後抽魚種：FishDatabase(D3)
                     └─ 廣播：FishEvents(A4) ──→ PlayerStatusController(A3)、ProgressProcessor(A2)、CapturedFishDemonstrator(B6)

WeaponSelector(B5) ──SetTool──→ ThrowController(C1)
MenuManager(B1) ←─ 讀資料 ─ PlayerStatusController(A3)、ProgressProcessor(A2)
```
