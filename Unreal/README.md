# Line Puppy Duo — 3D 角色工程

用虚幻引擎（UE 5.8）重建的两只「线条小狗」3D 模型：

| 角色 | 网格 / 蓝图 | 说明 | 面数 |
|---|---|---|---|
| 白色小狗 | `SM_WhitePuppy` / `BP_WhitePuppy` | 奶油色团子身，举起左手拿一朵四瓣黄花 | 约 15.2 万面 |
| 棕色小狗 | `SM_TanPuppy` / `BP_TanPuppy` | 焦糖色，戴粉色项圈，双手各举一只粉心，单腿抬起 | 约 26.6 万面 |
| 小花 | `SM_WhitePuppy_Flower` | 四瓣黄花 + 绿茎绿叶（独立资产，可单独替换） | 约 3.2 万面 |

三个网格都已生成 5 级 LOD 与凸包碰撞体。

## 目录结构

```
Unreal/
├─ LinePuppyDuo3D/              # UE 工程
│  ├─ LinePuppyDuo3D.uproject  # 已启用 ModelContextProtocol / AllToolsets / PythonScriptPlugin / Interchange
│  ├─ Config/                   # 工程默认配置
│  └─ Content/
│     ├─ Characters/Meshes/     # SM_WhitePuppy, SM_WhitePuppy_Flower, SM_TanPuppy
│     ├─ Characters/Materials/  # M_ClayWhite / M_ClayTan / M_ClayBlack / M_ClayPink / M_ClayYellow / M_ClayGreen
│     ├─ Characters/Blueprints/ # BP_WhitePuppy, BP_TanPuppy
│     └─ Characters/Maps/       # L_Showcase（布光与展示场景）
├─ Tools/                       # 生成与装配流水线（纯 Python，无第三方依赖）
│  ├─ sdf.py                    # SDF 图元、平滑布尔、Marching Tetrahedra 等值面提取
│  ├─ puppies.py                # 两个角色的造型参数（球体/椭球/胶囊/圆环的平滑并集）
│  ├─ build_models.py           # 生成 .obj + .mtl
│  ├─ export_glb.py             # 同时导出 .glb（glTF 2.0）
│  ├─ obj.py / gltf.py          # 网格文件写出器
│  ├─ ue_mcp.py / ue_run.py     # Unreal 官方 MCP（127.0.0.1:8000/mcp）客户端
│  ├─ ue_refresh.py             # 一键重建：建模→导入→材质→蓝图→布光→LOD→截图
│  ├─ ue_capture.py             # 视口截图
│  └─ vision.py                 # 渲染图自动评估（mcode-tools 图像理解）
├─ Art/Reference/               # 参考原图（仓库根目录的两张 4096px 概念图）
└─ Art/Renders/                 # 最终渲染图
```

## 建模方法

角色不是手工多边形建模，而是用**有向距离场（SDF）**程序化生成：

1. 每只角色由若干球体 / 椭球 / 胶囊 / 圆环定义，用多项式 smooth-min 求平滑并集，
   得到没有接缝的黏土团子（头部与身体自然融合）。
2. 网格用 **Marching Tetrahedra** 等值面提取：每个体素立方体沿主对角线拆成 6 个四面体，
   拓扑上保证水密、法线朝外（`sdf.py` 内置流形与绕序自检：非流形边 0、绕序一致率 100%）。
3. 五官与配件（眼睛、鼻子、嘴、舌头、项圈、爱心、花）作为独立网格投射到身体表面，
   因此可以独立换材质、单独做动画。
4. 顶点法线由 SDF 梯度求得，着色平滑。

## 重新生成

```powershell
# 1. 生成网格（.obj/.mtl/.glb）
python Unreal\Tools\build_models.py
python Unreal\Tools\export_glb.py

# 2. 导入 UE、建材质/蓝图、布光、出图
#    需要 UE 5.8 已打开本工程并启动 MCP server：
#    UnrealEditor.exe LinePuppyDuo3D.uproject -ModelContextProtocolStartServer
python Unreal\Tools\ue_refresh.py
```

`ue_refresh.py` 会清空 `L_Showcase` 并重建：导入网格 → 指定材质槽 → 刷新蓝图组件 →
摆放角色与四点布光 → 生成 LOD → 保存 → 截图。
视口截图取两次（第一次为编辑器缓存的旧帧，第二次才是稳定画面）。

## 骨骼与动画

两只 AI 生成的 3D 模型（棕犬举双心、白犬举黄花）原本只是静态网格体。
`Unreal/Tools/rig` 这条流水线给它们绑上骨骼、蒙皮，并按桌宠的 13 个状态做出动作，
再烘成桌宠用的序列帧。

| 步骤 | 脚本 | 产物 |
|---|---|---|
| 建模分析 | `rig/analyze_mesh.py`、`rig/rig_report.py` | 连通分量、颜色聚类、三视图（纯 Python） |
| 绑定 | `rig/rig_skin.py` | 29 根骨骼 + 测地距离权重（`rig/rig_config.py` 里是关节表） |
| 动作 | `rig/rig_anims.py` | 13 个状态，整数谐波保证循环无缝 |
| 导出 | `rig/rig_export.py` | 带蒙皮与 13 段动画的 `.glb` |
| 导入 UE | `rig/import_rig.py` | SkeletalMesh / Skeleton / PhysicsAsset / 13 个 AnimSequence |
| 摆场景 | `rig/ue_setup.py` | `L_Showcase` 里的两只小狗 + `LS_Puppies3D_Showcase` |
| 渲染序列帧 | `rig/ue_sprite_studio.py`、`rig/ue_render_sprites.py`、`rig/SpriteBaker.cs` | `src/LinePuppyDuo.Rendering/Assets/3d/*.png` |

```powershell
# 1. 重新绑骨 + 导出（纯 Python，不需要编辑器）
python Unreal\Tools\rig\rig_build_skin.py tan
python Unreal\Tools\rig\rig_export.py tan Unreal\Tools\_out\rig\SK_TanPuppy.glb

# 2. 导入 UE（工程已经开了 Interchange）
UnrealEditor.exe LinePuppyDuo3D.uproject -ExecutePythonScript=Unreal\Tools\rig\import_rig.py -unattended -nopause -nosplash -log

# 3. 整理资产 + 材质 + 展示关卡（通过 UE 的 MCP 接口）
#    （重导入前先 python Unreal\Tools\rig\purge_puppy_assets.py 清掉旧资产）
python Unreal\Tools\rig\ue_setup.py restructure materials showcase

# 4. 渲染 13 态序列帧（蓝底 + 黑底两遍，再抠像）
python Unreal\Tools\rig\ue_sprite_studio.py
python Unreal\Tools\rig\ue_render_sprites.py all
python Unreal\Tools\rig\make_sprite_manifest.py
```

绑骨用的是**测地距离**：每个部位（躯干、头、耳、手臂、腿、尾巴）撒若干种子点，
在焊接后的三角网上做一次多源 Dijkstra，顶点按到各部位种子的测地距离加权；
部位内部再按骨链折线的弧长分配权重，关节处用 smoothstep 过渡。
爱心和花是刚体（按颜色整块绑定到道具骨），所以举起来不会拉扯身体。

抠像用两次截图：一次蓝底、一次黑底，
`alpha = 1 - (blue.B - black.B) / (底色蓝 - 底色黑)`，颜色取自黑底那张（底色为 0，颜色就是预乘值）。
两个背景都是自发光材质，编辑器里的网格、坐标轴、提示文字在两张图里完全一致，差值会把它们消掉。

## 材质

纯色黏土材质（Principled BSDF，BaseColor + Roughness 常量），无贴图：

| 材质 | BaseColor | Roughness |
|---|---|---|
| M_ClayWhite | 0.965, 0.955, 0.935 | 0.62 |
| M_ClayTan | 0.760, 0.545, 0.335 | 0.60 |
| M_ClayBlack | 0.040, 0.040, 0.043 | 0.30 |
| M_ClayPink | 0.950, 0.520, 0.600 | 0.42 |
| M_ClayYellow | 0.985, 0.790, 0.220 | 0.48 |
| M_ClayGreen | 0.300, 0.590, 0.250 | 0.52 |

## 已知取舍

- 面数偏密（白犬约 15 万面、棕犬约 27 万面）以保证黏土表面平滑；已生成 5 级 LOD。
- 角色为静态模型，没有骨骼与动画；举花 / 举心 / 抬腿是建模时的固定姿势。
- 渲染图取自**编辑器视口截图**，因此画面角落仍带 UE 的坐标轴指示器与灯光图标；
  在编辑器里按 `G` 切到 Game View，或关闭 Show > Sprites / Icons 即可得到干净画面。
- 五官是独立的球体 / 椭球网格，与头部相交处会出现较硬的阴影折痕，
  真要软黏土质感可给材质加 Subsurface。
