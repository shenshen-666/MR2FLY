# ReconDrone 模型來源與重建

這個資料夾名稱以 `~` 結尾，Unity 不會匯入，只保存重建用的原始檔。

| 檔案 | 用途 |
|---|---|
| `build_drone.py` | 在 Blender 5.2 用程式建出整台 RECON 無人機（機架、上蓋、相機、電池、天線、馬達、槳葉、腳架）；單位 1 = 10 cm，機頭朝 +X |
| `rig_drone.py` | 合併成 1 個機身＋4 組槳葉網格，建立骨架 `Root > Propeller_1_FL / 2_FR / 3_RR / 4_RL`，縮放成真實尺寸並把機頭轉到 Blender -Y；附 `Props_Stop / Idle / Fly` 循環動畫 |
| `recon_drone_rigged.blend` | 上面兩支腳本執行後的結果 |
| `reference_render.png` | 參考圖還原的 Cycles 算圖 |

## 重建 FBX

1. Blender 5.2 依序執行 `build_drone.py`、`rig_drone.py`（MCP `execute_blender_code` 或 Scripting 視窗皆可）。
2. 選取 `Drone` 集合，匯出 FBX 到 `../Models/ReconDrone.fbx`，設定：
   Forward `-Z`、Up `Y`、Apply Transform 開、Apply Scalings `FBX All`、Add Leaf Bones 關、
   Bake Animation 開（All Actions 開、NLA 關、Simplify 0）。
3. Unity 由 `UsedAssets/Scripts/Editor/ReconDroneModelImporter.cs` 自動套用 Generic、軸向烘焙與循環片段。

## 槳葉為何掛在 Root 骨頭下

`MR2FLYDroneController` 以「父節點 Local Y」旋轉 `rotors`。FBX 的 `Drone_Rig` 節點在 Unity 內帶 90° X 旋轉，
`Root` 骨頭抵消後才是 Y 朝上，所以四根 `Propeller_*` 必須是 `Root` 的子骨頭。
名稱排序 FL、FR、RR、RL 讓控制器的偶數索引順時針、奇數逆時針，符合槳葉迎角方向。
