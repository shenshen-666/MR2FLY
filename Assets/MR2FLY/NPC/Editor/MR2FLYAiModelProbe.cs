using System.IO;
using System.Text;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEngine;

// 檢查 AI 模型的輸入輸出形狀，供開發時確認模型格式。
public static class MR2FLYAiModelProbe
{
    const string ModelPath="Assets/MR2FLY/NPC/Resources/MR2FLY/AI/yolov8n-pose.onnx";

    [MenuItem("MR2FLY/AI/Probe Pose Model")]
    public static void Probe()
    {
        var sb=new StringBuilder();
        var asset=AssetDatabase.LoadAssetAtPath<ModelAsset>(ModelPath);
        if(asset==null){ sb.AppendLine("找不到模型："+ModelPath); Write(sb); return; }
        var model=ModelLoader.Load(asset);
        foreach(var i in model.inputs) sb.AppendLine($"input {i.name} {i.shape} {i.dataType}");
        foreach(var o in model.outputs) sb.AppendLine($"output {o.name}");
        using var worker=new Worker(model,BackendType.GPUCompute);
        using var input=new Tensor<float>(new TensorShape(1,3,640,640));
        var t=Time.realtimeSinceStartupAsDouble;
        worker.Schedule(input);
        var outT=worker.PeekOutput() as Tensor<float>;
        using var cpu=outT.ReadbackAndClone();
        sb.AppendLine($"output shape {cpu.shape} first run {(Time.realtimeSinceStartupAsDouble-t)*1000:F1} ms");
        Write(sb);
    }

    public static void ProbeAndExit(){ Probe(); EditorApplication.Exit(0); }

    static void Write(StringBuilder sb)
    {
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/AI-Model-Probe.txt",sb.ToString());
        Debug.Log(sb.ToString());
    }
}
