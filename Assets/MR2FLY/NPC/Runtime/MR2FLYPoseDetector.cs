using System.Collections.Generic;
using Unity.InferenceEngine;
using UnityEngine;

namespace MR2FLY.NPC
{
    /// <summary>單一人形偵測結果（座標為輸入影像像素，原點在左上）。</summary>
    public struct PoseDetection
    {
        public Rect box;
        public float confidence;
        /// <summary>COCO 17 個關鍵點：x、y（影像像素，左上原點）與可見度 z。</summary>
        public Vector3[] keypoints;
    }

    /// <summary>
    /// 以 YOLOv8n-pose 模型只看畫面像素找出人形與骨架關鍵點，不讀取任何場景物件。
    /// </summary>
    public class MR2FLYPoseDetector : System.IDisposable
    {
        public const int InputSize = 640;
        const int Anchors = 8400, Rows = 56;

        readonly Worker worker;
        readonly float[] input = new float[3 * InputSize * InputSize];

        public MR2FLYPoseDetector(ModelAsset modelAsset, BackendType backend = BackendType.GPUCompute)
        {
            worker = new Worker(ModelLoader.Load(modelAsset), backend);
        }

        /// <summary>對一張影像推論。frame 需可讀取（Texture2D）。</summary>
        public List<PoseDetection> Detect(Texture2D frame, float minConfidence = .25f, float nmsIou = .45f)
        {
            int w = frame.width, h = frame.height;
            float scale = Mathf.Min((float)InputSize / w, (float)InputSize / h);
            int nw = Mathf.RoundToInt(w * scale), nh = Mathf.RoundToInt(h * scale);
            int padX = (InputSize - nw) / 2, padY = (InputSize - nh) / 2;
            FillLetterbox(frame.GetPixels32(), w, h, nw, nh, padX, padY);

            using var tensor = new Tensor<float>(new TensorShape(1, 3, InputSize, InputSize), input);
            worker.Schedule(tensor);
            using var output = (worker.PeekOutput() as Tensor<float>).ReadbackAndClone();
            return Decode(output.DownloadToArray(), scale, padX, padY, minConfidence, nmsIou);
        }

        Tensor<float> gpuInput, pendingOutput;

        /// <summary>是否有已送出、尚未取回的推論。</summary>
        public bool Busy => pendingOutput != null;

        /// <summary>
        /// 非同步推論：把 640x640 的感測影像直接在 GPU 上轉成張量並送出，不阻塞主執行緒。
        /// 之後每幀呼叫 TryCollect 取回結果。
        /// </summary>
        public void Schedule(Texture sensorImage)
        {
            gpuInput ??= new Tensor<float>(new TensorShape(1, 3, InputSize, InputSize));
            TextureConverter.ToTensor(sensorImage, gpuInput, new TextureTransform().SetCoordOrigin(CoordOrigin.TopLeft));
            worker.Schedule(gpuInput);
            pendingOutput = worker.PeekOutput() as Tensor<float>;
            pendingOutput.ReadbackRequest();
        }

        /// <summary>推論完成時回傳 true 與偵測結果（座標為 640x640 感測影像像素，左上原點）。</summary>
        public bool TryCollect(out List<PoseDetection> detections, float minConfidence = .25f, float nmsIou = .45f)
        {
            detections = null;
            if (pendingOutput == null || !pendingOutput.IsReadbackRequestDone()) return false;
            float[] o = pendingOutput.DownloadToArray();
            pendingOutput = null;
            detections = Decode(o, 1, 0, 0, minConfidence, nmsIou);
            return true;
        }

        static List<PoseDetection> Decode(float[] o, float scale, int padX, int padY, float minConfidence, float nmsIou)
        {
            var found = new List<PoseDetection>();
            for (int i = 0; i < Anchors; i++)
            {
                float conf = o[4 * Anchors + i];
                if (conf < minConfidence) continue;
                float cx = o[i], cy = o[Anchors + i], bw = o[2 * Anchors + i], bh = o[3 * Anchors + i];
                var d = new PoseDetection
                {
                    confidence = conf,
                    box = new Rect((cx - bw * .5f - padX) / scale, (cy - bh * .5f - padY) / scale, bw / scale, bh / scale),
                    keypoints = new Vector3[17]
                };
                for (int k = 0; k < 17; k++)
                {
                    int r = 5 + k * 3;
                    d.keypoints[k] = new Vector3((o[r * Anchors + i] - padX) / scale, (o[(r + 1) * Anchors + i] - padY) / scale, o[(r + 2) * Anchors + i]);
                }
                found.Add(d);
            }
            return Nms(found, nmsIou);
        }

        // 等比例縮放並以灰色補邊；Texture2D 的第 0 列在底部，張量第 0 列在頂部。
        void FillLetterbox(Color32[] px, int w, int h, int nw, int nh, int padX, int padY)
        {
            const float gray = 114f / 255f;
            int plane = InputSize * InputSize;
            for (int y = 0; y < InputSize; y++)
            for (int x = 0; x < InputSize; x++)
            {
                int idx = y * InputSize + x;
                int sx = x - padX, sy = y - padY;
                if (sx < 0 || sy < 0 || sx >= nw || sy >= nh)
                {
                    input[idx] = input[plane + idx] = input[2 * plane + idx] = gray;
                    continue;
                }
                int fx = Mathf.Min(w - 1, sx * w / nw);
                int fy = h - 1 - Mathf.Min(h - 1, sy * h / nh);
                var c = px[fy * w + fx];
                input[idx] = c.r / 255f;
                input[plane + idx] = c.g / 255f;
                input[2 * plane + idx] = c.b / 255f;
            }
        }

        static List<PoseDetection> Nms(List<PoseDetection> list, float iou)
        {
            list.Sort((a, b) => b.confidence.CompareTo(a.confidence));
            var keep = new List<PoseDetection>();
            foreach (var d in list)
            {
                bool overlap = false;
                foreach (var k in keep) if (Iou(d.box, k.box) > iou) { overlap = true; break; }
                if (!overlap) keep.Add(d);
            }
            return keep;
        }

        static float Iou(Rect a, Rect b)
        {
            float ix = Mathf.Max(0, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin));
            float iy = Mathf.Max(0, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
            float inter = ix * iy;
            return inter / (a.width * a.height + b.width * b.height - inter);
        }

        public void Dispose()
        {
            gpuInput?.Dispose();
            worker?.Dispose();
        }
    }
}
