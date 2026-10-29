# NPC 原型素材與授權

2026-10-28 使用者改採較寫實免費人物，取代先前只使用 CC0 人物的限制。軍人外觀沿用專案既有 Survivalist，動作仍使用 CC0 UAL。兩種授權分開記錄，不把免費標準授權稱作開放授權。

| 作者／來源 | 本輪使用檔案 | 授權證據 |
| --- | --- | --- |
| [Slayver Survivalist character](https://marketplace.unity.com/packages/3d/characters/survivalist-character-181470) | 專案既有軍人骨架、蒙皮身體、軍帽、背包、防護背心與 URP 材質；由原有 MR2FLY_SurvivalistEnemy 建立 NPC 視覺 | 2026-10-28 官方頁標 FREE、Standard Unity Asset Store EULA；實際授權依 [Unity 標準條款](https://unity.com/legal/as-terms)。這不是 CC0。沒有重新下載或修改原素材。 |
| [Polygon Blacksmith Low Poly Soldiers Demo](https://assetstore.unity.com/packages/3d/characters/low-poly-soldiers-demo-73611) | `Assets/LowPolySoldiers_demo` 的士兵／附掛武器 FBX、戰鬥待機／跑步／射擊與兩組 URP 材質、貼圖；衍生 Prefab／Controller 位於 `Generated/ArmedSoldier` | 使用者指定追加，經已登入 Editor 的 My Assets 下載，原取得日期 2023-10-05；Standard Unity Asset Store EULA，非 CC0。實際包內及 Package Manager 版本 1.0（公開頁列 1.1）；包 SHA-256 `8D914D9A541E8B8B7017CA1B10085FE3F4AABFDEBD0D5FA67682B99B0A20CEDA`。 |
| [JonahH WW2 Armed Forces Demo](https://assetstore.unity.com/packages/3d/vehicles/land/ww2-armed-forces-demo-184465) | 17種WW2車型、車身與履帶來源材質及PBR貼圖，共107來源檔；Generated/MilitaryLogistics保存18份URP衍生材質 | 使用者指定的免費Standard Unity Asset Store EULA，非CC0。逐檔SHA見.scratch/npc-military-logistics/ww2-imported.csv，未匯入E50、展示場景或第三方程式。 |
| [Quaternius UAL1 Standard](https://quaternius.itch.io/universal-animation-library) | 無 Root Motion 的 Unity FBX；Generated 中的 Idle／Walk／Work／Crouch／DodgeRoll 動畫由其複製產生 | `SourceAssets/UAL1/License.txt`／README，CC0；原 ZIP SHA-256：`CC73FC4E495B82958207316596317A3F40B9FA38065BDE1027937452DA537724`。 |
| [Quaternius UAL2 Standard](https://quaternius.itch.io/universal-animation-library-2) | 無 Root Motion 的 Unity FBX；Generated 中的 Carry／Rest／Call／DodgeSlide 動畫由其複製產生 | `SourceAssets/UAL2/License.txt`／README，CC0；原 ZIP SHA-256：`4008EA208A604773A2B2177D965F0F5D3195498B5BF838C3F5785D68E95F2A68`。 |

本輪以 Humanoid 將 UAL 動作重定向到 Survivalist，未改寫來源 FBX 位元內容。軍帽、背包與背心改用角色原有蒙皮模型，搬運箱仍是本專案的幾何原型。舊 Kenney 人物及 12 個未再使用的生成材質，經所有保留 Assets 相依性檢查後已移除；環境中仍在使用的 Kenney 素材不屬於這次人物清理。

UAL 的來源 FBX、License、README 與已複製的 Unity 動畫保留，供日後新增表列動作；三個重複下載 ZIP 已清除，來源網址及 SHA-256 仍記於 `Docs/NPC_ASSET_CANDIDATES.md`。總清理來源檔案為 35.17 MiB，見 `Logs/NPC-Realistic-Cleanup.txt`。

自然戰場仍沿用原本的 Kenney／Poly Haven 及既有 Innerverse／WarFX 授權，見 `../Environment/SourceAssets/THIRD_PARTY_NOTICES.md`；不因加入本原型而改變那些資產的授權。

## 2026-10-28 短跨河木橋

- 作者：EmaceArt，[Roadside Tales Free - Modular Bridge](https://emaceart.itch.io/roadside-tales-free-modular-bridge-narrative-pack)。官方頁允許免費個人與商業專案使用，不要求署名；不得以原素材包形式轉售／重新散布。這是作者的免費使用授權，不是CC0。
- 採用 EA03_Prop_Pier_01b.fbx 與原色板PNG；在本專案轉URP，四節組成36m短橋，補上本專案木板承重層、木樑與河床支柱；沒有匯入展示場景或執行第三方程式。
- 官方 unitypackage：1,263,895 bytes；SHA-256 CABFFEDF8D3760FD908BF36613040BF22E6D9069DF30DAB0992E898B482B07BD。官方下載包在使用者Downloads保留，逐檔清單在 .scratch/npc-military-logistics/bridge-manifest.csv。
- 聊天使用原UAL1 Idle_Talking_Loop／UAL2 Idle_FoldArms_Loop，分別衍生Talk／Listen，原CC0授權與來源FBX保留。


