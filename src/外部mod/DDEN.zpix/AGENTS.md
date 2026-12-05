# DDEN.zpix — 协作者说明

独立外部模组，L1 接入（不引用 `DDEN.Shared`，全部走反射/约定），参照 [ET修复约束](../ET-Fix/AGENTS.md)。

## 硬规则

1. **不改 `DDEN.Shared` 的既有成员**；需要新能力时在本目录内实现或走反射回退。
2. **`source/zpix.bundle` 是构建输入**，由 `assets/zpix.ttf` 经 UnityPy 生成；重新生成必须保持：Font 的 `m_FontData` 为完整 TTF 字节、`AssetBundle.m_Container` 含 Font 条目（否则 `LoadAllAssets<Font>()` 返回 0）。
3. **只影响 DDEN 管理器**：任何改动不得写 `GUI.skin.font` 之外的游戏 UI，也不得改 `PlayerCamera` 的皮肤。
4. **开关必须可逆**：开启写 `DdenUI.SetFont`/`GUI.skin.font`，关闭必须同时还原两者，否则界面残留自定义字体。
5. **像素字体清晰度**：图集纹理必须 `FilterMode.Point`，字体重建后要重新套用。

## 验证清单

- [ ] 单机：字体生效、关闭后立刻恢复默认、再开启立刻生效；
- [ ] 英文界面：`DdenConfigMetadata` 与 `DdenDocs` 文案无中文残留；
- [ ] 未安装 `DDEN.Shared`：插件加载不报错、无界面副作用；
- [ ] 旧版 `DDEN.Shared`（无 `SetFont`）：回退到反射路径仍生效；
- [ ] 反复开关 5 次：无 `补丁失败`、无重复样式累积。

## 已知边界

- 联机不涉及（纯客户端渲染）；
- 极低分辨率或非整数 UI 缩放下的像素清晰度未逐一验收。