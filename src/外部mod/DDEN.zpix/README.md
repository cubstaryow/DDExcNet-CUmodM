# DDEN.zpix

DDEN 管理器的像素字体渲染插件（L1 外部配置模组，单 DLL）。

## 作用

把 DDEN 管理器界面的字体替换为随插件内嵌的 **zpix** 像素字体。只影响 DDEN 管理器的 `GUIStyle`，不改动游戏其它 IMGUI 界面。

配置页在 DDEN 管理器内（段 `DDEN.zpix`）：

| 键 | 默认 | 说明 |
| --- | --- | --- |
| `Enabled` | true | 启用/关闭像素字体，切换即时生效 |
| `DebugLog` | false | 字体加载与样式替换的调试日志 |

## 实现要点

- **字体载体**：`source/zpix.bundle` 由 UnityPy 改写 QoL 的像素字体 bundle 而来——把 zpix.ttf 的完整字节写入 Font 资产的 `m_FontData`，同步 `m_FontSize=12`、`m_Ascent=10`、`m_Descent=-2`、`m_LineSpacing=12`，并在 `AssetBundle.m_Container` 补一条 Font 索引（否则 `LoadAllAssets<Font>()` 返回空）。
- **加载**：内嵌 bundle（LZMA，1.59 MB）解压到 `%TEMP%\DDEN.zpix\zpix.bundle`（带大小校验缓存）→ `AssetBundle.LoadFromFile` → `LoadAllAssets<Font>()`。
- **注入**：优先调用 `DDEN.Shared.DdenUI.SetFont(Font)`（DDEN.Shared 2.0.0+ 提供）；老版本回退到反射遍历 `DdenUI` 的 `GUIStyle` 静态字段。
- **清晰度**：图集纹理 `FilterMode.Point`、`anisoLevel = 0`，并订阅 `Font.textureRebuilt` 在重建后重新套用。
- **开关还原**：`DrawWindow` 前缀同时记录并还原 `GUI.skin.font`，否则关闭开关后 ScrollSkin 副本仍残留 zpix。

## 构建

```powershell
dotnet build src/外部mod/DDEN.zpix/source/DDEN.zpix.csproj -c Release -p:GameDir="<游戏目录>"
# 直接部署：
dotnet build ... -p:DeployOnBuild=true
```

`assets/zpix.ttf` 是字体原始文件，仅供重新生成 bundle 使用（不参与构建）。重新生成需 UnityPy：

```python
# 关键步骤：替换 Font.m_FontData 并补 m_Container 条目，详见本文件"实现要点"
```

## 兼容性

- 软依赖 `CasualtiesMP`（无）、`DDEN.Shared`（可选，缺失时用反射回退）；
- 未安装 DDEN.Shared 时插件仍会加载，但不会产生任何界面效果；
- 与其它 DDEN 模块无冲突（只读 `DdenUI` 的样式并设置字体）。

## 已验证 / 未验证

- ✅ 单机：字体替换生效、开关即时切换、英文界面无中文残留；
- ⚠️ 多人联机：未单独验收（本插件不涉及网络协议，仅客户端渲染）；
- ⚠️ 极低分辨率/非常规 UI 缩放下像素字体的清晰度未逐一验收。