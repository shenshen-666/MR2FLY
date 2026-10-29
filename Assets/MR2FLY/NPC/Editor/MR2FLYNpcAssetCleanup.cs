#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYNpcAssetCleanup
    {
        [MenuItem("MR2FLY/NPC/Clean Replaced Cartoon Character Assets")]
        public static void Clean()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("請先退出 Play Mode 並保存場景，再清理已替換的人物。");
            const string npcRoot = "Assets/MR2FLY/NPC/";
            string kenney = npcRoot+"SourceAssets/Kenney";
            var candidates = new List<string>{kenney};
            foreach (string name in new[]{"HumanSkin0","HumanSkin1","OliveGear","TacticalVest"}.Concat(Enumerable.Range(0,4).Select(i=>"TargetHat"+i)).Concat(Enumerable.Range(0,4).Select(i=>"TargetPack"+i)))
                candidates.Add(npcRoot+"Generated/"+name+".mat");
            bool IsCandidate(string path) => candidates.Any(c=>path==c || path.StartsWith(c+"/",StringComparison.Ordinal));
            var roots = AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/",StringComparison.Ordinal) && !AssetDatabase.IsValidFolder(p) && !IsCandidate(p)).ToArray();
            var dependencies = AssetDatabase.GetDependencies(roots,true).Where(IsCandidate).Distinct().ToArray();
            if (dependencies.Length>0) throw new InvalidOperationException("仍有資產引用舊人物，停止刪除：\n"+string.Join("\n",dependencies));
            long bytes = 0;
            var report = new StringBuilder("已對所有保留的 Assets 檔案檢查 Unity 相依性，以下人物資產沒有剩餘引用。\n");
            foreach (string path in candidates)
            {
                string absolute = Path.GetFullPath(path);
                string allowed = Path.GetFullPath(npcRoot);
                if (!absolute.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("清理路徑超出 NPC 目錄。");
                if (Directory.Exists(path)) bytes += Directory.GetFiles(path,"*",SearchOption.AllDirectories).Sum(p=>new FileInfo(p).Length);
                else if (File.Exists(path)) bytes += new FileInfo(path).Length;
                else continue;
                if (File.Exists(path+".meta")) bytes += new FileInfo(path+".meta").Length;
                if (!AssetDatabase.DeleteAsset(path)) throw new IOException("無法清除："+path);
                report.AppendLine("已刪除："+path);
            }
            foreach (string name in new[]{"kenney_animated-characters-survivors.zip","UniversalAnimationLibrary-Standard.zip","UniversalAnimationLibrary2-Standard.zip"})
            {
                string path = Path.GetFullPath(".scratch/npc-world-planning/"+name);
                string allowed = Path.GetFullPath(".scratch/npc-world-planning/");
                if (!path.StartsWith(allowed,StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("壓縮檔清理範圍錯誤。");
                if (!File.Exists(path)) continue;
                bytes += new FileInfo(path).Length;
                File.Delete(path);
                report.AppendLine("已刪除重複下載 ZIP："+name);
            }
            report.AppendLine("保留：Survivalist 人物、UAL 原始 FBX／License／README、目前使用的生成動畫，以及環境素材。");
            report.AppendLine("本輪刪除來源檔案位元組："+bytes+"（"+(bytes/1048576f).ToString("F2")+" MiB）；不包含 Unity Library 的延後快取回收。");
            report.AppendLine("PASS");
            File.WriteAllText("Logs/NPC-Realistic-Cleanup.txt",report.ToString());
            AssetDatabase.Refresh();
        }
    }
}
#endif
