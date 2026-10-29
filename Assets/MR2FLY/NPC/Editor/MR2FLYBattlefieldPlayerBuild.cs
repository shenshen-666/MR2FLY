#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYBattlefieldPlayerBuild
    {
        [MenuItem("MR2FLY/NPC/Build Windows Battlefield Playtest")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("請先退出 Play Mode。");
            Directory.CreateDirectory("Builds/MR2FLY");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[]{MR2FLYBattlefieldSetup.ScenePath},
                locationPathName = "Builds/MR2FLY/MR2FLY.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            File.WriteAllText("Logs/MR2FLY-PCPlayer-Build.txt",report.summary.result+"\n錯誤："+report.summary.totalErrors+"\n警告："+report.summary.totalWarnings+"\n大小："+report.summary.totalSize+"\n時間："+report.summary.totalTime);
            if (report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("PC 測試版建置未成功，請查看 MR2FLY-PCPlayer-Build.txt。");
        }
    }
}
#endif
