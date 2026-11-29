# CODEX_INVESTIGATE — 三项只读排查（零文件修改）

请严格遵守 `AGENTS.md`（纯只读排查、不改任何文件、不跑 Unity 测试），用最少轮次返回精确事实（文件路径、行号、实测数据）：

## 排查 1：默认开光追闪烁 + 切换角色后又闪烁，但“手动关掉再开”立刻变正常
关键复现线索：
- 刚进 `RenderReview`（默认自动开了光追）时闪烁；用户手动把「光线追踪阴影」勾掉再勾上，**立刻完全不闪了**；
- 之后点击底部角色卡片切换另一个角色时，**又开始闪烁**；用户再手动把光追勾掉再勾上，**又立刻好了**！
请精准核查以下源码：
1. `Assets/Scripts/Presentation/Lobby/RenderReviewStage.cs`（构造、`Select()`、`SetRayTracingShadows()`、`Resize()`）与 `Assets/Scripts/Presentation/Lobby/RenderReviewScreen.cs`（光追开关回调与 `Select()` 调用顺序）；
2. `Packages/com.unity.render-pipelines.danbaidong/Runtime/RayTracing/RayTracingSystem.cs`、`RayTracingAccelerationStructureSystem.cs`、`Runtime/ScreenSpaceLighting/ScreenSpaceDirectionalShadowsPass.cs`、`Runtime/Utility/HistoryFrameRTSystem.cs`、`Runtime/PerObjectShadow/PerObjectShadowProjector.cs`、`PerObjectShadowFeature.cs`；
3. 查明：**手动 `false -> true` 触发了哪一段状态重置/重建，而“刚进场景默认开启”和“切换角色 `Select()`”漏掉了什么？**（例如：`PerObjectShadowFeature` 实体注册残留、`HistoryFrameRTSystem` 历史帧缓冲/帧计数未清、`RTAS` 未重置动态 SkinnedMeshRenderer 实例、`RenderTexture` 首次尺寸变化前已创建历史缓冲、或 `VolumeManager.instance.stack` 在首帧/切换帧未刷新等）。

## 排查 2：图 2 莉莉护士（`Assets/Content/Art/Characters/Aegis_Lily/Lily.fbx`）后脑半透头巾末端有一小块凝滞不动
用 Blender Python 只读检查 `Lily.fbx` 的头巾网格（半透明纱材质槽）：
1. 列出头巾网格全部涉及的骨骼名、每个骨骼关联的顶点数与最大权重、以及骨骼在 `Lily.fbx` 中的子骨数量与骨长（米）；
2. 对照 `Assets/StylizedCharacters/Runtime/HumanoidSecondaryMotion.cs`（`IsExportedJoint`、`node.childCount == 0`、`lowerLegHeightLimit`、`auto` 过滤）与 `SecondaryMotionSolver.cs`（`Degenerate = worldLen < 0.012f`、`CalibrateRestPose`、`SettingsFor`），**精准找出哪几根骨头或哪些头巾末端顶点没被物理驱动（或被锁死/退化）导致末端出现尖角凝滞！**

## 排查 3：索米（Suomi）PMX 资源清单与 DanbaidongRP 官方参考配置
1. 只读扫描 `E:\C\C\下载\model\索米原皮_by_少女前线2：追放_9520606628dd7a56ece79f0065603d76\索米原皮\` 下所有贴图与 `GirlsFrontline SuomiDefault.pmx`：
   - 用 `import_pmx_to_danbaidong.py` 的解析函数（只读不导出）打印索米 PMX 的全部材质列表（索引、原名、面数、贴图名、透明/双面标志、是否含 `eyeblend` / `HairSpec` / `RMO` / `Normal` / `FaceSDF` / 丝袜 / 皮肤区域）；
   - 打印索米 PMX 的人形核心骨骼与物理骨骼链概览（检查是否像 `LilyMain` 一样有 `D` 骨或特殊发/裙/披风骨名、以及是否带闭眼表情 Morph）；
2. 搜索 `Packages/com.unity.render-pipelines.danbaidong/` 内是否有官方索米（Suomi）材质/示例/文档残留参数（如 `_ShadowOffset`、`_HairSpec`、`Face`、`Stockings` 等参考值），以及核查项目现有 `Design/` 文档里关于 DanbaidongRP 飞书文档的模型处理要点。

## 输出格式
严格按 1 / 2 / 3 分节输出精确数据与结论，简洁直接，不要客套。
