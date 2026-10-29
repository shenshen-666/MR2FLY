# 戰場環境補強與局部地形修正

更新日期：2026-10-29。作用場景為 `Assets/MR2FLY/Scenes/BattlefieldMission.unity`，不是重新產生 QuestDev 或 CesiumPreview。

## 最終採用與原因

- 活動地形：`MilitaryLogistics_CorrectedTerrain.asset`，1400×1400公尺。保留主路、西側包抄、東側高地、渡口、河岸五條原始路網；使用者已明確確認不恢復後加的粗車隊泥帶。
- 原草綠地色層貼圖與顏色保留；中央增加不規則乾泥／焦黑過渡。原草權重≥20%的868944像素中，776021像素的六層權重完全相同（89.31%）；其餘為使用者確認的道路、中央戰損過渡與坡面修復，不是全圖除草。
- 只修坡面不合理戰壕與小尺度尖突。停用103件坡面戰壕擺件，保留166件低地擺件；不刪原物件。原戰壕路線資料仍保留作歷史標記，不代表那些坡面仍有啟用戰壕。
- 實際讀回4198401個高度格點，3215格點變動、最大2.099公尺。8個彈坑及1.45倍半徑保護圈高度差0；不全圖抹平或重塑山勢，河道與南北橋頭受保護。
- 原6000棵Terrain樹逐筆完全一致，另新增1200棵群落樹；增加林下植物360、河岸物件144、路肩植物180及四營地外圍物件48。原人車路點、營地中心與兩座短橋不移動。
- 移除場景中的170個 `KenneyNature_plant_flatTall` 實例。來源Prefab仍在原資料夾，其他Terrain草層／GPU細草不一併移除。
- 中央12處燃燒／悶燒點、12道主次煙柱、3處低處漂煙；24個火粒子系統保留2×2火焰貼圖動畫。加入52件焦黑實體碎片及3台靜態燒毀車體，原17台功能車不動。
- 舊 `BattlefieldVFX/Smoke`、`Fire` 以及 `Battlefield Damage Expansion` 的24個無碰撞煙火根已停用保留，避免山坡／營地舊白火與新效果疊加；既有Dust與其他布景保留。
- 河水沿用原動態URP Shader，只用本資料夾獨立材質調整顏色、泡沫反差與流速；不是寫實流體重建。河岸另外補植物與小石。

## 階層

`Environment_NaturalBattlefield` 下保留原 `Roads`、`River`、`Trenches`，新增兩個清楚分組：

- `Naturalization - Forest Edges Riverbanks Camps`：林下群落、河岸、路肩、四營地外圍。
- `Central War Damage - Smoke Fire Scorched Debris`：局部燃燒、煙柱、低煙、實體焦黑殘片、局部焦黑覆蓋。

## 獨立資產與重建輸入

| 資產 | 用途 |
| --- | --- |
| `MilitaryLogistics_NaturalTerrain.asset` | 完整保留原草綠地分布的第一階段副本，7200樹；不作最終活動地形 |
| `WarDamage/MilitaryLogistics_WarzoneTerrain.asset` | 局部火點燒灼階段的重建輸入，供後續修正工具使用 |
| `MilitaryLogistics_CorrectedTerrain.asset` | 最終原路網、中央過渡與坡面修正版本 |
| `Navigation/` | 本輪重烘焙的人與大車導航；不覆寫原導航資產 |
| `NaturalRiverWater.mat` | 本輪獨立水材質；原材質未改 |

2026-10-29使用者確認環境後要求清除舊版本備份。先前`.scratch`內的BattlefieldMission快照與`Assets/MR2FLY/Scenes/Backups`已移除；不能再使用舊紀錄的Scene備份路徑回復。上表Terrain仍是現有重建工具的實際輸入，不是隨意保留的可刪備份；正式Scene、原三項手動編輯、來源素材與Git歷史保留。詳細清理清單在本機`.scratch/release/2026-10-29/cleanup-result.json`。

若未來另行授權重建或回復，應先保存當下Scene並建立當次回復點；不要在有未保存Editor修改時用文字覆寫Live Scene。

## 重建工具順序與限制

本輪三個Editor工具位於 `Assets/MR2FLY/Gameplay/Editor/`。若未來確實需要重新生成，必須先備份並取得共享Editor操作權，再按以下順序分段執行、逐段驗證：

1. `MR2FLYBattlefieldNaturalization.ApplyRoadSurface()`、`ApplyDressing()`、`RestoreOriginalGrassAreas()`。
2. `MR2FLYBattlefieldWarDamage.Apply()`。
3. `MR2FLYBattlefieldGroundCorrection.Apply()`。
4. `ValidateNavigation()`、道路／坡面採樣、Play Mode人車與畫面回歸，最後保存Scene。

不要只執行第一階段便當成最終路面；本輪先前道路辨識度不足已由第三階段修正。也不要重新執行舊的整場 `Build Natural Battlefield`，那不是保留現有NPC／UI／手動編輯的增量入口。本輪沒有新增Runtime或Inspector可編輯欄位；未來若新增欄位必須加中文Tooltip。

## 素材與授權

- 新引入煙霧：Mirza Beig [GPU Fog Particles](https://github.com/MirzaBeig/GPU-Fog-Particles)，固定提交 `324e6ce9444b997293644d3b049f891365999743`，Unlicense。只匯入URP Shader與完整授權；沒有匯入範例場景、套件、ProjectSettings或執行腳本。
- `ThirdParty/GPUFog/來源與授權.md` 記錄3處冗餘深度紋理uniform的Unity6／URP相容修補。原算法未改，編譯及實際使用均驗證。
- 火焰沿用專案已有WarFX Natural／Natural Broad，保留原2×2動畫並使用本輪URP材質副本。WarFX不宣稱為開源，其使用依原提供者授權。
- 植被與小物沿用現有Innerverse與已匯入Kenney素材，不修改原素材。原WW2車型只重用為3台靜態焦黑布景，不新增AI。
- 煙霧是程序雜訊粒子的近似體積效果，不是真實流體，也不改AI視線、傷害、NPC或無人機邏輯。

## 驗證與已知限制

- `Logs/EnvironmentNaturalization-RoadTrench-After.txt`：1948個非水下原路網中心採樣全部泥土權重≥.65，最低約.769；活動坡面戰壕0。
- `Logs/EnvironmentNaturalization-Regression-PlayMode.txt`：48固定NPC、17車型／8車調度、兩橋完整跨越及八車往返PASS；逐幀實際最高22.01538km/h，扣除正常坡面位移後額外高度差最大.015m。
- `Regression-Yield.txt`：車前人員3秒位移.290m、移開後5秒恢復22.080m；`Regression-Conversation.txt`：四對交談、動畫／骨架、職務恢復、冷卻、威脅與死亡中斷共12項PASS。
- `Motion.txt`：真實幀數前進、同一煙粒子位移、可見2×2火焰時間循環更新、GPU草緩衝區有效。首個探針選到視野外PauseAndCatchup火點而失敗，`Motion-FirstAttempt.txt`保留原因與原始結果；改相機面向火點重測，沒有改特效迎合檢查。
- `FinalIntegrity.txt`：原草／彈坑／7200樹、48人／17功能車、來源Prefab、三項原手動編輯、無臨時物件、場景已保存均PASS。58個保護檔SHA一致，紀錄在scratch的`protection-final.json`。
- SHA覆蓋範圍明確列於該JSON；四個UI／Mission腳本及原NavMesh沒有開工hash，不混稱已列入58項前後比對。另附其當前hash與早於本輪的寫入時間；本輪編輯／調用未寫它們，原導航路徑不被本輪SaveNavMesh呼叫覆蓋。
- 最後錯誤增量0，Unity即時Console錯誤0。未清除歷史Console。保留既有MetaXR未連Quest Link、第三方過時API、Mission未指定AgentType的查路警告；後者觸及受保護Mission腳本，本輪未越界修改。截圖API曾強制輸出Assets/Logs，搬移後孤立meta的警告屬驗證工具產物，最後孤立meta已清理。
- `Logs/EnvironmentNaturalization-Final-*.png` 為運行中的臨時相機原生Game View，涵蓋道路、中央戰損、坡面、四營地、河水與車體；退出Play後相機及暫時隱藏UI均還原。
- 場景仍是低面數／風格化環境，不宣稱與參考藝術圖1:1或已達寫實品質。Editor、URP、Pipeline與套件不升級，CLI固定beta.13。
- 後續同日建置已完成：`Builds/MR2FLY/MR2FLY.exe`為Windows x64 Development版，Succeeded／0錯誤／4警告；可見Player部署、飛行、結算及重新部署PASS，三張畫面已逐張檢視。1920×1080、49人／8車靜態出生視角30秒約88.97FPS，不是戰鬥尖峰、正式Release或Quest驗收。舊Windows成品已依使用者要求移除。詳見`Docs/Deliveries/2026-10-29/建置與發佈紀錄.md`。
