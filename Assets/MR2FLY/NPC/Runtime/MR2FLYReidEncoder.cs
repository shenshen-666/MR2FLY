using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.Rendering;

namespace MR2FLY.NPC
{
    /// <summary>
    /// 行人再識別：把影像中一個人形框裁切成 128x256，同時算出
    /// 1. OSNet 的 512 維外觀特徵（已正規化，內積即相似度）；
    /// 2. 上半身與下半身的衣服顏色分布（色相／飽和度／明暗直方圖）。
    /// 只看像素，不讀取任何人物物件。
    /// </summary>
    public sealed class MR2FLYReidEncoder : System.IDisposable
    {
        public const int Width = 128, Height = 256, Size = 512;
        const int HueBins = 12, GrayBins = 3, Bins = HueBins * 2 + GrayBins;
        readonly Worker worker;
        readonly Tensor<float> input = new Tensor<float>(new TensorShape(1, 3, Height, Width));
        readonly RenderTexture crop = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "ReID Crop" };
        Texture2D readback;

        public MR2FLYReidEncoder(ModelAsset model, BackendType backend = BackendType.GPUCompute)
        {
            worker = new Worker(ModelLoader.Load(model), backend);
        }

        /// <summary>同步版本（會等 GPU，僅供測試工具與起飛前使用）。</summary>
        public float[] Embed(Texture source, Rect box, out float[] color)
        {
            Run(source, box);
            using var output = (worker.PeekOutput() as Tensor<float>).ReadbackAndClone();
            readback ??= new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            RenderTexture.active = crop; readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); readback.Apply(); RenderTexture.active = null;
            color = ColorSignature(readback.GetPixels32());
            return Normalize(output.DownloadToArray());
        }

        bool busy;
        float[] readyEmbedding;
        AsyncGPUReadbackRequest pendingColor;
        /// <summary>是否有已送出、尚未取回的比對。</summary>
        public bool Busy => busy;

        /// <summary>非同步版本：送出後每幀呼叫 TryCollect 取回，不阻塞主執行緒。</summary>
        public void Schedule(Texture source, Rect box)
        {
            Run(source, box);
            busy = true; readyEmbedding = null;
            pendingColor = AsyncGPUReadback.Request(crop, 0, TextureFormat.RGBA32);
            Fetch(worker.PeekOutput() as Tensor<float>);
        }

        // 讀回並複製一份輸出，避免 GPU 上的輸出張量在等待期間被重複使用而讀到錯的資料。
        async void Fetch(Tensor<float> output)
        {
            using var cpu = await output.ReadbackAndCloneAsync();
            readyEmbedding = Normalize(cpu.DownloadToArray());
        }

        public bool TryCollect(out float[] embedding, out float[] color)
        {
            embedding = null; color = null;
            if (!busy || readyEmbedding == null || !pendingColor.done) return false;
            embedding = readyEmbedding;
            if (!pendingColor.hasError) color = ColorSignature(pendingColor.GetData<Color32>().ToArray(), true);
            busy = false; readyEmbedding = null;
            return true;
        }

        void Run(Texture source, Rect box)
        {
            // 框補成 1:2 比例並稍微放大，避免拉伸變形。
            Vector2 c = box.center;
            float h = Mathf.Max(box.height, box.width * 2f) * 1.08f, w = h * .5f;
            float sx = w / source.width, sy = h / source.height;
            float ox = (c.x - w * .5f) / source.width, oy = 1f - (c.y + h * .5f) / source.height;
            Graphics.Blit(source, crop, new Vector2(sx, sy), new Vector2(ox, oy));
            TextureConverter.ToTensor(crop, input, new TextureTransform().SetCoordOrigin(CoordOrigin.TopLeft));
            worker.Schedule(input);
        }

        /// <summary>
        /// 衣服顏色分布：上半身（裁切高度 18–48%）與下半身（55–85%），只取中間 40% 寬度以避開背景。
        /// 每段為色相 12 格 ×（中、高飽和）＋ 3 格灰階，正規化後串成一個向量。
        /// </summary>
        public static float[] ColorSignature(Color32[] px, bool flipped = false)
        {
            var sig = new float[Bins * 2];
            Fill(px, sig, 0, .18f, .48f, flipped);
            Fill(px, sig, Bins, .55f, .85f, flipped);
            return sig;
        }

        static void Fill(Color32[] px, float[] sig, int offset, float top, float bottom, bool flipped)
        {
            int x0 = (int)(Width * .3f), x1 = (int)(Width * .7f), count = 0;
            for (int yy = (int)(Height * top); yy < (int)(Height * bottom); yy++)
            {
                // Texture2D／GPU 讀回的第 0 列在底部；裁切的「上方」是較大的列號。
                int row = Height - 1 - yy;
                for (int x = x0; x < x1; x++)
                {
                    var p = px[row * Width + x];
                    Color.RGBToHSV(p, out float hue, out float sat, out float val);
                    int bin = sat < .18f || val < .12f
                        ? HueBins * 2 + Mathf.Min(GrayBins - 1, (int)(val * GrayBins))
                        : Mathf.Min(HueBins - 1, (int)(hue * HueBins)) + (sat < .5f ? 0 : HueBins);
                    sig[offset + bin]++; count++;
                }
            }
            for (int i = 0; i < Bins; i++) sig[offset + i] /= Mathf.Max(1, count);
        }

        /// <summary>顏色相似度（0–1）：上下半身直方圖交集的平均。</summary>
        public static float ColorSimilarity(float[] a, float[] b)
        {
            float upper = 0, lower = 0;
            for (int i = 0; i < Bins; i++) upper += Mathf.Min(a[i], b[i]);
            for (int i = Bins; i < Bins * 2; i++) lower += Mathf.Min(a[i], b[i]);
            return (upper + lower) * .5f;
        }

        static float[] Normalize(float[] v)
        {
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
            if (readback != null) Object.Destroy(readback);
        }
    }
}
