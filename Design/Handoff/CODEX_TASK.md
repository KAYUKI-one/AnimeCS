# CODEX_TASK — v16b: 对标 DanbaidongRP 官方飞书文档精确对齐索米（眼睛 EyeBlend/视差 + 丝袜透肉质感 + 服装 PBRMask + 头发高光）

> 遵循 `AGENTS.md` 防耗额铁律：**严禁运行 Unity 命令行或 `git commit`**，仅精准修改以下白名单并做 Python 纹理/脚本验证。

## 飞书官方文档核实参数（必须 1:1 落实到索米）

1. **索米眼睛三件套（`DanbaidongRP/PBRToon/Eye` + `DanbaidongRP/PBRToon/EyeBlend`）**：
   - **`Suomi_Eye` (`DanbaidongRP/PBRToon/Eye`)**：开启官方视差参数 `_ParallaxScale = 0.143f`、`_MaskEdge = 0.8f`、`_MaskEdgeOffset = 0.2f`（保留透亮蓝虹膜与干净 `Suomi_EyeWhite` 象牙眼白）。
   - **`Suomi_Transparent_EyesPlus` (`eyeAdd`)** & **`Suomi_Transparent_EyeShadow` (`eyeShadow`)**：
     - 检查 `PBRToonEyeBlend.shader:81`（`return half4(col.rgb * _Color.rgb, _Alpha);`——该 Shader 不乘 `col.a`，直接用贴图 RGB 做混合！）：
       - 核查 `Suomi_Transparent_EyesPlus.png` 和 `Suomi_Transparent_EyeShadow.png`（原 `c_SuomiSSR01_eyeblend.png`）在各自 UV 区域的 RGBA 值；
       - 用 Python（并同步写入 `import_pmx_to_danbaidong.py` 的 `suomi` profile 确保可复现！）将：
         - `Suomi_Transparent_EyesPlus.png` 烘焙为黑底预乘高光图（`rgb = rgb * alpha`，`alpha = 1`，非高光区纯黑 `0,0,0`），材质切到官方 **`DanbaidongRP/PBRToon/EyeBlend`**，`_MainTex = Suomi_Transparent_EyesPlus.png`，`_BlendSrc = 1 (One)`、`_BlendDst = 1 (One)`、`_BlendOp = 0 (Add)`、`_ZWrite = 0`、`_Alpha = 1`、`_Color` 按实际亮度调至柔和通透星芒（如 `0.75~1.0`）；
         - `Suomi_Transparent_EyeShadow.png` 烘焙为白底正片叠底图（`rgb = lerp(1, rgb, alpha * strength)`，非阴影区纯白 `1,1,1`，上眼睑柔影干净不压死），材质切到官方 **`DanbaidongRP/PBRToon/EyeBlend`**，`_MainTex = Suomi_Transparent_EyeShadow.png`，`_BlendSrc = 2 (DstColor)`、`_BlendDst = 0 (Zero)`、`_BlendOp = 0 (Add)`、`_ZWrite = 0`、`_Alpha = 1`、`_Color = Color.white`，渲染队列 `3000`。
   - **眉毛/睫毛透刘海**：核对 `Suomi_Lash`（`PBRToon/Face`）的 `Eyelash` 透明 Pass 开关与 `_Alpha`（官方文档示例 `0.568`）+ `FLAG_EYELASH`。

2. **索米丝袜（`Suomi_WhiteStockings` -> `DanbaidongRP/PBRToon/Stockings`）**：
   - 检查 `CharacterShading.cs` / `DanbaidongMaterialPreset.cs` 中 `Suomi_WhiteStockings` 的 `Stockings Properties`（`_StockingsPow`、`_StockingsColorInside`、`_StockingsColorOutside`）及 `_NormalMap` / `_NormalScale` / `_PBRMask`（确认 `Suomi_WhiteStockings_RMO.png` 是否已正确映射为 `R=Metallic, G=Smoothness, B=AO`，避免粗糙度当光滑度用！）。
   - 调校出官方视频里的立体通透白丝/奶丝质感：
     - 腿部正面迎光中心（`_StockingsColorInside`）微微透出温暖瓷白肤色与柔和丝光；
     - 腿部轮廓转折处（`_StockingsColorOutside`）呈略深更密的柔灰白/冷暖奶白织物密度（`_StockingsPow` 约 `2.0–2.4`），让大腿与膝盖呈现出清晰的圆柱体积、微弱织物法线起伏与丝绒质感，不再像平涂米色管子！

3. **索米衣服 / 金属 / 毛绒（`Suomi_Cloth1`、`Suomi_Metal_Cloth2`、`Suomi_Cloth_Lanterns`、`Suomi_Cloth_Fur`）**：
   - 核查 `DanbaidongLookMaps.cs` 对索米原生 GFL2 `_RMO.png`（少前2源贴图通道 `R=Roughness, G=Metallic, B=AO`）是否准确转换为 DanbaidongRP `_PBRMask`（`R=Metallic, G=Smoothness=1-R, B=AO`）并正确挂到材质的 `_PBRMask` 和 `_NormalMap` 槽（以及 `_NormalScale`、`_Metallic`、`_Smoothness` 不被压扁！）。
   - 对标官方文档 PBRToon 基准：`_DirectOcclusion = 0.10`，`_DirectRimWidth = 2.4f`，`_PunctualRimWidth = 2.6f`；让蓝白战术外套的缝线/褶皱法线、黑灰枪包皮革/哑光织物、对讲机天线/腰带扣/雪花发卡的金属高光、以及雪白蓬松毛绒耳罩/裙边各自材质区分鲜明、立体感强（类似官图和视频质感），且零塑料油光。

4. **索米金发高光（`Suomi_Hair` -> `DanbaidongRP/PBRToon/Hair`）**：
   - 对齐官方文档 `HairSpec` 参数：`_AnisotropicSlide = 0.11f`、`_AnisotropicOffset = 0.01f`、`_BlinnPhongPow = 3f`、`_SpecMinimum = 0.10f`（保留 v16 调好的浅香槟金发色与柔和明亮丝绒高光色，确保天使环清透丝滑不过曝）。

## 白名单
- `ArtSource/Blender/import_pmx_to_danbaidong.py`（同步 `eyeblend` 预烘焙逻辑）
- `Assets/Content/Art/Characters/GFL2_Suomi/Suomi_Transparent_EyesPlus.png` & `Suomi_Transparent_EyeShadow.png`
- `Assets/Editor/CharacterShading.cs`、`Assets/Editor/DanbaidongCharacterPipeline/DanbaidongMaterialPreset.cs`、`Assets/Editor/DanbaidongCharacterPipeline/DanbaidongLookMaps.cs`
- 勿改动其他 4 位已验收达标角色的参数。完成后精简汇报。
