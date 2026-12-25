# WfToolbox 1.1.0.2 OpenWF 版

源码与发行版：https://github.com/Pro332798/WfToolbox

基于本 fork 更新后的 1.1.0 源码（`1832bd24`）移植 OpenWF 接入，保留新版工具箱功能。本软件与 Merframe 独立运行、独立配置，无需启动 Merframe。

## 使用

1. 启动本机 SpaceNinjaServer，再登录 OpenWF 游戏。
2. 解压完整发行包到可写目录，运行 `WfToolbox-OpenWF.exe`，按原程序要求确认管理员权限。`WfToolbox.exe` 也是同一版本的入口。
3. 库存、虚空遗物、MOD、赋能、装备经验和精通数据每 10 秒自动读取。“立即同步一次”直接读取 OpenWF，无需 AlecaFrame。
4. 世界状态约每分钟刷新，使用客户端提供的实际游戏版本请求本地服务端。未连接时保留库存缓存并显示连接状态。

本机服务端接口：`http://127.0.0.1:80`。OpenWF 客户端接口：`http://127.0.0.1:6155`。

默认安装位置为服务端 `C:\Users\Administrator\Projects\SpaceNinjaServer`、客户端 `E:\Steam\steamapps\content\app_230410\depot_230411\OpenWF`。程序通过以上本地接口读取数据，不依赖目录名称。EXE 旁自动生成本软件专用的 `WfToolboxOpenWF.bridge.pluto`，无需手动安装脚本。

## 数据与市场

- 设置和库存缓存保存在 `config-openwf`，与原版 `config`、Merframe 数据分别保存。
- 保留公开行情、官方市场账号登录、手动挂单和关注功能。官方行情不代表 OpenWF 本地服经济。
- 本地模式停用“根据库存变化自动登记官方市场成交”，避免本地服库存变化影响官方市场订单。
- 游戏数据读取失败时不会退回到官方账号数据。本地服务没有提供的未来仲裁、钢铁侵袭排期，也不会用官方社区预测代替。
- 悬浮条、遗物奖励和裂罅 MOD 浮窗继续使用 WfToolbox 的日志与 OCR 机制。
- 本地读取不会修改服务端存档、游戏配置或物品。临时会话授权不写入配置和日志。不要分发运行后生成的桥接文件或 `config-openwf`。

## 检查本 fork 的更新

程序启动后、运行中每 30 分钟，以及点击“检查更新”时，读取本仓库 GitHub Releases。只识别 `openwf-v` 开头的正式发行版，且必须包含对应的 `WfToolbox-OpenWF-v版本号-win-x64.zip`。普通上游发行版、草稿和预发行版不进入此更新渠道。API 被限流或不可访问时，自动读取本仓库的静态 openwf-release.json；备用源使用相同的发行页与包名校验。

发现新版后版本标记会提示，点击可打开本 fork 的发行页下载。此渠道提供更新通知和手动下载；原程序的签名验证和安装器保持原样，不将未签名的 fork 包传入一键安装流程。

升级时退出程序，将新版完整包解压到应用目录，保留已有 `config-openwf`，不要仅复制单个 EXE。建议先备份原应用目录。GitHub 不可访问时可手动下载完整包更新，游戏本地读取不依赖更新服务。

## 构建与发布

Windows 上安装 .NET 8 SDK 后执行：

```powershell
dotnet test WfToolbox.sln -c Release
dotnet publish src/WfToolbox.App/WfToolbox.App.csproj -c Release -r win-x64 --self-contained true -o openwf_publish
Copy-Item OPENWF-README.md,LICENSE,THIRD_PARTY_NOTICES.md openwf_publish/
Copy-Item openwf_publish/WfToolbox.exe openwf_publish/WfToolbox-OpenWF.exe
./scripts/package.ps1 openwf_publish WfToolbox-OpenWF-v1.1.0.2-win-x64.zip
```

后续发布先递增项目文件中的四段 `Version` 和 `InformationalVersion`。将版本修改推送到本 fork 的 `main`，或推送匹配的 `openwf-v版本号` 标签，会触发 `.github/workflows/openwf-release.yml`，执行测试、构建独立运行包并发布 ZIP 和 SHA-256 校验文件。静态发行索引的自动维护工作流模板位于 docs/openwf-release-workflow.yml，启用时将其内容同步至 .github/workflows/openwf-release.yml。当前工作流发布完成后，静态索引需手动更新为已发布版本；主 API 检查不受影响。也可在 Actions 手动运行。已发布的版本不允许覆盖，需递增版本号。仓库必须启用 Actions。

本次本机测试 334 项通过，覆盖本地会话隔离、响应异常、游戏版本请求、小数余额、声望兼容、官方成交隔离和 fork 发行版筛选。之前 1.0.8 适配已验证本机真实库存、精通和世界状态；新版游戏内 OCR 场景及官方市场交易需另行验收。

按原项目 GPL-3.0 分发。许可证和第三方说明见 `LICENSE`、`THIRD_PARTY_NOTICES.md`。
