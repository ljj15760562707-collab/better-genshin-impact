# AutoQuest 开发与升级计划

@author liujunjie

## 基线与安装

首次合入基于 BetterGI 的 `refactor/20260930` 分支提交 `21e8e3c1`，项目声明版本为 0.69.0。分支提交和正式版标签分别记录。

[AutoQuest 0.1.0](../Extensions/AutoQuest/README.md) 是独立 JS 脚本。只将 `Extensions/AutoQuest` 整个文件夹复制到 BetterGI 的 `User/JsScript` 下。主程序构建不会自动安装脚本。默认预览 30 秒，不发送操作。

## C# 原生实验版

入口为「独立任务设置 → 主线短程追踪与对话」。原生版与 JS 版是两个独立入口，请选择其中一个运行。原生版不需要安装 JS 脚本，也不会读取 JS 设置。

1. 使用简中游戏界面，确认识别帧为 1920×1080。在游戏中手动追踪一项对话任务。脚本和原生版都不能判断该任务是否属于主线。
2. 默认启动 30 秒预览，在日志检查 Npc、Meters、Offset 和 Interaction。预览不会触发本任务的移动、交互或自动剧情。
3. 执行模式只适用于同层开阔短程场景。填写一个 NPC 全名并勾选本次操作开关，提交参数后开关自动复位。仅在目标文字与交互提示同名时交互，交互后才临时启用 AutoSkip。它可能自动选择选项，请避开重要剧情分支。自动提交物品、领取奖励、派遣和弹窗翻页均关闭。
4. 距离限制为 1 至 80 米，最多刷新两次。无进展、任务不明或超时后需人工接管。返回主界面只代表对话结束，不保证任务已完成。没有自动避障、跨层导航、战斗、解谜和连续多段接续。

原生任务位于 [GameTask/AutoQuest](../BetterGenshinImpact/GameTask/AutoQuest)。QuestVision 读取模板和 OCR，QuestPolicy 处理连续帧和超时，AutoQuestTask 管理输入与资源。更新官方版本时检查任务页面及 ViewModel、Common/Element 识别表和 GameTask/I18n 文本表。

## 里程碑与验收

| 阶段 | 工作 | 验收条件 |
| --- | --- | --- |
| 0.1 基线 | 保留脚本、四张模板、配置和测试，核对上游接口 | 模拟测试通过，预览无输入，异常时松键 |
| 0.2 识别验证 | 使用遮盖 UID 的简中 1080p 截图，覆盖远处目标、近处交互、对话及负例 | 逐帧核对名称、距离、横向偏移。错误 NPC、遮挡或多个目标时不得误操作 |
| 0.3 分层 | 封装截图、OCR、按键和剧情调度接口，提取可重放的状态判断逻辑 | 缺少接口时停止或仅预览，异常路径释放资源，原有测试通过 |
| 0.4 导航 | 先验证同层短程定位和进度判断，再评估预设路线 | 无进展、目标变化或界面未知时停止，记录原因并允许人工接管 |
| C# 原生集成 | 复用独立任务注册表、MVVM 启停命令和调度器触发器租约 | 通过构建、注册表和离线帧回放检查。真实场景另行验证 |

## 分支与版本升级

1. origin 指向个人 Fork，upstream 指向 babalae/better-genshin-impact。默认分支只同步官方代码。功能在 feature/* 开发，验收后合入 dev。
2. 升级时先核对官方稳定版本、分支和标签。通过 Sync fork 同步默认分支，遇到分叉先核查提交，禁止强推。同步默认分支不会自动更新 dev。
3. 从 dev 建立临时升级分支，合入选定的官方版本。检查 EngineExtend、Dispatcher、LimitedFile、AutoSkipConfig 和模板来源的变化。重点核对坐标、默认配置和取消行为。
4. 执行回归验证，记录官方提交、脚本版本、结果及未验证项。通过后再合入 dev。若失败保留原 dev。
5. 仅打包脚本目录，保留 LICENSE 和来源说明。不要提交个人配置、日志或原始游戏截图。

## 验证方式

在仓库根目录执行 [模拟测试](../Extensions/AutoQuest.test.cjs)，基线环境为 Node.js 24。

```powershell
node --check Extensions/AutoQuest/main.js
node --test Extensions/AutoQuest.test.cjs
```

模拟测试不覆盖 ClearScript 宿主绑定、真实 OCR 和游戏画面延迟。主程序构建需要 Windows 和 .NET 10 SDK，按仓库 AGENTS.md 执行，不启动主程序。

```powershell
dotnet msbuild BetterGenshinImpact.sln -restore -p:Configuration=Debug -nologo -tl:off -clp:ErrorsOnly
dotnet test Test/BetterGenshinImpact.UnitTest/BetterGenshinImpact.UnitTest.csproj --no-build --filter "FullyQualifiedName~AutoQuestTests"
```
