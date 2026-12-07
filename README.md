# 修仙世界（xianxia-world）

一个开放世界修仙模拟：世界只设基本规则（天道物理 + 人趋利避害），交易、师徒、村镇等社会现象全靠涌现。

## 目录

- `docs/superpowers/specs/`：设计文档。先读《世界基本规则总表》`2026-12-07-world-basic-rules-design.md`，再按阶段读细化设计。
- `docs/superpowers/plans/`：各阶段实施计划。
- `XianxiaUnity/`：Unity 6（6000.6，URP）项目。
  - `Assets/Scripts/Rules`：天道规则（地形、气候、水、灵气、斗法、炼丹炼器……），不依赖 Unity。
  - `Assets/Scripts/Sim`：世界模拟（人、草木、食物、社会），不依赖 Unity。
  - `Assets/Scripts/Game`：3D 层（地形流式加载、世界俯视图、界面）。
  - `Tests/Sim`：无头测试，`bash XianxiaUnity/Tests/Sim/run.sh`（`bench big`、`pace`、`map` 等见 `T.cs`）。
- 根目录 `*.js / *.html`：早期网页原型。

## 未包含的内容

第三方素材（Megascans、Poly Haven 扫描、Unity Starter Assets、Unity URP 地形示例包、UniVRM）体积大且许可证不允许公开再分发，未上传。打开 Unity 项目前需自行导入，否则场景里会有缺失引用。规则层和无头测试不依赖这些素材。
