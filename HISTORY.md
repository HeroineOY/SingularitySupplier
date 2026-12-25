# 奇点供应 · 早期美术记录

阶段 1 与 2A 已通过审查。以下保留旧版的美术说明、验收数据和原始提示词。当前图集、构建入口和验收说明见 [2B 说明](README.md)。

[循环播放](preview/loop.html)　·　[直接打开 MP4](preview/motion.mp4)　·　[查看拆层与静态合成](preview/layers.png)

## 动效验收

视频为 1920 × 1080、60 fps，共 16 秒。左侧为深底放大图，右上为浅底，右下按每格 128 px 显示。三个画面共用姿态与流光时间，镜头跟随幅度不同。网格下方的 192 px 标尺表示水平时的主体宽度。

| 时间 | 动作 | 观察重点 |
| --- | --- | --- |
| 0–2 秒 | 悬停 | 视界中心固定，前后盘面流光持续推进 |
| 2–5.6 秒 | 上升、下降、回到原高度 | 全程水平，无横向摆动 |
| 5.6–8.4 秒 | 右飞、制动 | 右侧下沉至约 18°，减速后回正 |
| 8.4–12.4 秒 | 左飞、制动 | 左侧下沉至约 18°，检查盘带与光子环交界 |
| 12.4–16 秒 | 右飞返回、悬停 | 回到原点，检查流光跨循环的连续性 |

## Unity / ONI 渲染方案

三层共用 **1536 × 1024** 画布、中心锚点 **(768, 512)**，归一化为 **(0.5, 0.5)**。保留透明边距，禁用独立裁边。按原图主体宽 1084 px 对应 1.5 格换算，整张矩形约 2.126 × 1.417 格。

| 从后到前 | 内容 | 姿态 |
| --- | --- | --- |
| [01_lens.png](textures/layers/01_lens.png) | 上下引力透镜弧、盘背与外围辉光 | 跟随盘面倾角 |
| [02_horizon.png](textures/layers/02_horizon.png) | 黑色视界与连续光子环，遮挡区沿用对侧环面采样 | 只跟随位置，保持直立 |
| [03_disk.png](textures/layers/03_disk.png) | 前景盘带，暗部按覆盖率分离 | 与后层同轴、同角 |

- **姿态**　用横向速度比例设定目标角。在 Unity 的 Y 轴向上坐标中，Z 角为 `-18° × clamp(vx / 巡航速度, -1, 1)`。采用临界阻尼，角频率 12 rad/s。左右飞行时前后盘共用一次求解结果。减速后收敛到 0°，纯升降保持水平。参考 [Orbit.cs](tools/Orbit.cs) 的 `Track`。
- **混合**　文件保存直通 Alpha。建议一次绘制一个共享材质矩形，按盘面坐标采样前后层，按未旋转的局部坐标采样视界。旋转前先换算为等尺度的像素坐标。颜色纹理以预乘方式过滤，使用 `前 + 后 × (1 − 前.a)` 依次合成，输出用 `Blend One OneMinusSrcAlpha`。只预乘一次，保留纯黑遮挡。静态校验以 PNG 的 8 位颜色值为准，在线性项目中需先明确混合空间再比色。
- **流光**　[orbit.png](textures/flow/orbit.png) 是相位数据，随盘面采样。关闭 sRGB 转换、颜色预乘和透明边缘处理，A 通道也存数据。用 `(rgba × 255 − 128) / 127` 解码。RG、BA 分别点乘两组正余弦，16 秒内分别走 8、21 个波峰周期，对应外圈 4 转、内圈 7 转。光子环另走 6 周，微脉动 5 周。仅调制已有光亮，不改变遮挡。相位和倾角可按实例传入，贴图与材质共享，运行时无需逐帧生成 PNG。具体采样见 [Sprite.cs](tools/Sprite.cs)。

## 验证与复现

重新读取导出的三张 PNG，在 0° 关闭流光后合成，所有可见 RGB 和全图 Alpha 与原图的最大通道误差均为 **0**。在 −18° 至 +18° 逐度检查，中心半径 190 px 内没有透底。全片 960 帧的投影范围均在画面内。第 16 秒与第 0 秒的主体渲染结果一致，视频省略重复的末帧。

在本目录运行 `pwsh -NoProfile -File tools/render.ps1` 可重新导出构件、校验图和视频。脚本使用 Windows .NET Framework 编译器与 FFmpeg，仅供离线预览。加 `-Stills` 可只重建构件与校验图，并在 `tools/work/` 生成抽检帧。原图只读。

## 阶段 1 · 已认可的基础贴图

[基础贴图](textures/black_hole.png)　·　[深浅背景与比例预览](preview/review.png)　·　[生成母图](source/black_hole_master.png)

![深浅背景及 1.5 格比例示意](preview/review.png)

### 比例与导出

- 预览采用模拟网格，每格 128 px。按 Alpha ≥ 128 的主体宽度 1084 px 折算，图中主体宽 192 px，即 1.5 格。淡光晕可越过标线。整张含留白的 PNG 对应约 2.13 × 1.42 格。尚未在游戏内加载。
- 正式贴图为 1536 × 1024 的 RGBA PNG。以黑洞中心为锚点，右半幅按原分辨率镜像排布，Alpha 的 2–252 区间线性映射到 0–255，两端截齐。母图保留原始颜色和透明通道。
- 导出检查通过。左右镜像像素完全一致，中心四像素均为 `#000000FF`。全透明边距左、右各 145 px，上 140 px，下 201 px。上方引力透镜弧较高，因此上下留白不同。

<details>
<summary>内置 image_gen 生成与修订提示词</summary>

### 初稿

```text
Use case: stylized-concept
Asset type: One high definition transparent PNG sprite for a tiny hovering black hole in a side-view game. Landscape 3:2 frame. No scene.
Primary request: A beautiful miniature realistic gravitational singularity with a jet-black circular shadow, a very bright ivory-white and molten gold photon ring, and a smooth, hot, luminous amber-orange accretion disk warped by gravitational lensing into a bright arch over the hole and a distinct smaller return arc underneath. Physically inspired cinematic VFX, a clean iconic read at thumbnail scale.
Composition: Precisely centered on the canvas. Viewed near edge-on with just enough elevation to see the surface of the disk. PERFECTLY LEVEL left-to-right at zero roll. The left and right halves must mirror each other in shape, color and brightness. A fully opaque pure-black void fills the ring and is about one third of the visible sprite's width. The near sweeping ribbon of gas goes just in front of the lower edge of the black hole. Above and below, the lensed far side flows continuously into both arms of the disk. Clearly resolved, silky concentric streams, hot white-gold inner edges grading to richly saturated tangerine and a feathery warm outer bloom. The disk should have visible depth and softly shaded volume, broad and smooth. Compact elliptical tips taper softly into nothing. Restrained delicate detail.
Scene: true transparent alpha, including soft falloff in the luminous halo. Keep the black center solid, opaque black. All light including the outer ends of the disk must fade to transparency well inside the frame. Leave at least 12% empty transparent margin on each side.
Avoid: any tilted orbit, asymmetrical flaring, diagonal axis, a thin straight line for a disk, dark backing or matte, stars, dots, sparks, planets, nebula scenery, jets, mechanical parts, lens flare streaks, logos, lettering, checkerboard pattern or graphic outlines. Just one isolated glowing black hole.
```

### 在初稿上修订透明边缘与光晕

```text
Use case: precise-object-edit
Image 1 is the edit target, one black-hole sprite. Refine its transparency and edge glow for clean compositing on both light and dark backgrounds. Keep the entire central object, realistic smooth curved disk surface, warm orange/gold/white palette, black circular core with its white photon ring, the separate visible lower lens arc and upper arc. Carefully preserve the clean negative space of opaque BLACK below the foreground ribbon, the exact horizontal 0° disk angle, centered left-right mirror symmetry, same scale and 3:2 landscape framing.
Correct the alpha: pure solid jet BLACK #000000 at full opacity (alpha 255) in the shadow inside the ring. The outermost bloom should be airy, soft, luminous light amber blending into transparency, no smoky brown mist or dark matte around the disk. Make that external bloom a little more compact, with the softly tapered ends fading to zero alpha entirely inside the canvas, generously padded with clear transparent margin on all four sides. Real transparent background PNG. Preserve the fine bright flowing streams of gas. No lettering, stars, points of light, flares, extra shapes, or backing.
```

</details>
