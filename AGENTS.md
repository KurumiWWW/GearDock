# GearDock 项目协作规则

## 项目入口

- [解决方案](GearDock.slnx)
- [应用](src/GearDock/GearDock.csproj)
- [测试](tests/GearDock.Tests/GearDock.Tests.csproj)
- 主界面和设置窗口位于 `src/GearDock/`。
- 设备协议适配器位于品牌子目录，设备列表与选择逻辑位于 `DeviceCatalog.cs`。

在项目根目录使用 `dotnet build GearDock.slnx` 构建，使用 `dotnet test GearDock.slnx` 运行测试。

## 界面设计

修改界面前阅读[界面设计规范](docs/design-style.md)，调整视觉约定时同步更新该文档。品牌 SVG 按实际接入的设备添加，当前包括雷蛇、赛睿和 PlayStation。标志与设备名称共用前景色，缺少标志时不保留空位。

## 维护说明

README 用于项目介绍、运行说明和开发交接。界面规则维护在 `docs/design-style.md`，其他专项技术说明按需放在 `docs/`。
