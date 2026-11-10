using Unity.InferenceEngine;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 行人再識別（OSNet）：把影像中一個人形框裁切成 128x256，輸出 512 維外觀特徵（已正規化）。
    /// 兩個人的特徵做內積即為外觀相似度（-1～1），只看像素，不讀取任何人物物件。
    /// </summary>
    public sealed class MR2FLYReidEncoder : System.IDisposable
    {
        public const int Width = 128, Height = 256, Size = 512;
        readonly Worker worker;
        readonly Tensor<float> input = new Tensor<float>(new TensorShape(1, 3, Height, Width));
        readonly RenderTexture crop = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "ReID Crop" };

        public MR2FLYReidEncoder(ModelAsset model, BackendType backend = BackendType.GPUCompute)
        {
            worker = new Worker(ModelLoader.Load(model), backend);
        }

        /// <summary>從 source 影像（box 為左上原點的像素座標）裁出人形並計算外觀特徵（同步）。</summary>
        public float[] Embed(Texture source, Rect box)
        {
            // 框補成 1:2 比例並稍微放大，避免拉伸變形。
            Vector2 c = box.center;
            float h = Mathf.Max(box.height, box.width * 2f) * 1.08f, w = h * .5f;
            float sx = w / source.width, sy = h / source.height;
            float ox = (c.x - w * .5f) / source.width, oy = 1f - (c.y + h * .5f) / source.height;
            Graphics.Blit(source, crop, new Vector2(sx, sy), new Vector2(ox, oy));
            TextureConverter.ToTensor(crop, input, new TextureTransform().SetCoordOrigin(CoordOrigin.TopLeft));
            worker.Schedule(input);
            using var output = (worker.PeekOutput() as Tensor<float>).ReadbackAndClone();
            var v = output.DownloadToArray();
            float n = 0; foreach (var x in v) n += x * x;
            n = Mathf.Sqrt(Mathf.Max(n, 1e-12f));
            for (int i = 0; i < v.Length; i++) v[i] /= n;
            return v;
        }

        /// <summary>最近一次的裁切影像（供驗證截圖）。</summary>
        public RenderTexture LastCrop => crop;

        public static float Similarity(float[] a, float[] b)
        {
            float s = 0; for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
            return s;
        }

        public void Dispose()
        {
            input.Dispose(); worker.Dispose(); crop.Release();
        }
    }
}
