# AGENTS.md

本仓库的协作入口：

- 公共协作约定：[agent.md](agent.md)
- 协作者个人说明：[agent/](agent/)
- 文档索引：[docs/README.md](docs/README.md)
- 源码局部约束：[src/AGENTS.md](src/AGENTS.md)
- 玩家说明：[README.md](README.md)

动手前先读当前用户任务、[agent.md](agent.md)、对应身份说明中的分工和工作边界，以及要修改目录内的 `AGENTS.md`；身份不明确时不认领或改写其他协作者的个人说明。

## 按需读取

- 先看分支和改动摘要，按任务查阅对应模块的约束及文档小节。同一任务中已读且未变化的内容不重复加载。
- 从根目录用 `rg -n -m 5 "关键词" src/模块 --ignore-file .gitignore` 定位，按行取上下文。查文件优先用 `git ls-files`。不要默认展开构建目录、反编译参考或整份日志。
- 默认运行 `pwsh -File tools/run-tests.ps1` 检查兼容性。按改动用 `-Filter` 加测，完整回归用 `-Full`。只输出摘要和失败原因，细节查对应日志。
- 交接记录列出改动、验证结果和未测范围。切换无关任务时可用这份摘要另开会话。
