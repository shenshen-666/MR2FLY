# MR2FLY NPC 道具、配件與軍營擺件（Blender 原始檔）

資料夾名稱以 `~` 結尾，Unity 不會匯入。全部模型由 Python 程式在 Blender 5.2 建出，可隨時重建。

| 檔案 | 用途 |
|---|---|
| `props_lib.py` | 共用建模工具（方塊、圓柱、球、環、材質插槽、匯出 FBX） |
| `build_props.py` | 手持道具（飯盒、湯匙、斧頭、工兵鏟、油桶、扳手、文件夾、無線電話筒、步槍）、物資推車、手推車、武器架，以及服裝配件（橄欖／沙色鋼盔、毛帽、眼鏡、圍巾、睡袋卷、無線電背包、水壺組） |
| `build_camp.py` | 軍營擺件與建築：長桌長凳、發電機、油桶堆、無線電天線台、公告欄、曬衣繩、木造營房、野戰爐 |
| `mr2fly_props.blend` | `build_props.py` 執行後的結果 |

## 重建

```
D:\blender.exe -b --factory-startup --python build_props.py -- D:/UNITY/MR2FLY/Assets/MR2FLY/NPC/Generated/Props/Models
D:\blender.exe -b --factory-startup --python build_camp.py  -- D:/UNITY/MR2FLY/Assets/MR2FLY/NPC/Generated/Props/Camp
```

## 約定

- 單位公尺；Blender +Z 上、-Y 前，匯出 Forward -Z／Up Y 後在 Unity 為 +Y 上、+Z 前。
- 原點：手持道具在握把，鋼盔／毛帽在帽緣中心，背負物在貼背處，擺件在地面中心。
- 材質只是插槽名稱（Olive、Wood、SteelDark…）；Unity 的 `MR2FLY > NPC > Apply Outfit Variety and Props` 會以同名 URP 材質（`Generated/Props/Materials`）重新對應。

## 第二版（2026-11-06，貼合 Survivalist）

- `mr2fly_props_v2.blend` 是目前版本的原始檔（以 Blender MCP 互動建模），`build_props.py`／`build_camp.py` 只保留為第一版參考，重跑會覆蓋成舊造型。
- 配件以 Survivalist 實際網格（`.scratch/npc-props-ref/*.obj`，Unity 烘焙後匯出）貼合建模，在**角色座標**（原點＝角色腳底，Blender -Y 為前）：鋼盔／毛帽與頭皮保持 ≥10mm／≥4mm，眼鏡依眼睛與耳朵位置，圍巾、無線電背包、睡袋卷、腰帶水壺推離軀幹網格避免穿模。Unity 掛點偏移為 0。
- 手持道具改以側面輪廓建模（步槍、斧頭、工兵鏟、扳手、話筒）、油桶 X 壓筋三提把、M1932 餐盒、M3 望遠鏡、A 字槍架、物資推車；營區擺件拉線改為連續、各部件相接無縫。
- 全部模型有方塊投影 UV（每公尺 4 次平鋪），供 Unity 的布紋／漆面細紋法線貼圖使用；材質顏色取自 Survivalist 布料貼圖平均色，粗糙度對齊其 0.93~1.0。
