# CODEX_TASK — v26.2 三行级收口：消除 `MatchHud.cs` 训练场每帧字符串分配

## 0. 背景
v26 + v26.1 全部功能、3 张实拍图、开局 45 帧零周期闪烁（帽面均值相邻差 `0.09/255`、17/17 贴图 Mip 0）、自动换弹、回合补弹、入口收口与 2/2 PlayMode 守门项已全部通过 `gpt-6.2-sol (fast max)` 独立终审。
`sol` 停包的**唯一 1 处极小问题**：
- `Assets/Scripts/Presentation/Hud/MatchHud.cs` 中训练场 `phase` 文本每帧构造新插值字符串 `$"击倒 {match.PracticeKills}    爆头 {match.PracticeHeadshots}    V 切换视角"`，比改动前多分配约 `+20 B/帧`。

## 1. 极简修改要求（仅改 1 个文件：`Assets/Scripts/Presentation/Hud/MatchHud.cs`）
- 缓存上一次的 `PracticeKills`、`PracticeHeadshots` 与 `practice` 状态，仅在值实际变化或首次进入训练场时才更新 `_labels["phase"].text`（并在 `Hide` / 重置时清零缓存状态），使训练场常驻帧该处分配降至 **0 B/帧**（整体低于改动前基线）。
- 严禁改动任何其他文件、严禁关闭 DX12 GUI、严禁 `-batchmode`、严禁 `git commit/push`。

## 2. 定向验证（单会话、实时 `unityMCP`）
1. `refresh_unity` 编译通过，`read_console(types=["error"])` **0 错误**；
2. 用 `unityMCP/execute_code` 复测 `MatchHud.Present` 训练场连续稳态 20,000 次分配（确认 `phase` 字符串更新增量严格 `0 B`，总分配显著低于 `1,720,632 B` 旧基线），且击倒/爆头数变化时文本仍正确刷新为 `"击倒 X    爆头 Y    V 切换视角"`；
3. 恢复 `BroadcastStation.unity`（`isDirty == false`）。
