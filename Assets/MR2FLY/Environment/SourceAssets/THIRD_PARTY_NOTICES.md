# 自然戰場 V2 素材來源與授權

這些來源只補充 QuestDev 自然戰場，不取代或升級專案套件。

| 來源 | 用途 | 授權與官方頁面 |
| --- | --- | --- |
| Kenney Survival Kit | 帳篷、床捲、木箱、桶、工作桌、木柴、火坑 | CC0；<https://kenney.nl/assets/survival-kit> |
| Kenney Car Kit | 補給貨車、車輪、戰損散件 | CC0；<https://kenney.nl/assets/car-kit> |
| Kenney Nature Kit | 闊葉樹、林下植物、樹樁、倒木 | CC0；<https://kenney.nl/assets/nature-kit> |
| Poly Haven | 六類 1K PBR Terrain 地表 | CC0；<https://polyhaven.com/license> |

Kenney 的原始 `License.txt` 分別保留於各來源資料夾。只導入所需模型與貼圖，不執行來源腳本，不導入來源專案設定。官方素材頁面是授權依據，並非 GitHub 鏡像；未以鏡像倉庫 stars 宣稱素材熱門程度。

Poly Haven 使用的資產：

- Grass：<https://polyhaven.com/a/leafy_grass>
- Dirt：<https://polyhaven.com/a/dirt>
- Mud：<https://polyhaven.com/a/brown_mud_03>
- Rock：<https://polyhaven.com/a/rocky_terrain_02>
- Forest Ground：<https://polyhaven.com/a/forest_ground_04>
- Burnt Ground：<https://polyhaven.com/a/burned_ground_01>

每項下載 Diffuse、OpenGL Normal、ARM 三張 1K JPG，下載時已依官方 API 的 MD5 校驗。生成器會另存 Unity Terrain Mask（R=Metallic、G=AO、B=Height、A=Smoothness），不改寫原圖像內容。

原專案既有的 Innerverse Interactive 自然素材與 JMO WarFX 仍使用原授權；沒有把這些素材重新標示成 CC0。新增粒子材質只引用原 WarFX 貼圖並轉成 URP，原始素材不改寫。

生成的木材材質也引用既有 WarFX Demo 木紋／法線貼圖，仍沿用該素材的原授權，不標示成開源或 CC0。

GPU 動態草沿用先前 MIT 來源註記，詳見 `NaturalBattlefield/DYNAMIC_GRASS_THIRD_PARTY_NOTICE.md`。
