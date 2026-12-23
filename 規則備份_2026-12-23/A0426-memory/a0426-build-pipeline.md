---
name: a0426-build-pipeline
description: A0426 的批次編譯、測試、Play Mode 自檢、WebGL 建置與素材製作流程（Claude Code 自建工具）
metadata:
  node_type: memory
  type: reference
  originSessionId: 1b9aef9e-231c-43c6-b853-8d9136636503
  modified: 2026-11-18T03:20:05.571Z
---

- Unity：`C:/Program Files/Unity/Hub/Editor/6000.0.60f1/Editor/Unity.exe`，專案 D:/UNITY/A0426。批次時不能同時開 Editor（專案鎖）。
- EditMode 測試：`-batchmode -nographics -runTests -testPlatform EditMode -testResults ...`。
- Play Mode 自檢：`-executeMethod A0426.Editor.A0426M006PlaymodeCheck.Run -a0426check`（非 batch，會開 Editor 視窗並自動結束），輸出到 STUDIO/WORK/M020/verification/playmode（場景 M020）。遊戲在 Editor 失焦時會自動暫停，自檢工具已會自動解除；M012 起第一顆星球約 60～75 秒出現，自檢約 2 分鐘。
- WebGL：`-batchmode -quit -buildTarget WebGL -executeMethod A0426.Editor.A0426WebBuild.BuildFromArgs -a0426out Builds/Mxxx/Web/Safari-Mxxx -a0426title "..."`，約 10 分鐘。建置中途不可中斷（中斷會讓 PlayerSettings 停在暫時值）；建置前先備份 ProjectSettings.asset 再比對。
- 手機試玩網站 https://a0426-planet-defense-demo-177b5.a0916845117.chatgpt.site/ 由 Codex 發布；Claude 只產出 Builds/…/Web，再通知 Codex 發布。
- 新場景前要注意：場景序列化的 config 會覆蓋程式預設值，數值改了就要用 SceneBuilder 選單重建場景（目前是 CreateM020Scene，可用 -batchmode -quit -executeMethod A0426.Editor.A0426SceneBuilder.CreateM020Scene；HUD 等其他元件的序列化欄位也要在這個方法裡用反射重設；數值改了要刪掉本次新建的場景再重建）。
- 簡單向量素材可用純 Python 光柵化腳本產生（zlib 寫 PNG、超取樣、每層範圍框加速；512 圖用 2x 約 1～2 分鐘），不必開瀏覽器。M019 的腳本範本：scratchpad art/draw_m019.py、draw_m019b.py（scratchpad 可能被清掉，必要時照風格重寫：深藍外框 (24,30,52)、亮色填色、小高光；飛彈 64×128 朝上、敵人與 Boss 物件 128×128 朝上、Boss 256、星球 512 可視半徑約 238～245）。新素材複製到 Art/Sprites、名稱加進 RefreshArt 清單，再 -executeMethod A0426.Editor.A0426SceneBuilder.RefreshArt。
- 素材：沒有 PIL。改用瀏覽器 canvas 繪製後，由 scratchpad 內的 node server（POST /save）存成 PNG，再放進 Assets/A0426/Art/Sprites，執行選單 `A0426/M007/匯入新素材並更新素材清單`（RefreshArt）登記到 VisualAssets。新素材名稱要加進 RefreshArt 的清單。

相關：[[a0426-role-and-md04]]
- 平衡自檢：自檢機器人每 0.4 秒滑一次、選卡優先增殖與武器，代表「完美出手」的上限玩家。M010 目標：Boss 戰接近 60 秒衝撞門檻，讓真人第一次打不過。
- 平衡探針：`-runTests -testPlatform EditMode -testFilter A0426.Tests.A0426BalanceProbe.SimulateRuns`，無頭模擬 0.7／0.4／1.2 秒滑動各 10 局，約 10～15 分鐘（玩家存活越久越慢），請用背景執行，輸出 STUDIO/WORK/M020/verification/balance.txt。調數值先跑這個，比 Play Mode 快；它用程式預設值，不讀場景。
- 本機試玩網頁：.claude/launch.json 的 m020-web（port 8138）；截圖來回約 10 秒無法即時操作，要用頁面腳本在 canvas 高度 78～80% 處橫向滑動。
- Play Mode 自檢若停在幾秒就不動、紀錄沒有錯誤：是 Editor 視窗失去焦點（runInBackground 關閉），重跑即可。
- WebBuild 不覆蓋既有輸出資料夾（丟 InvalidOperationException、exit 1）；重建要換資料夾名或先刪掉自己剛產生的那一份。
- 本機網頁測試：預覽分頁的截圖座標比例會變（563×1218 或 369×798），點擊前先截圖確認；自己的滑動腳本執行中會干擾真實點擊，點按鈕前先停腳本。
- 預覽窗格被隱藏時遊戲會因失焦自動暫停，腳本玩不下去；要在網頁上玩到 Boss 得請使用者把窗格顯示出來。
- 音效、音樂、粒子（A0426Sfx／A0426Music／A0426Vfx）都由 Controller 執行時 AddComponent，不在場景裡；音訊全部程式合成，Claude 聽不到，要請使用者確認。
- 網頁載入後的第一下點擊會被拿去取得焦點／啟動音訊，不會觸發按鈕；用腳本測 UI 時先空點一下。用 canvas 比例座標送合成事件比截圖座標可靠（窗格尺寸會變）。
- 自檢機器人與平衡探針都要等 MissileCooldown<=0 才滑（M016 起冷卻中按下會被接受，不等的話那一下會浪費）。
- Play Mode 自檢的截圖（WORK/Mxxx/verification/playmode/*.png）是看新美術在遊戲裡效果的可靠管道，預覽窗格被隱藏時就用它。
- 不要加第二台鏡頭或裁切主鏡頭 rect：這個 URP 專案會讓 Screen Space Overlay 介面整個消失（M018 的事故）。橫向黑邊改用介面最底層的黑色色塊。自檢截圖沒有介面，就代表介面壞了。
- 換素材前先備份原檔（專案沒有 git 提交）。M019 曾覆蓋掉原本的 boss／stage_planet，是從 M017 的 WebGL 建置裡用 scratchpad art/unityfs_extract.py 取回的（貼圖未壓縮 RGBA32、建置 gzip、UnityFS LZ4HC；像素陣列在 m_CompleteImageSize 欄位之後 76 位元組）。
- 效能探針：-testFilter A0426.Tests.A0426PerfProbe.LateGameStepCost，輸出 WORK/M020/verification/perf.txt。
- 局外成長模擬（M026 起）：-testFilter A0426.Tests.A0426BalanceProbe.SimulateMetaProgression（同存檔連續 45 局，約 40 分鐘）與 SimulateMetaBounds（不同成長倍率×升級比例，快速比較）。使用者要的難度曲線是「局外階梯式成長」：早期打不過→升級→打得過 Boss→又卡住→升滿才有機會撐到 15 分鐘。模擬裡不要每步建 Snapshot（很貴），用 m.Flow／m.Seconds／m.MissileCooldownLeft；跑到 880 秒就停，因為恆星出現時特效爆量會讓模擬停住（使用者 2026-11-18 兩度決定特效不設上限、飛彈上限維持 60）。
- 網頁版文字輸入框：預覽工具的 type（插入文字）送不進 Unity，要用 key 動作逐鍵按；桌機 Unity 網頁不支援中文輸入法。
- 線上排行榜（M022 起）：Firebase 專案 a0426-board（使用者的 Google 帳號），設定值寫在 A0426OnlineBoard 的預設值；規則禁止刪改，測試資料只能請使用者在 Firestore 控制台刪。PowerShell Invoke-WebRequest 可直接測 Firestore REST。使用者 2026-11-17 要求後續更新不可重置榜單：不要改集合名 lb_g{星系}、欄位名、專案設定；要清榜或改格式先問使用者。
