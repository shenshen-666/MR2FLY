# QuestDev 自然戰場 V2

此資料夾存放本輪生成的 TerrainData、六類 PBR TerrainLayer、河流 Mesh、URP 材質、工事 Prefab、專用樹木 LOD 與天空／Volume Profile。

- 場景：`Assets/MR2FLY/Scenes/QuestDev.unity`
- 地圖：1400×1400 公尺，Terrain 高度範圍180m，heightmap2049，alphamap1024。
- 地表：Grass、Dirt、Mud、Rock、Forest Ground、Burnt Ground。
- 植被：6000個Terrain針葉樹實例、群落闊葉樹／林下植物、倒木、原有GPU程序化互動草。
- 戰場：中央炮坑與戰損、Z形壕溝、北據點、東觀測哨、南入口、補給營地、斷橋／淺灘、四類戰術路線。
- 光照：24°午後暖光、ACES、AO、霧、少量持續火煙。

## 修改與還原

可以直接編輯 QuestDev 中 `Environment_NaturalBattlefield` 以下的配置。生成器 `MR2FLY/Environment/Build Natural Battlefield` 是**整組重建**，會取代該環境根節點下的手動編輯；手動微調後請先另存場景，不要把重建當成一般保存。

修改前回復點：`Assets/MR2FLY/Scenes/Backups/QuestDev_BeforeCompleteBattlefield_20261021.unity`。它仍引用原 `NaturalBattlefield` 資產；這些資產未被V2覆寫。要回復可先開啟該備份確認，再另存為QuestDev；不用修改無人機程式。

## 驗證界線

本輪已做Unity live編譯、結構驗證、Play Mode幀數前進、Game View截圖與Console檢查。壕溝代表截面深約2.10m、渡口基準水深約0.57m、橋端與岸坡落差約8–10cm。

目前是可試玩與繼續美術調整的環境初版，不是寫實美術或效能最終交付。6000棵樹版本在Editor重視角曾讀到smoothDeltaTime約34.85ms；這不是正式Windows Player效能測試，也未宣稱穩定60FPS。未做Quest硬體測試。

材質與模型來源見 `../SourceAssets/THIRD_PARTY_NOTICES.md`。完整中文檢查點、工具證據與待驗事項以專案根目錄 `CONTEXT.md` 為準。
