# EnhancedTools.Rewrite

- 用户明确授权由临时重写目录迁入本目录。原 ET 代码与资源保留原归属；不要将它描述为完全原创实现。
- 独立外部模组；不硬依赖 DDEN.Shared 或管理器。GUID、物品 ID、存档字段保持稳定；程序集和交付 DLL 统一 EnhancedTools.Rewrite。
- 原始配方在 Source/EnhancedTools/CustomRecipes.cs；覆写与深度优化分别在 RecipeOverrides/DeepRecipes，不把深度规则写回原始定义。
- MP 客机采用主机临时设置，不写回 ConfigEntry。CCL 快照中先应用配方模式，再导入配方与主机索引；不同连接的缓存快照不可重放。未知协议必须明确提示。
- 组件、翻译和原外部资源均在 Resources；原资源字节不擅改。商业游戏／第三方 DLL 不入库。
- 在 Git Bash 运行 build.sh all（可传游戏路径）。脚本不部署、不操作游戏进程；两种输出均为 EnhancedTools.Rewrite.dll，只能安装其中一种。
- Checks/RecipeTests 为自有模拟，不能代替 Unity／Together 实测。检查后更新 README/CHANGE 的实测边界。
