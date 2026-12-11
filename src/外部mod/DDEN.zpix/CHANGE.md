# DDEN.zpix 变更记录

## v2.3.1 · 2026-12-05

- 修复关闭「启用」后字体不还原：`DrawWindow` 前缀记录并还原 `GUI.skin.font`，与 `DdenUI.SetFont(null)` 一起生效。

## v2.3.0 · 2026-12-05

- 配置项变更即时生效（`Enabled.SettingChanged`）：开启重新挂载、关闭立即清除，无需重启。
- `PatchAll` 增加已补丁标记，反复开关不再重复打补丁。
- 补全英文文案：配置项影响与使用方法共 14 条全部覆盖。

## v2.2.0 · 2026-12-05

- 新增 DDEN 配置页（L1 约定）：`DdenConfig/DdenTitle/DdenSummary/DdenSetLanguage/DdenLocalize/DdenConfigMetadata/DdenDocs`，中英双语。
- 优化：bundle 解压按大小缓存，避免每次启动写盘；订阅 `Font.textureRebuilt` 在字体重建后重新套用点采样；`GUI.skin.font` 值不同才赋值；移除周期性扫描。

## v2.1.0 · 2026-12-05

- 改用 `DDEN.Shared.DdenUI.SetFont(Font)` 正式接口挂载，老版本自动回退反射。

## v2.0.2 · 2026-12-05

- 修复 bundle 容器缺失导致 `LoadAllAssets<Font>()` 返回 0：为 `AssetBundle.m_Container` 补 Font 索引。

## v2.0.0 · 2026-12-05

- 改用 AssetBundle 承载 zpix：UnityPy 把 zpix.ttf 完整写入 Font 资产的 `m_FontData`（LZMA 压缩 1.59 MB 内嵌 DLL），摆脱对系统字体安装的依赖。
- 即真正可渲染的 Font 资产，替代此前 `CreateDynamicFontFromOSFont` 的占位字体。

## v1.0.0 · 2026-12-05

- 首版：尝试用系统字体名创建 dynamic font 并注入 `DdenUI` 样式。