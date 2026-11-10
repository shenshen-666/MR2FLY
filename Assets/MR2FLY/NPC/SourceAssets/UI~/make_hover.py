# Freesound #677861 "UI Button Click" by el_boss (CC0)：解碼 HQ 預覽 MP3、去掉 MP3 前置靜音，輸出 16-bit WAV
import aud, wave, struct, sys
src, dst = sys.argv[-2], sys.argv[-1]
snd = aud.Sound(src)
rate = int(snd.specs[0])
data = snd.data()            # (frames, channels) float
frames, ch = data.shape
peak = float(abs(data).max())
thr = peak * 0.02
start = next(i for i in range(frames) if abs(data[i]).max() > thr)
end = max(i for i in range(frames) if abs(data[i]).max() > thr * 0.5)
start = max(0, start - int(rate * 0.001))
end = min(frames, end + int(rate * 0.004))
fade = int(rate * 0.003)
gain = 0.4 / peak if peak > 0 else 1.0   # 峰值對齊舊的移入提示音（約 0.35~0.4）
with wave.open(dst, "wb") as w:
    w.setnchannels(ch); w.setsampwidth(2); w.setframerate(rate)
    out = bytearray()
    n = end - start
    for i in range(start, end):
        g = min(1.0, (end - i) / fade) if fade else 1.0
        for c in range(ch):
            out += struct.pack("<h", int(max(-1.0, min(1.0, data[i][c] * g * gain)) * 32767))
    w.writeframes(bytes(out))
print("HOVER rate", rate, "ch", ch, "frames", frames, "lead_ms", round(start / rate * 1000, 1), "len_ms", round(n / rate * 1000, 1), "peak", round(peak, 3))
