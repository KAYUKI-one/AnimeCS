# v24 动画自然度同行评审共识

**主控与独立同行评审一致建议，先修 Mishty 的腕部旋转中心，再用五人的真实骨链决定枪位。** 上身片段负责肩线、屈肘和呼吸。第一、第三人称各自选择初始枪位，最后用同一套双手约束贴合。这样可以沿用当前单相机、单角色、单世界枪，也给“轻度 IK”设出可测的标准。《火线少女》09:12 的分层依据来自 v23 原片记录，KINEMATION 官方也给出了先采样姿势、再叠程序动作、最后解 IK 的顺序。[v23 原片记录](E:/project/AnimeCS/Design/Handoff/CODEX_SCOUT_V23_BV_FPS.md) · [KINEMATION 官方说明](https://kinemation.gitbook.io/scriptable-animation-system/workflow/profiles-and-layers)

## 一、四项关键纠偏

1. **35.7 cm 量到了 Mishty 的前臂扭转骨。** 该骨距真掌还有 **9.60 cm**。当前 `Arm.Solve` 在这里写入整个掌面旋转，`WristTarget` 又把这里到中指根的 **15.83–15.87 cm** 当作掌长。真掌到中指根只有 **6.28–6.30 cm**，扭骨、真掌都实际参与蒙皮。这解释了为什么中指可以贴枪，前臂中段却仍可能出现折腕。按 `35.7/55` 统一缩枪，会把错误的旋转中心也带进新方案。[Mishty 映射](E:/project/AnimeCS/Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx.meta:313) · [现有腕目标与求解](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs:239)

2. **只删 `FitShoulder` 会让短臂脱握，调 `.375/.22 m` 也会漏掉有枪托的武器。** `ShoulderPad` 分支会覆盖前伸公式。用 Mishty 的序列化静姿、眼高 1.62 m、水平腰射、零动作代入 `fold44`，左肩到目标真腕需 **70.2 cm**，可用链长 **45.26 cm**。若强制枪托点也位于 5 cm 近面前，仅前后方向就需 **57.45 cm**。这是可复算的几何反例，实战超距仍须逐帧量。同行初议让副手沿护木回滑，核对原握点 `<12 mm` 的合同后，撤回了默认滑握方案。[枪托分支](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs:69) · [fold44 锚点](E:/project/AnimeCS/Assets/Content/Data/Weapons/fold44.asset:27) · [接触测试](E:/project/AnimeCS/Assets/Tests/EditMode/MovementAndRigTests.cs:375)

3. **清零头颈两条曲线解决不了肩线。** `Hold` 以权重 1 覆盖躯干、头和双臂。`Stand--Idle` 的源节点名为 `Female_Terraformer_A`。对源骨链做前向求解，601 个采样点中，左右上臂根连线相对水平为 **−7.20° 至 −2.76°**，同期双眼连线只有 **−0.95° 至 +1.75°**。`AnimeIdle` 的肩线近乎水平，骨盆线却有 **−3.21° 至 −1.60°** 的自然倾斜。应分别校准脸、肩和胸廓。双肩是否整体耸高，要看目标角色颈根到双肩的相对高度。[v24 侦察](E:/project/AnimeCS/Design/Handoff/CODEX_SCOUT_V24.md) · [上身遮罩](E:/project/AnimeCS/Assets/Editor/LocalBodyBake.cs:39) · [Hold 绑定](E:/project/AnimeCS/Assets/Editor/FpsPresentationBake.cs:407)

4. **走跑枪轨与画面下沿的前臂抖动有两条驱动路径。** 普通满速已采 `Sprint`。被观看席用 `_watch` 采第一人称动作，但实战双手始终调用 `Pose(view:false)`。腰射用相机眼锚，跳过现有锁骨和双手共移；开镜随即切回肩锚。与此同时，步态仍在移动真实肩窝，肘部又被固定方向重建。即使冻结枪轨，前臂仍有抖动的几何条件。应在固定鼠标、恒速横移时同时跟踪枪和可见袖口。[动作采样](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponActionPose.cs:118) · [观看席与眼锚](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/AppearancePresenter.cs:303) · [双臂求解入口](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs:107)

## 二、五角色骨链实测

单位为 cm。肩宽取左右 `UpperArm` 根的直线距离。上臂和前臂分别量到肘、再到 `.meta` 映射的 `Hand`。源尺寸由 FBX `BindPose` 与蒙皮 `TransformLink` 交叉核对，导入侧数值由 `.meta` 序列化骨架逐级合成。**五人均映射了左右 `Shoulder`。**

| 角色 | 肩宽 FBX / `.meta` | FBX 左上臂＋前臂 | FBX 链长 左 / 右 | Chest / UpperChest 映射 | 双侧 Hand 映射 |
|---|---:|---:|---:|---|---|
| Mishty | 19.96 / 19.96 | 21.25＋14.40 | 35.66 / 35.65 | 均缺，源有 Chest | `Bone_wrist_twist_L_38 / R_53`。[映射](E:/project/AnimeCS/Assets/Content/Art/Characters/GFL2_Mishty/Mishty.fbx.meta:313) |
| Suomi | 22.86 / 23.35 | 19.03＋22.92 | 41.95 / 41.95 | 有 / 缺 | 双侧真掌，上游有腕扭骨。[映射](E:/project/AnimeCS/Assets/Content/Art/Characters/GFL2_Suomi/Suomi.fbx.meta:219) |
| Lily | 23.95 / 23.95 | 19.66＋25.83 | 45.49 / 45.49 | 有 / 有 | 双侧真掌。[映射](E:/project/AnimeCS/Assets/Content/Art/Characters/Aegis_Lily/Lily.fbx.meta:209) |
| LilyMain | 22.28 / 22.42 | 20.27＋22.05 | 42.32 / 42.32 | 有 / 有 | 双侧真掌，上游有腕扭骨。[映射](E:/project/AnimeCS/Assets/Content/Art/Characters/Aegis_LilyMain/LilyMain.fbx.meta:186) |
| Rover | 27.01 / 27.01 | 25.13＋23.62 | 48.75 / 48.75 | 有 / 有 | 双侧真掌。[映射](E:/project/AnimeCS/Assets/Content/Art/Characters/Aegis_Rover/Rover.fbx.meta:740) |

Mishty 量到真掌的左右链长为 **45.26 / 45.25 cm**。LilyMain 的序列化导入链长为 **42.58 cm**。旧简报中的 **30.99 cm 肩宽、55.04 cm 臂长属于 Terraformer**。运行时应从绑定实例取尺寸，尤其要保留 Suomi、LilyMain 的源资产与导入姿势差异。[Terraformer 骨架](E:/project/AnimeCS/Assets/Content/Art/FPS/ThirdPerson/Terraformer/Stand--Idle.anim.fbx.meta:223)

## 三、可直接转工单的联合方案

1. **`FpsPresentationBake.cs`、`Locomotion.controller` — 烘一个可重复生成的持枪底姿。** 在公共入口 `ApplyFpsLocomotion` 一对一更新 `Hold` 的 `Idle` 子片段，兼容现有按名取片段的调用。保留 `Stand--Idle` 的屈肘、前臂朝向与呼吸。按归一化相位采样 `AnimeIdle`，用它校准胸侧弯、锁骨抬落、头颈侧倾的中心值，再叠回适量原曲线起伏。五人各采一次 IK 前的脸部水平线、肩高与双腕位置。下身继续由 `LocomotionPose` 的真实速度、八向步态和原地转身驱动，现有 28% 腿部修正只负责侧向步态。[烘焙入口](E:/project/AnimeCS/Assets/Editor/FpsPresentationBake.cs:397) · [移动与转身](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/LocomotionPose.cs:29)

2. **`WeaponGripRig.cs`、`CharacterRig.cs` — 校准真掌和胸椎。** 绑定时沿食、中、小指近节的共同祖先核对真掌、蒙皮和掌面轴。Mishty 用物理 `LeftHand/RightHand` 作双骨末端，在真掌施加屈腕，前臂扭骨保留纵向扭转。其余四人直接使用已映射真掌。新增程序旋转须在 `BeforeAnimation` 恢复，尤其是 Animator 未必逐帧重写的真掌。`Look()` 为 Mishty 优先采用已核实位于 `Spine` 与颈、双肩之间的物理 `Chest`。缺骨时把份额分给去重后的胸廓链；完整链保持 yaw 合计 `1.00`、pitch 合计 `.95`。同一 `Spine` 重复入链会污染上帧恢复值。[Look 与姿势恢复](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/CharacterRig.cs:205)

3. **`WeaponGripRig.cs` — 双手约束同一把原尺寸枪。** TP 从本帧动画的主手中指根、肩线和枪托求初始枪位。FP 从相机空间构图求初值，横向参考本角色半肩宽，高低和前伸参考眼肩差与真实臂长。固定候选枪朝向后，在 Animator 局部空间求离初值最近的枪体平移 `t`，使两侧同时满足 `|t + oᵢ − Sᵢ| ≤ 0.94 Lᵢ`。`oᵢ` 是扣除掌偏移后的腕目标，`Sᵢ` 是本帧真实肩窝，`.94` 是给肘留弯的起始值；同时检查双骨最小折叠距离。需要时让锁骨相对源姿势前旋至多 **8°**，再复算两手。交集为空时回退动作偏角或重校该枪型底姿。实战 FP、TP 的 `UpperArm.localPosition` 程序写入数均为 **0**。换弹跟随活动弹匣，刀与投掷物只锁主手，双手设备也走可达性检查。[各持物分支](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponGripRig.cs:83)

4. **`AppearancePresenter.cs`、`WeaponActionPose.cs`、`LocalGame.cs` — 稳住画面，留住动作。** 接地走跑只对混合前的 `Run/Sprint` 位移和角度乘 `.33`，满侧移 Bank 改为 `−.72°`，AFP 只缩移动项；Idle 呼吸、开火、换弹各用自己的幅度。被观看席用同帧、叠加 AFP 前的视角驱动瞄准和鼠标惯性，避免镜头步态再次进入手部。腰射和开镜的初始枪位连续过渡，每帧仍从真实肩窝复核可达性。肘极向量取自本帧动画肘在肩腕轴垂面上的投影；接近伸直时沿用上帧同侧方向，换席或重生时重置。平滑作用在枪位偏好和肘方向，双手接触在本帧完成。[动作与惯性](E:/project/AnimeCS/Assets/Scripts/Presentation/Characters/WeaponActionPose.cs:18) · [镜头步态](E:/project/AnimeCS/Assets/Scripts/Presentation/Match/LocalGame.cs:981)

### 验收门槛

- **姿态与蒙皮。** 五人平视站姿采满一个 `Hold` 周期，建议脸部侧倾均值绝对值 ≤2°、峰值 ≤3°。同帧比较 IK 前后，上臂根局部位移增量为 0。常态持枪时，建议动画真腕到最终腕目标的修正量 P95 ≤臂长的 10%，超出即回调底姿。对肩腋内外骨共同影响的网格边比较前后长度，建议附加伸长 P95 ≤10%，另查最差帧的肩窝塌陷、袖口裂缝与前臂反折。
- **接触与画面。** 五人覆盖腰射、开镜、前跑、横移、站蹲与换弹，重点组合为 Mishty × `street20/fold44`。锁定时双侧中指根至原握点最大误差 `<12 mm`，换弹充分释放时左手距原支撑点 `>50 mm`。固定鼠标、1080p 恒速横移，建议可见袖口高于 6 Hz 的抖动 RMS ≤2 px、翻肘 0 次。俯仰极限和贴墙时，用 **5 cm** 近面检查本应入画的手、袖、枪身三角形，近裁断面入画 **0 帧**。屏外枪托按跨入视口的部分检查。
- **定向回归限三项。** EditMode `EachDisplayMeshUsesItsOwnContactsOnBothArmRigs`；PlayMode `BothFactionsShareTheEyePlaneAndFlashFollowsTheWorldWeapon`、`CameraHeightClearsACoveredMuzzleInBothStances`。分别守住双手接触、共用角色与枪且火光距枪口 `<2 mm`、站蹲眼点越过掩体的命中行为。第一项传 `eye=null`，后两项也没有运动袖口或近裁网格断言，因此上面的实战取样是视觉放行依据。[握点测试](E:/project/AnimeCS/Assets/Tests/EditMode/MovementAndRigTests.cs:344) · [视角与枪口测试](E:/project/AnimeCS/Assets/Tests/PlayMode/PracticeAndOpticsTests.cs:114) · [眼点测试](E:/project/AnimeCS/Assets/Tests/PlayMode/PawnMovementTests.cs:149)

**改动文件**　0。目标文件 [CODEX_ARCH_DEBATE_V24.md](E:/project/AnimeCS/Design/Handoff/CODEX_ARCH_DEBATE_V24.md) 读取时为 0 字节，按只读要求，报告正文交付于此。  
**定向验证**　执行了 `rg -n`、`Get-Content -LiteralPath`、`python -B -`。完成 5/5 角色 FBX 与 `.meta` 核对、两段源动作 601/181 个采样点复算，以及 `fold44` 几何反例独立复核。Unity、编译与自动化测试均未运行。  
**未决**　五人的实机肩腋蒙皮、袖口抖动、极端俯仰近裁及两组 PlayMode 测试结果仍待验证。