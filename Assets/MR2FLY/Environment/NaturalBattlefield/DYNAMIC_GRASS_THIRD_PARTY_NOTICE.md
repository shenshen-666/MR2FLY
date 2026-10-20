# 動態草來源與授權

本專案的 `MR2FLYDynamicGrassRenderer`、Placement Compute Shader 與 URP 草葉 Shader，採用並針對 Unity 6 / URP 17 重寫下列開源專案的「相機周圍 GPU 程序化生成」技術方向：

- Project: `Youssef-Afella/UnityURP-InfiniteGrass`
- Source: https://github.com/Youssef-Afella/UnityURP-InfiniteGrass
- Reviewed commit: `1e84189d886f9b451c3b3c5c8de3d17c92e66d5d`
- License: MIT

本地改寫不使用原專案的 Renderer Feature、範例 Scene、材質或貼圖；改為直接取樣 MR2FLY 的 Unity Terrain GPU 高度圖與 alphamap，並加入本專案的坡度排除、道路／河床排除、交叉多節草葉、程序化風場與無人機近地彎折。

## MIT License

Copyright (c) 2025 Youssef Afella

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
