# 文档目录

本文档集描述当前源码。历史对话、旧包哈希和旧部署结果不作为当前行为或当前测试结论。玩家请从 [README](../README.md) 开始。

| 读者／用途 | 入口 |
| --- | --- |
| 玩家说明 | [README](../README.md) |
| 本机环境、构建、部署与离线检查 | [development.md](development.md) |
| 提交、推送与套件发布 | [workflow.md](workflow.md) |
| 当前功能、证据与限制 | [features.md](features.md) |
| 每个性能读数意味着什么 | [perf-tracker.md](perf-tracker.md) |
| 组件独立版本、管理器与公共层适配要求 | [component-versions.md](component-versions.md) |
| 统一文字、双语、实验性／性能等级与外部显示桥 | [manager-ui-contract.md](manager-ui-contract.md) |
| 外部模组接入约定 | [cumodm-integration.md](cumodm-integration.md) |
| 当前使用的 CUCoreLib 接口与信任边界 | [cucorelib-api.md](cucorelib-api.md) |
| 自定义角色库 CUCharacterLib API 文档 | [cucharacterlib-api.md](cucharacterlib-api.md) |
| 龙裔扩展角色工程 | [DDEN.LoongNovaCharacter README](../src/DDEN.LoongNovaCharacter/README.md) |
| 自定义角色 Mod 交接状态单 | [character-mod-handoff.md](character-mod-handoff.md) |
| 随发布脚本使用的玩家说明 | [release-page.md](release-page.md) |
| 专服包安装说明 | [release/INSTALL.md](release/INSTALL.md) |
| 多协作者与各 agent 工作说明 | [agent.md](../agent.md) / [AGENTS.md](../AGENTS.md) |
| 当前变更与验证记录 | [CHANGE.md](../CHANGE.md) |
| 双语范围与后续方案 | [localization-plan.md](localization-plan.md) |
| 独立 ET 加热笼修复 | [ET-Fix](../src/外部mod/ET-Fix/README.md) |
| 独立工具撬石果修复 | [JDI-DDEN](../src/外部mod/JDI-DDEN/README.md) |

维护人员先读根目录 [agent.md](../agent.md)，选择 `agent/` 中对应协作者的工作说明，并阅读各源码目录的局部技术约束。根目录 `AGENTS.md` 是给工具发现用的简短索引。

## 统一口径

- v1.7.1 已移除并放弃玩家离场物品剔除广播；该方案实测无效，不再列为已修复或待验收功能。掉帧问题仍存在，原背包流程由 Together 负责。
- 无芯片核心现象：**主机开无芯片，客机仍有芯片**，涉及实际游戏规则和玩家状态。
- 非激进伤害修复：**补齐主机漏算的世界伤害倍率**；主机使用攻击客机的远端角色状态，不保证其他状态差异自动消失。
- 当前工作树已移除激进上报与穿戴兜底，只保留三分支基础世界倍率补算；旧开关不再生效，历史报告机制不能当作现有能力。
- 引擎版本不是游戏版本；版本检查目前针对 Together 5.5.5／5.5.6／5.5.8／5.5.9，不等于对所有游戏更新均已验证。
- 代码检查、实际游戏测试与真实联机结果分开记录；作者已在最新游戏环境完成实际功能测试，后续改动仍要按 [development.md](development.md) 的清单复测，不把“尝试修复”写成保证解决。
