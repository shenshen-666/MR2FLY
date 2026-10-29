# 戰場 NPC 開放素材候選與採用檢查

首次核對：2026-10-27；最新決策更新：2026-10-28（Asia/Taipei）。用途：配合 `NPC_WORLD_REPLAN.md`。

**最新採用：使用者改採較寫實免費角色，已用專案既有 Survivalist 模組軍人取代 Kenney 卡通人物；官方頁仍列 FREE／Standard Unity Asset Store EULA。UAL1／UAL2 動畫保留 CC0 並完成 Humanoid 重定向。** 舊 Kenney 人物與 12 個失去引用的生成材質，以及三個重複下載 ZIP，經 Unity 相依性檢查後已刪除，共 35.17 MiB。來源 FBX／License／README、雜湊與此處歷史盤點保留。以下表格是原先嚴格 CC0 階段的調查快照，不代表目前仍未匯入或尚未重定向。

## 使用者追加指定素材（2026-10-28）

- [Low Poly Soldiers Demo，Polygon Blacksmith](https://assetstore.unity.com/packages/3d/characters/low-poly-soldiers-demo-73611)：免費、Standard Unity Asset Store EULA、2.5MB、v1.1。官方相容表目前為 Unity 6000.5.0f1／URP，較專案 6000.0.60f1 新；必須實際檢查原始檔，不因此自行升級專案。
- 展開官方 Overview 已確認 Demo 僅有一名士兵、一把附掛武器、一張半解析度迷彩，以及戰鬥待機、戰鬥跑步、射擊三段動畫。適合作武裝士兵候選；不能宣稱附有完整坐下／交談／搬運等職務動作。
- 已從 Editor 的 My Assets 下載，原取得日期 2023-10-05；實際 Package Manager 及包內 AssetOrigin 版本 **1.0**，與公開頁列出的 1.1 有差異。整合以實際檔案為準，不更新 Editor／套件。
- 官方快取包 2,578,482 bytes，SHA-256 `8D914D9A541E8B8B7017CA1B10085FE3F4AABFDEBD0D5FA67682B99B0A20CEDA`。只匯入 4 個 FBX、2 張 TGA、2 個 URP 材質，略過展示場景／地板／Prefab。
- `Logs/NPC-Soldier-Import.txt` 已確認模型與三段動畫均有效 Humanoid、原材質為 URP/Lit。採用於六名固定哨兵，其他職務與四種 Survivalist 任務目標保留；25 項新士兵動作／導航、72 項任務回歸與新版 Windows 前景試玩皆已通過（`Logs/NPC-Soldier-PCPlayer-Final.txt`）。Demo 沒有持槍步行，以放慢的原生戰鬥跑步維持持槍，未宣稱它附有完整工作／掩體動畫。

## 追加 WW2 載具（2026-10-28）

- 使用者已下載 [JonahH WW2 Armed Forces Demo](https://assetstore.unity.com/packages/3d/vehicles/land/ww2-armed-forces-demo-184465)，官方頁列 FREE、Standard Unity Asset Store EULA。包內模型、PBR 材質、獨立車輪／履帶／砲塔均已核對；不是完整載具 AI／駕駛系統。
- 只取 Stuart、Sherman 及履帶的 17 個必要 FBX／材質／PNG，保留來源 GUID；不把 271.5MB 完整包、展示場景及第三方示範腳本全部放進 Assets。原包及個別檔案 SHA 保存於 `.scratch/npc-camp-expansion`。
- 本專案新增低速 NavMesh 巡邏、轉彎減速、前方人員停讓、實際距離帶動車輪與履帶；停放車作場景配置與實體掩蔽，不新增砲擊、血量或玩家駕駛。行為與效能仍以本輪實測報告為準。
- 四營地各一台停放 Sherman 與一台巡邏 Stuart 已完成 Play Mode 行駛、貼地、車輪轉動與前方人員停讓驗證。最新 Windows 測試亦量測四車各行駛約 62m；來源與行為證據分開保存。
- 清理 `ww2-manifest` 解包複本 31,326,109 bytes；17 個來源 payload 均與匯入清單相符，專案保留 14 個原模型／貼圖及三個轉成 URP 的材質。原官方壓縮包保留；逐檔來源與最終雜湊見 `ww2-source-verified.csv`／`ww2-final-hashes.csv`。

## 2026-10-28 追加採用

- WW2 Demo擴展為17車型／107來源檔，四組雙車調度、九台停放；各車有自己的貼圖，原免費標準資產授權不變。E50、展示程式與場景未匯入。
- EmaceArt免費模組木橋：官方作者頁 https://emaceart.itch.io/roadside-tales-free-modular-bridge-narrative-pack ，允許個人／商業遊戲使用；使用01b模型與色板，不把免費等同CC0。36m短跨距、總寬9.5m，取代本輪被使用者否決的200×32m灰色橋。
- NPC以既有Survivalist帽型／上衣／背包／背心／褲裝組合增加差異；Demo士兵本身仍只有一種迷彩來源，不宣稱新增不同人臉。聊天採UAL現有CC0動畫。

## 首次 CC0 盤點表（歷史）

| 來源 | 可用方向與官方資訊 | 授權與本輪狀態 |
| --- | --- | --- |
| [Kenney Animated Characters Survivors](https://kenney.nl/assets/animated-characters-survivors) | 低面數人形、不同皮膚，FBX；本輪 ZIP 實際包含 characterMedium、idle、run、jump。 | 官方頁及 ZIP 內 License.txt 均為 CC0。已下載到 scratch，未匯入 Unity。適合先驗證名冊、外貌及移動，不能宣稱已有射擊、掩體或完整軍事動畫。 |
| [Quaternius Ultimate Modular Men Pack](https://quaternius.com/packs/ultimatemodularcharacters.html) | 官方列 11 種角色、24 段動畫、每人四個可交換部件，適合用裝備組合區分外貌。 | 素材頁標示 CC0，但目前網站總授權另列 QAL；尚未核對下載包內授權與動畫。本輪保留候選，不能當成已可匯入的 CC0 檔案。 |
| [Quaternius Toon Shooter Game Kit](https://quaternius.com/packs/toonshootergamekit.html) | 官方列角色含 17 段動畫，另有武器／環境道具；列有 FBX、OBJ、glTF、Blend，較符合低面數射擊玩法。 | 同上述授權頁差異，需核對實際下載版本。74 個模型是整個包，不是 74 個士兵。風格偏卡通，需看角色實際輪廓是否適合現有戰場。 |
| [Quaternius Universal Animation Library](https://quaternius.itch.io/universal-animation-library) | 作者提供 Unity 匯出及重定向；分 Standard、Pro、Source。已讀取免費 Standard 的 Unity FBX，實際 43 個 AnimationStack（包含 T-pose），具有蹲伏、交談、修理、走跑、死亡及手槍動作。 | 本次下載包內 License／README 與作者 itch 頁均明確標示 CC0。可進入重定向測試，不把全套 120+ 動作視為免費版內容，尚未匯入 Unity。 |
| [Quaternius Universal Animation Library 2](https://quaternius.itch.io/universal-animation-library-2) | 本次免費 Standard 實際有 43 個 AnimationStack（包含 T-pose），包含抱臂、倚欄／呼叫、通話、進食、搬運步行等。 | 已下載，包內 License 明確標示 CC0；有無 Root Motion 兩版本。尚未在 Unity 重定向驗證，不將整套 130+ 動作視為免費內容。 |
| [Low Poly Modern Soldier（rigged）](https://opengameart.org/content/low-poly-modern-soldier-rigged) | 現代士兵外觀、有骨架；可作軍事外觀備選。 | OpenGameArt 頁列 CC0，但由匿名帳號轉載並指向舊 BlendSwap；來源強度低於作者原站，本輪未下載。只確認 rigged，不能宣稱附有完整動畫。 |

Quaternius UAL1 的本次免費包已保存版本檔、License／README、官方對應頁及檔案 SHA-256，可作為明確 CC0 的動畫來源。尚未取得相同證據的人物包仍為候選，不能因為動畫包授權明確就推論其他包也相同。

### 官方授權頁的差異

- 個別素材頁與作者 itch 頁仍可見 CC0 標示。
- [Quaternius 現行總授權 QAL v1.0](https://quaternius.com/license.html)（頁面列 2026-08-28 更新）容許用於遊戲等成品，但限制把素材本身重新散布為素材／模板。
- 因此本輪不把全站作品一概認定為 CC0，也不自行判斷哪一份條款應套用到未取得的檔案。無法確認的版本暫不匯入。

## 先前嚴格開放授權階段排除的來源（歷史決策）

- 現有 [Survivalist character](https://assetstore.unity.com/packages/3d/characters/survivalist-character-181470)：官方列免費、Standard Unity Asset Store EULA；專案已含 30 個 URP 材質與基本動作，但不是 CC0，不把它重新標示為開放素材。既有內容保留。
- [Adobe Mixamo](https://helpx.adobe.com/in/creative-cloud/faq/mixamo-faq.html)：官方允許多種個人／商業成品用途，但不屬本輪確認的開放素材路線，亦需 Adobe ID。本輪不登入、不下載。
- [Cole the Soldier](https://grigory-petrov.itch.io/soldier-cole)：作者列 FBX／GLB、五種基本動畫及 royalty-free for games，但未在所讀頁面提供明確開放授權。本輪不因免費就採用，也未下載其 380MB 壓縮包。

## 下載證據

Kenney 官方下載：

`https://kenney.nl/media/pages/assets/animated-characters-survivors/27b16052a7-1774772958/kenney_animated-characters-survivors.zip`

- 本地：`.scratch/npc-world-planning/kenney_animated-characters-survivors.zip`。
- 檔案大小：718,027 bytes。
- SHA-256：`FDADCED07A0454C9B7F0B46507BE6144A072B4D03B4FFA37F225893C76C62845`。
- License 複本：`.scratch/npc-world-planning/Kenney-License.txt`；ZIP 檔案清單：`kenney-contents.csv`。
- 包內版本文字為 1.1；官方頁的更新欄仍列 2019 年 1.0。以本次實際下載檔雜湊辨識版本，不把頁面文字當成檔案版本證明。

Quaternius UAL1 Standard：

- 作者來源：上表 itch 官方頁，免費 Standard 下載項目；未購買 Pro／Source。
- 本地：`.scratch/npc-world-planning/UniversalAnimationLibrary-Standard.zip`。
- 大小：15,904,933 bytes；SHA-256：`CC73FC4E495B82958207316596317A3F40B9FA38065BDE1027937452DA537724`。
- ZIP 內 License 與 README 均列 `CC0 1.0 Universal`。證據複本：`Quaternius-UAL-License.txt`、`Quaternius-UAL-README.txt`、`ual-contents.csv`。
- 具有 `Unity/UAL1_Standard.fbx` 與 `_RM.fbx`；README 明確區分無 Root Motion 與有 Root Motion。
- 以唯讀 FBX 7400 二進位節點解析讀取無 Root Motion 檔的 43 個 AnimationStack；完整清單：`ual-animation-stacks.txt`。未執行檔案中的第三方程式。
- 已確認：Idle、Walk、Jog、Sprint、Crouch、Sitting／Talking、Fixing_Kneeling、Interact、PickUp_Table、Hit、Death，以及 Pistol 的 Aim／Shoot／Reload。
- 缺口：本包未列步槍持槍／射擊動畫，PickUp_Table 不等於完整搬運循環；不能把任意手槍姿勢直接當成雙手步槍動畫。43 個堆疊中也包括 T-pose，不等同 43 種遊戲行為。
- 尚未驗證 Humanoid 匯入、骨架重定向、足底滑動、持槍手位及角色比例；目前只確認下載內容與動畫名稱。

Quaternius UAL2 Standard：

- 本地：`.scratch/npc-world-planning/UniversalAnimationLibrary2-Standard.zip`。
- 大小：18,735,003 bytes；SHA-256：`4008EA208A604773A2B2177D965F0F5D3195498B5BF838C3F5785D68E95F2A68`。
- 包內 License 明確列 CC0，複本為 `Quaternius-UAL2-License.txt`；ZIP 清單為 `ual2-contents.csv`。
- `UAL2_Standard.fbx` 與 `_RM.fbx` 均在 Unity 資料夾內；另附 Female Mannequin。
- 以 FBX 二進位節點解析核對 43 個 AnimationStack，清單為 `ual2-animation-stacks.txt`。初步 ASCII 字串掃描會把緊鄰二進位資料誤讀為名稱尾碼，已捨棄該中間清單，以 AnimationStack 節點結果為準。
- `Walk_Carry_Loop` 可補搬運走路，另有 `Consume`、`Idle_FoldArms_Loop`、`Idle_Rail_Call`、`Idle_TalkingPhone_Loop` 等職務動作；沒有據此宣稱已補齊雙手步槍射擊。
- 目前只完成來源、授權與檔案內容核對；尚未匯入 Unity、重定向或檢查持物手位。

## 進入 Unity 前的採用門檻

1. 保存作者來源、下載日期、檔案雜湊、包內授權與來源頁標示；授權不清楚的包先排除。
2. 只匯入必要模型、貼圖與動作，不整包覆寫 ProjectSettings、Packages、相機或控制腳本。
3. 核對 FBX 人形骨架是否可設為 Humanoid；不同骨架不能因為都叫 FBX 就直接共用 Animator。
4. 先在獨立檢查場景驗證待機／走／跑／轉向及尺度，之後再測持槍手位、射擊、蹲伏、受擊、死亡與工作動作。
5. 產生可在無人機視角辨識的外貌預覽，確認至少兩項特徵能看清，且一般 NPC 不與目標完全重複。
6. 材質使用現有 URP，保留來源材質不改寫；陰影、SkinnedMeshRenderer、Animator 及紋理開銷在 Windows Player 量測。

## 目前建議

先以授權證據最完整的 Kenney 小包與明確 CC0 的 UAL1／UAL2 Standard 驗證人口／外貌／重定向資料流程，同時核查更適合持槍士兵的模組角色包。正式外貌不在包內授權與實際動畫驗證前定案；這是素材預備與規劃，尚未把角色加入遊戲。

