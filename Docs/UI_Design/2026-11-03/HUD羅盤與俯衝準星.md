# 2026-11-03 HUD 羅盤與俯衝準星

## 第二次調整：準星放大、羅盤去背上移、周邊加速模糊

- 使用者追加要求：準星再大一點，加速時畫面四周加入少量動態模糊，羅盤移除灰底並上移。
- 已將準星放大為原本 1.4 倍；整體尺寸放大，原瞄準中心與 `aim*180` 位移不改。羅盤刪除 Compass Backdrop，參考位置 Y461→490（上移29像素），保留頂端安全間距。
- 新增 `Resources/MR2FLY/UI/PeripheralSpeedBlur.shader`，以目前飛行攝影機的場景色彩做8次放射取樣，周邊漸層混合，中心透明；HUD 在效果之後繪製，因此照片、文字與準星不被模糊。這是速度感放射模糊，不是多幀拖影；來源為URP opaque texture，透明煙霧／河水不單獨參與取樣，周邊仍保留原畫面混合。
- 強度依真正俯衝旗標與實際速度平滑增加，放開Shift淡出，結算立即關閉；只在效果可見時啟用該攝影機色彩副本，停止／停用／銷毀後恢復原設定並釋放材質。不修改渲染資產、Packages、ProjectSettings 或攝影機的保存檔。延續Quest舒適限制，Android／XR裝置啟用時不套用這項新模糊。
- 新增準星倍率與模糊強度2個中文Tooltip欄位；本輪UI可調欄位共6項，6個中文Tooltip。預設倍率1.4、模糊強度.035。
- 工具：PowerShell副本、apply_patch、Unity eval／Refresh／recompile_status／ShaderUtil／editor_play／run_script／console／editor_stop、ScreenCapture及view_image。使用本輪 revision-2 獨立探針，保留上輪22項並新增8項，**30項PASS**；涵蓋1.4倍、無灰底、上移、普通無模糊、俯衝有模糊、Shader支援、場景色彩取樣啟用、放開恢復原設定。
- 首輪功能PASS但Console報UI材質缺 `_MainTex` 屬性；在Shader補齊UI要求後重跑30項PASS，Console cursor703以後新增error=0，即時Console error=0。首輪報告留在scratch，未抹除歷史。
- 最終普通／俯衝PNG已檢視；實測速度5.43→17.55m/s、收束.348→.621。新證據：`Logs/HUD-Revision2-2026-11-03.txt`、`HUD-Revision2-Normal-2026-11-03.png`／`HUD-Revision2-Strike-2026-11-03.png`；原始UI及場景副本、探針、最終5檔保護核對在 `.scratch/hud-compass/2026-11-03/revision-2/`。
- 場景、無人機控制器、Mission及兩份套件檔SHA仍與開工相同。收尾Edit Mode、dirty=false、compiling=false。本輪仍未重建Windows成品，未做硬體／效能驗收，未commit或push。

```yaml
最新調整: 準星1.4倍、羅盤透明並上移29像素、輕微周邊放射模糊
來源變更: 既有UI腳本及新增1個Shader與Unity meta
功能驗證: 30項PASS
修正後Console新增錯誤: 0
中文Tooltip: 6/6
核心及場景保護: 5項SHA相同
Editor收尾: Edit Mode，dirty=false
Windows成品: 未重建
下一步_已確認: 本輪要求已完成，無其他功能計畫
```

## 使用者需求與決策

- 依使用者本輪附圖紅字標註：在無人機畫面上方加入方位羅盤；參考圖中的準星元素重新設計，一般白色、俯衝紅色，進入俯衝時收緊並有加速感。
- 延續既有搜尋任務 HUD、部署及結算介面。新增內容使用 Unity 即時圖形與文字，沒有將參考圖片整張鋪到遊戲畫面。
- 羅盤讀取飛行攝影機水平朝向，世界 +Z 為 N、+X 為 E；符合原部署地圖北朝上的座標。每 5 度細刻度、45 度方向標籤、黃色中心指標與目前角度。跨 359／0 度使用最短角差連續移動；垂直俯視保留最近有效方向。
- 中央準星採用中央點、內側菱形括號、左右刻度與上下短線。讀取既有 `IsStrikeMode` 決定紅／白狀態，讀取 Rigidbody 真實速度決定收束程度及短線速度；原瞄準偏移 `aim * 180` 保留。
- 加速感僅作用於小範圍準星短線；沒有新增攝影機震動、FOV 改動或飛行規則。一般飛行無速度短線，俯衝結束會平滑放鬆。

## 修改與可調項

- `Assets/MR2FLY/NPC/Runtime/MR2FLYBattlefieldUI.cs`：建立上方羅盤、快取攝影機／剛體、LateUpdate 更新方位與準星動畫。
- `Assets/MR2FLY/NPC/Runtime/MR2FLYTacticalGraphic.cs`：追加 FlightReticle 圖形；原 Reticle、Panel、Area 保留。
- 新增 4 個 Inspector 可調欄位及 4 個中文 Tooltip：一般顏色、俯衝顏色、收束反應速度、最大視覺強度對應速度（預設 40m/s，只影響介面）。UI 由 Mission 在執行時 AddComponent，Play Mode 修改數值不會在退出後保存；預設值仍在上述來源腳本。

## 工具與驗證

1. PowerShell／rg／git status：確認目前狀態。開工時 BattlefieldMission 已有未提交差異，Editor 為已保存的 Edit Mode；保留全部原差異。
2. Unity `eval` 與 `EditorSceneManager.SaveScene(saveAsCopy:true)`：保存當時場景副本；PowerShell 複製原腳本並對 5 個保護檔記錄 SHA256。
3. Unity uGUI／unity-cli 技能，固定 CLI beta.13。`apply_patch` 只改兩支 UI 腳本；`AssetDatabase.Refresh`／`RequestScriptCompilation` 後 `recompile_status` completed，無編譯錯誤。
4. Unity `editor_play`／`run_script`：執行 scratch 中的逐幀探針。以臨時 Input System 鍵盤送出真正 T／Shift 輸入，走既有起飛／俯衝流程；不是只設定準星顏色來驗收。測試在 Play Mode 將無人機移至高處，避免碰撞提早結算。
5. **22 項檢查 PASS**：48 人部署、49 人任務、幀持續更新、北／東方向、東方刻度居中、359→1 度連續、垂直方向穩定、真正起飛及俯衝、白→紅、速度上升與收束增強、短線動態、放開恢復白色、原瞄準位移、結算隱藏 HUD。
6. 實測速度 5.43→17.70m/s，收束值 .356→.624。這是功能取樣，不是極速或效能基準。
7. `ScreenCapture.CaptureScreenshot` 取得兩張實際 Game View PNG，已用 `view_image` 逐張檢查白色、紅色準星與羅盤。截圖為當時 Editor Game View 1151×624，背景是目前實際專案場景，並非使用者提供的寫實概念圖。截圖要求在下一個渲染幀落檔，普通狀態圖已是後續東向視角，不把它當成北向斷言截圖。
8. `console level:error` 回報 0 error；保留原有警告，未清除 Console。`editor_stop` 後移除臨時輸入裝置，Editor 回 BattlefieldMission、dirty=false、playing=false、compiling=false。
9. 5 個保護檔 SHA 全同：場景、無人機控制器、Mission、manifest、packages-lock。場景原本的 Git 差異仍保留，不覆蓋／還原至 HEAD。

## 證據與交付邊界

- `Logs/HUD-Compass-2026-11-03.txt`：22 項斷言與 PASS。
- `Logs/HUD-Normal-2026-11-03.png`：普通白色準星及羅盤。
- `Logs/HUD-Strike-2026-11-03.png`：俯衝紅色準星及羅盤。
- `.scratch/hud-compass/2026-11-03/`：原始腳本、開工磁碟／記憶體場景副本、protected-before／final SHA、HUDProbe.cs。
- 本輪完成 Unity 專案與 Editor 實際流程驗證；**沒有重新建置 Windows exe、沒有 Quest 硬體驗收、沒有提交或推送 Git**。既有 `Builds/MR2FLY/MR2FLY.exe` 仍為前次版本，不能用它驗收本輪 HUD。
- 使用者已確認的下一步：本輪附圖羅盤與俯衝準星已完成；沒有另行新增功能計畫。

```yaml
日期: 2026-11-03
授權範圍: 附圖標註的上方羅盤與俯衝準星
修改來源: 兩支既有UI腳本
Unity編譯: PASS
Editor實際輸入及逐幀驗證: 22項PASS
Console錯誤: 0
場景及核心保護: 5檔SHA相同
新增Inspector欄位: 4項，中文Tooltip完整
收尾: BattlefieldMission，Edit Mode，dirty=false
Windows成品: 未重建，仍是前次版本
Quest硬體: 未驗收
下一步_已確認: 無新增功能計畫
```
