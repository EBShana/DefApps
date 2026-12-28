# DefApps — Windows 默认应用管理与防篡改守护

一个简洁美观的 Windows 10/11 原生风格桌面工具，用于统一查看、批量设置并锁定系统默认应用，防止其他软件静默篡改。

## 主要功能

- **Windows 11 Fluent 界面**：基于 `WPF-UI` + Mica 材质，自动跟随系统浅色/深色主题，虚拟化列表流畅滚动。
- **全面覆盖与自动发现**：内置常用及进阶格式，启动时自动扫描注册表中所有文件扩展名与 URL 协议（可自动识别数百项格式并按类型归类）。
- **智能候选软件发现**：综合 `OpenWithProgids`、`OpenWithList`、`RegisteredApplications`、`Applications\*\SupportedTypes` 与 `SystemFileAssociations`；支持同分类通用程序共享（如视频类中自动共享 `mpv.exe`），也支持直接点击文件夹按钮选择任意本地 `.exe`。
- **按分类批量设置**：支持对当前分类或筛选结果一键统一设置为指定应用，并可顺便自动加锁；优先使用各格式原生 `ProgId`。
- **双层防篡改保护**：
  - **静态权限锁（ACL）**：锁定注册表写入与删除权限，不影响系统正常双击打开文件。
  - **实时事件监听守护**：通过 `RegNotifyChangeKeyValue` 零轮询监听变更；检测到篡改时自动还原并重新加锁，弹出桌面通知并记录到 **防护日志**。
- **系统托盘与开机自启**：关闭窗口自动最小化到右下角托盘，支持 `--minimized` 静默开机自启。
- **配置备份与一键恢复**：将所有格式（含自定义后缀）的默认应用与锁定状态导出为 JSON 文件，重装系统或大更新后一键还原。
- **Windows 11 `UCPD` 兼容**：内置经过校验的 `UserChoice` 哈希算法；对于受微软内核保护限制直接写入的项目（如 `http` / `https` / `.pdf`），自动引导打开系统设置页。

## 运行环境

- Windows 10 / Windows 11 (x64)
- [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

## 编译与测试

```powershell
dotnet restore DefApps.sln
dotnet build DefApps.sln -c Release
dotnet test DefApps.sln -c Release --no-build
```

编译后的可执行文件位于：`DefApps/bin/Release/net8.0-windows/DefApps.exe`。

## 目录结构

- `DefApps/Models/` — 数据模型与分类定义
- `DefApps/Services/` — 扫描引擎、图标提取、哈希计算、ACL 锁、实时守护、托盘与备份服务
- `DefApps/ViewModels/` — MVVM 视图模型（`CommunityToolkit.Mvvm`）
- `DefApps/Converters/` — XAML 值转换器
- `DefApps.Tests/` — xUnit 单元测试与集成测试
