# 2B 美术源文件与提示词

## 中子星伴星 · 蓝白脉冲星

内置 ImageGen 以 [1.3.0 的原图](neutron_star.png) 为编辑对象，以 [黑洞](../preview/level.png) 为风格参照。新版 [母图](neutron_pulsar.png) 为 1254 × 1254 的透明 PNG。星核保留手绘弧光，蓝白磁场弧从两极向两侧回卷，与黑洞金橙色盘面区分。

[Bake.cs](../tools/Bake.cs) 读取新母图，导出 [独立透明贴图](../textures/ink/neutron.png) 与 [游戏图集](../SingularitySupplier/art/neutron.png)。图集 4 × 4 共 16 帧，单帧 160 × 160。星核旋涡、磁场弧和双极喷流各自改变亮度，透明轮廓固定。沿用现有 0.40 格显示框、椭圆半径 0.78 × 0.34 格、角速度 1.45 rad/s 与前后遮挡顺序。

[单星](../preview/companion.png) · [三星](../preview/companion_three.png) · [停靠](../preview/companion_docked.png) · [60 fps 视频](../preview/companion.mp4)

在项目目录运行 `pwsh -NoProfile -File tools/verify.ps1 -Companion` 可复现。视频从游戏图集取帧，黑洞固定，按 60 fps 播放两周共 520 帧，流光周期取整便于循环。未演示游戏内的派单、镜头和背景畸变效果。

<details>
<summary>内置 ImageGen 提示词</summary>

```text
Use case: stylized-concept, game sprite refinement. Image 1 is the edit target: a rough vector placeholder for a neutron star companion. Image 2 is the high quality finished black hole that this new star will orbit, provided for style ONLY. Create ONE finished original neutron star sprite, full front view, isolated on a transparent square canvas, ready for compositing into the same side-view 2D game. Only the little neutron star, no black hole, no scene.

Redesign the shape of the placeholder for a more organic fluid glowing pulsar silhouette. Preserve an upright vertical axis at 12 and 6 o'clock. Enlarge the dense round core so its diameter equals about 43% of the total asset height. A POWERFUL white-hot luminous blue-white stellar sphere with swirling, painterly cyan and rich sapphire plasma flowing over its surface like curved bands on a tiny spinning sun. The heart of the sphere glows warm ivory white, shaded luminous turquoise and sky blue around the limb, deeper ultramarine at the lower edge. One elegantly tapered curved white highlight plus a small short glint near upper left. The surface is textured with just a few beautiful smooth sweeping flame-like curved currents that convey rotation. Two opposed narrow polar jets of bright, white-hot ice blue plasma: tall slender tapered luminous spires, rooted organically in the surface and flowing to fine points exactly aligned above and below. On each side a single swept luminous crescent of electric azure magnetic plasma leaps from near one pole and curves gracefully around toward the other pole in two elegant lateral lobes. Shape the magnetic arcs like calligraphic brushstrokes, taper and vary their thickness, small slim transparent negative spaces between sphere and side arcs. Keep them compact and distinct. No rigid concentric circles, metallic framework, straight triangle spears, orbital path line, compass, lens flare starburst or horizontal Saturn ring.

Render with the same skillful hand-painted cartoon finish as Image 2. Match its crisp dark aubergine ink outline around silhouette, rounded glints, silky light bending and fine, softly streaked gas that blends into the primary shapes. Make the palette cool as a clear companion to the warm black hole, from indigo blue to bright cyan-white. Clean, iconic at 44px. Bold, rich, restrained, charming, polished. Prioritize shape clarity. Exact centered spherical star at (50%,50%), near vertical symmetry, balanced left/right. Full sprite occupies 86% of canvas height and about 60% of width. Plenty of empty clear space all around. No external haze or halo beyond the ink outline. No stars, sparks, particles, gradients outside the silhouette, lens flares, shadows, text or border. True transparent PNG with antialiasing.
```

</details>

## 1.2.2 引力透镜与盘面融合

构建读取 [基座](dock.png)、[盘面母图](singularity_flow.png) 和 [1.2.1 独立视界](horizon_121.png)。[轮廓](singularity.png) 和 [手绘细节](singularity_detail.png) 是 1.2.1 的输入。所有美术修订使用内置 ImageGen。图中尺寸是生成目标，实际比例以 [构建](../tools/Bake.cs) 和 [校验](../tools/Verify.cs) 为准。

根据 [NASA 吸积盘可视化](https://science.nasa.gov/svs/black-hole-accretion-disk-visualization/) 中近侧与背侧光路的关系，后方的光线在上方拱起，在下沿形成压缩的弧光。保留左右对称的游戏造型与深色外轮廓。前后盘共用连续的气体纹理，分件时各自保留遮挡余量。只借鉴光路形态，未采用外部图片或对相对论辐射做数值求解。

### 弧线试稿

以 1.2.1 配准合成图为输入，试稿的分层感较强，最终构建未采用。

```text
Use case: precise-object-edit. Image 1 is the original transparent game sprite to refine. Make ONE local, subtle change to the far-side glowing accretion disk: make gravitational lensing slightly more apparent both above AND below the existing black circle. Keep this design, warm hand-inked cartoon rendering and pose. Do not redesign.

Retain the exact 1536x1024 transparent canvas, the same centered registration at (768,512), wing tips at x=39 and x=1497, the perfectly ROUND pitch-black unbroken event horizon of the same diameter, and its thin glowing white photon rim. LOCK the foreground ribbon as is, including its height at y=580. Outer tips, entire foreground disk, black circle, scale, camera and rich orange coloring are unchanged.

Focus on the four places where the horizontal disk meets the circle. The existing top and bottom read a little like a static circular border. Paint the far-side light streams there so the eye can follow a continuous, graceful S curve from the horizontal wings sweeping in and curling STEEPLY up and over the upper edge of the shadow, then a slightly subtler inverted echo swept down and under its lower edge. Give the impression that the back edge of the disk is being gravitationally bent and seen again as a compressed secondary image underneath. On the upper arc, draw one distinctive slender tapering butter-gold highlight curving from the shoulder around the crown, with a warm ochre-orange tapered crease just under it, nested alongside the existing ivory rim. Echo this with a finer crescent of light under the black circle that flows out toward both shoulders of the disk. The light streaks must bend WITH the lensed disk, tighter as they near the horizon. Local compression and variation of curvature, so the arcs don't look like concentric stripes. Curl the shoulder contours slightly more inward where they turn the corners into the two wings. Only a very slight lift at the crown (about 9 pixels, to y=232) and the lower arc (about 5 pixels to y=785). Keep both arcs close to the shadow. Maintain the existing short, glossy cartoon highlights, continuous silky gradients, rich thin plum ink outline, graceful bilateral symmetry, beautiful clear hand drawn game icon and the same amount of detail on the outer wings. Make the subtle bending easy to read at thumbnail size.

No light or texture inside the pure-black circle. No change to the straight horizontal viewing angle. No extra full rings, no parallel striped layers, no separate floating strokes, no haze or bloom beyond the outline. No additional objects, no stars or particles, no text, no background. Transparent PNG with clean, sharp antialiased edges.
```

### 弯曲轮廓

以同一合成图为输入得到 [轮廓参考稿](singularity_lens.png)，保留四个弯曲过渡的位置。

```text
One local refinement to the original game sprite in image 1. Preserve the same 1536 x 1024 transparent canvas and alignment. The image shows a small black hole with a golden accretion disk. It needs a hint more gravitational lensing curvature. Portray how the distant side of the flat disk is pulled up over the black hole AND down underneath it. It must be possible to trace the motion with the eye from far left, up and around the black hole and down again to far right.

Specifically repaint the four junctions on the sides of the circle. Give the upper AND lower glowing flow paths a more dramatic, graceful ogee shape: approach horizontally from the left and right tips, then pinch IN very close to the sphere, turn very steeply upwards and downwards to wrap around the black shadow, then fan back out and arch across the top or the underside. The silhouette should now have a deeper concave curve at each of the four junctions. On either side pull the outer contour INWARD toward the black circle by about 24 pixels, just at those necks. Use flowing golden, ivory and honey-orange licks of light to articulate this motion. A slim tapered ivory-gold stream should split from each side of the flat wing and climb with that S-bend up along the outside of the crown in one elegantly flowing curlicue. Have a fainter, thinner inverted echo of the disk curve under the bottom of the black hole. These light streams should have varying thickness, tapered ends and curve into the original beautiful brushwork. Keep the smooth gradients, chunky rounded glints, hand inked plum outline. Avoid a stack of concentric graphic rings.

LOCK EVERYTHING ELSE: the black void stays pitch black, round and centered, with an identical diameter of 416px, identical position centered at x768 y512. Keep the exact thin, white photon ring on its edge. Maintain the close arcs of light hugging the top and bottom, crown near y=235 and base near y=785. Same gently curved narrow front ribbon on the near side across the lower part of the black circle, centered at y=580. Maintain original tapered wings, width, left and right tips at x=39 and x=1497. Keep perfect bilateral symmetry. Same horizontal orientation, no tilt, same clear clean miniature cartoon sprite, isolated, genuine transparent PNG, no exterior haze or bloom, no detached marks or objects, no text.
```

### 最终盘面

图一为上一步的弧线与原分件合成的试稿，图二为项目原有的 [早期气体纹理](../textures/black_hole.png)。最终使用 [singularity_flow.png](singularity_flow.png) 的盘面。构建时去掉外晕，保持独立视界的原始直径与清晰边界。

```text
Use case: precise-object-edit. Image 1 is the sprite to edit. Image 2 is a painting reference for the fluid flow of luminous gas ONLY. Use the geometry and clean hand-inked cartoon game sprite style of image 1 exclusively. Keep exact horizontal axis, canvas registration (1536 by 1024), shape and proportions of image 1. The black circle is perfectly black, unchanged, center (768,512), diameter 416 pixels; same gently dipping narrow luminous foreground crossing at y=580, same flat tapered tips left and right at x=39 and x=1497. Keep the distinctive pinched-in concave shoulders where the upper and lower lens arcs curve into the wings. Keep the height of the top and bottom contours, and the extra delicate dark plum keyline AT THE VERY OUTERMOST SILHOUETTE ONLY. No light outside this outline, the background is fully transparent.

The objective is unity. Remove the laminated / stacked ring effect in image 1. Relight the interior of the accretion disk as one glowing flow of hot gas, using the natural light bending of a slightly inclined thin accretion disk in an astrophysical black hole visualization by NASA as a guide. Dissolve every DARK seam between the outer arcs and the inner halo into smooth flowing gradients from warm deep amber at the outside through honey orange and pale yellow to luminous ivory near the shadow. NO white outline riding on top of a second dark outline, no raised metal piping, no detached stripe along the silhouette, no dark paths between layers. The upper and lower arches are images of the same gas that forms the flat disk. Give the sense that light from the far side of the disk sweeps continuously around the top and compresses tightly underneath. At the four shoulders, let the broad light of the wings flow directly into the curved light of the arches with a smooth S bend and subtle swirl, carefully feathered, no seam and no division in color or value. Make the high arch a little more luminous, the lower image a softer, thinner amber reflection. Keep just one narrow, clean ivory highlight at the edge of the sharp black circle and let it melt into the orange. Shape the bright side glints into a few elegant, tapering curved marks like gently sheared light painted into the disk, whiter toward the inside. Preserve enough of image 1's punchy, distinctive hand drawn golden highlights on the crown and wing tips to read at game scale. Soften the hard stripes on the foreground plane to a cohesive glowing sheet with one broad highlight and subtle fine directional filament detail like the motion of image 2. Aim for controlled, rich painterly shading within a sharp hand-inked silhouette, both clarity and subtle detail. No hard multiple concentric bands, stepped gradients, multiple nested circles, parallel lines, flat featureless blur, speckle or noise. Keep the image crisp.
Single isolated original game asset on a truly transparent background. No exterior glow, no bloom or fuzzy aura like image 2, no stars, scenery, added objects, text or framing.
```

## 0.2.1 盘面细节修订

图一为 0.2.0 配准后的静态合成，图二为第一版手绘风格母图 singularity_ink.png。构建时沿用 0.2.0 的遮罩和视界，在发光盘面上采样新稿的配色与笔触。生成图外晕不进入图集。最终效果见 [水平静帧](../preview/level.png) 与 [转向对照](../preview/bank.png)。

```text
Use case: precise-object-edit. Edit image 1 (the current transparent original black hole game sprite) in place. Image 2 is an earlier draft provided as a STYLE ONLY reference for the charming inked detail, not a silhouette guide. Deliver exactly one updated transparent sprite at 1536x1024 with the very same pose, registration and proportions as image 1.

LOCK THE GEOMETRY OF IMAGE 1. Preserve every contour in image 1, including the sharp narrow, tapered outer wings, flat horizontal orientation, original height and position of the slender dipping foreground ribbon, exact round solid pitch black center, its size, and the close-fitting thin top and bottom arcs. The black hole remains centered at 768,512. Each wing length from the edge of the black circle to the tip equals 1.3 black-circle DIAMETERS, same as image 1. Edge-to-edge silhouette spans x=39 to 1497 and y=241 to 781. Do not move the object or change scale. The foreground ribbon crosses below center at y=580 and must stay slim. Preserve all transparent negative space. Do not add anything outside the current outline.

Only enrich the INTERIOR artwork of the glowing orange-gold accretion disk to match the warm hand-drawn cartoon highlights and shadow accents of image 2. The goal is a polished miniature game sprite, readable at 192px. Richly illustrated, beautifully crisp stylized inkwork. Retain the existing silky gradient body and dark aubergine fine outer keyline of image 1. Add deliberate graphic details that are clearly visible: a short chubby curved warm-white specular brush mark on the outer gold crown, a few small tapered buttery yellow reflection dashes curving along the top and lower arcs; on both wings curve the luminous front and rear edges toward each other into a foreshortened ellipse as in image 2. Give both tips a curved cream glint with a smaller dash, a short tapered amber-coral shadow swoosh in the trough of each wing, and a thin golden accent along the warm orange underside of the front band. Use varied length strokes following the shape, a handful of graceful broken highlights, little flourishes of calligraphic hand-inked shadow, vivid saturated honey highlights and warm burnt-orange shadow. A nice clean sense of flowing plasma. Keep smooth color transitions between these vivid localized cartoon accents. No repetitive striped stacking, no hard concentric bands, no thickening of the top or bottom arches. Flat jet-black featureless core inside a fine ivory photon ring. Maintain visual balance and bilateral symmetry.
Transparent PNG. No external haze or bloom outside the silhouette. No stars, sparkles, dust, flecks, noise, grain, particles, objects, backdrop, lettering, symbols, guides, UI or mechanical parts.
```

## 基座

```text
Use case: stylized-concept. Create one ORIGINAL single 2D side-view building sprite, transparent PNG, square canvas. A late game micro-singularity containment and supply dock for an underground colony management game. Whimsical hand-inked industrial sci-fi cartoon with strong confident slightly uneven dark aubergine outlines, chunky rounded shapes, cel shaded flat pastel painted metal, neatly placed three-tone shadows and bright specular strokes. Readable as a 3 tiles by 3 tiles icon. Straight-on orthographic side elevation, no visible top, no isometric perspective, centered, flat horizontal floor. 
Design: a hefty low wide generator cabinet base taking up the lower third, wide twin dark rubber feet on the same floor, cream enamel panels, a compact central cyan segmented charge gauge with a small yellow lightning bolt, orange copper coil and two pink-red power cables. On either side two beautifully drawn chunky curved mechanical containment arms rise high from the base, wrapping in toward each other at their tips like a horseshoe cradle, leaving a wide gap at the very top. Ivory porcelain magnet modules with honey-yellow hazard bands, steel-blue graphite joints, violet shadow accents, amber glowing coil strips facing inward. Symmetrical overall silhouette, some asymmetrical panel and cable details. It is an EMPTY docking station. Leave a spacious, completely TRANSPARENT round open void in the upper middle between the two arms for a separately rendered floating object. The gap must be wide enough for a sphere half the width of the building. No sphere or black hole inside, no energy field. Keep every component attached, clean graphic silhouette, uncluttered polished finish. 
Asset requirements: full outline surrounded by at least 6% clear transparent margin on all sides, square-ish total silhouette. No floor shadow, no floor, no wall, no environment, no characters, no words, no numbers, no logos, no lettering.
```

## 黑洞线条和配色

```text
Use case: style-transfer
Image 1 is the black hole sprite to redraw, its geometry, camera, center, scale, perfectly horizontal symmetric pose, 3:2 landscape canvas, silhouette of the upper arc, lower arc, wide band across the lower black part and margins must remain precisely registered. Image 2 is ONLY the style reference for a matching sprite. Do not include the machine or any parts of it, draw ONLY the black hole itself.
Art direction: a super crisp high-definition inked 2D colony-game sprite, exactly matching the illustrated game building in image 2. Replace photographic nebulous glow with purposeful, sharply separated bands of cel-shaded hot plasma, broad tapered graphic streams, dark aubergine outer contour with a confident thick line comparable to the outline of the base, rich burnt orange accent lines, honey gold and vivid amber flowing ribbons lit with ivory and brilliant white highlights. Some smooth gradients inside the bands just as in image 2. Crisp antialiased cutout edges. A completely opaque pure BLACK round void, NO reflection. Keep the high white-gold continuous photon ring, sweeping broad smooth lensing arc above, bright lower return arc and curved accretion disk in front, black gap below that disk. Readable even as a tiny sprite. All curves smoothly connected. Keep image 1 size, disc width about 70% of canvas, centered black circle diameter 24% of canvas width. 
Avoid: external glow, blur, fog, haze, sparks, stars, separate decoration, faces, limbs, metallic hardware, machinery, dock, text, logo, background. TRUE transparent background. Just one standalone original miniature black hole.
```

## 盘面和视界占比

```text
Use case: precise-object-edit. Image 1 is the sole edit target. Redesign the proportions of this horizontal black hole game sprite to make it MUCH WIDER AND SLIMMER. Keep the same illustrated polish, inked deep plum outer keyline, pure black center, luminous white-gold rim, warm amber-orange, crisp transparent silhouette. 
Important new geometry: 1536 x 1024 landscape transparent canvas. The ENTIRE artwork should fit within the MIDDLE 38% of the frame vertically, leaving the upper 31% and lower 31% fully transparent. Very long, graceful, fine, horizontal near-edge-on disk extending from x=80 to x=1456. A smaller true circular black central shadow exactly 300 pixels in diameter centered at x=768 y=512, only 22 percent of the width of that disk. Thus the whole disk is almost FIVE TIMES AS WIDE as the diameter of the black circle. Wide luminous wings to both sides, exactly level, centered, symmetrical. 
Thin down the accretion arc ABOVE and BELOW the black hole dramatically. Both arcs must HUG THE SPHERE TIGHTLY with only a SLENDER continuous white-gold-orange glowing border about 25 pixels thick curving around the circle. Absolutely no large dome of layered rings above or below. The near arc of the disk is a sharp, smoothly curved thin ribbon of gold passing across the lower third of the shadow, with a clear black gap between this band and the lower photon ring. Replace the heavy concentric stripes and distinct color steps with ONE SMOOTHLY SHADED SILKY DISK SURFACE with continuous blended warm gold-to-orange volume and small elegant tapered highlights. No hard stripes, no stacked bands. 
Do NOT blur the outer contour. Keep a razor sharp dark plum drawn outline along the entire outer silhouette matching the inked style of this sprite. No halo outside the sprite, no smoke, no stars, no mechanical parts, no stand or lettering. Transparent PNG.
```

## 光弧和盘面过渡

```text
Use case: precise-object-edit. Keep this exact polished standalone illustrated black hole sprite, super clean smoothly blended gold disk, plum ink outline, sharp edge, warm highlights and true transparent background. Adjust ONLY the proportion of the central circle. Enlarge the black circle and its closely fitting very thin white gold rim together by 28 percent. It is currently 232 pixels across and should be 300 pixels across, extending approx x=618 to x=918 on a 1536x1024 canvas. Keep the very thin contour hugging the sphere around the top and bottom; do not add any other bands. Leave the ends of the flat disk where they are, so the wingspan is still 1360 pixels. Blend the disk smoothly into the sides of the new bigger circle with a natural shallow rise. Retain the thin curved ribbon covering the lower third across the front, which bends slightly downward toward its center and runs continuously into the wings. Pure opaque jet black shadow. Exactly horizontal symmetric and centered. Crisp cutout transparent, no exterior glow. No stripes, no hard steps of color within the surfaces. No other objects, writing or decorations.
```

## 缩短两翼并增厚上下弧

```text
Use case: precise-object-edit. The reference is an original black hole sprite to refine. Preserve its flawless smooth blended shading, clean restrained detail, sleek warm gold-orange accretion disk, sharp dark plum keyline and ivory-gold glints, solid black center, balanced symmetric horizontal view, same width of sprite and 1536x1024 landscape canvas. 
Change proportions only. The wings are too long and the top and bottom rims are too thin. Make the center a little larger and the two arcs noticeably thicker. Specifically the pure black circular void should have a 374 pixel diameter (=28% of total width of the sprite). Center at x768 y512. Extend the bright rim at the TOP and BOTTOM so it is about 55px thick at top and bottom (roughly double the thickness shown in the reference), giving a total outer height of 486 pixels from y269 to y755. Both top and bottom arcs should be close fitting with smooth gradients and an elegant white glint fading to orange at the edges. Both lateral wings should be symmetrical, EACH extending just 1.3 times the diameter of the black center outward from the rim of the void to the pointed tip. Wings should look gracefully curved and rounded at the tips. Make the near ribbon across the lower part of the shadow a little wider, curving down slightly toward the middle. The entire sprite's proportions must be approximately 2.8 times wider than it is tall.
Silky continuous disk surface. No hard striped bands of colour. Clean antialiased outer outline, no exterior glow or fog. No new details, no words, no other objects. Background fully transparent PNG.
```
