# AutoQuest 使用、构建与升级

@author liujunjie

**开发入口**：[功能清单与验收手册](AutoQuest-Backlog.md)。功能编号、进度、执行顺序和验收条件统一在该手册维护。下文说明当前已实现的行为。

## 基线与安装

首次合入基于 BetterGI 的 `refactor/20260930` 分支提交 `21e8e3c1`，项目声明版本为 0.69.0。分支提交和正式版标签分别记录。

[AutoQuest 0.1.0](../Extensions/AutoQuest/README.md) 是独立 JS 脚本。只将 `Extensions/AutoQuest` 整个文件夹复制到 BetterGI 的 `User/JsScript` 下。主程序构建不会自动安装脚本。默认预览 30 秒，不发送操作。

## C# 原生实验版

入口为「独立任务设置 → 主线短程追踪与对话」。原生版与 JS 版是两个独立入口，请选择其中一个运行。原生版不需要安装 JS 脚本，也不会读取 JS 设置。

1. 使用简中游戏界面。1920×1080 可预览和执行；2560×1600、1920×1200 归一得到的 16:10 识别帧（1920×1200）目前仅支持预览，勾选执行会被拒绝；空画面、未适配画幅或客户区与识别帧不一致会说明原因并退出。在游戏中手动追踪一项对话任务。脚本和原生版都不能判断该任务是否属于主线。
2. 默认启动 30 秒预览，日志逐帧给出实际画幅（中心与上下留白、可执行或仅预览）、目标、距离、偏移与交互，拒绝时输出原因码、说明和允许的画幅；结束时返回最后一帧摘要。预览不会触发本任务的移动、交互或自动剧情。窗口移动、切屏、尺寸或 DPI 变化时会丢弃旧帧并重新校验画幅，重新校验通过前不继续识别或操作。
3. 执行模式只适用于同层开阔短程场景。填写一个 NPC 全名并勾选本次操作开关，提交参数后开关自动复位。仅在目标文字与交互提示同名时交互，交互后才临时启用 AutoSkip。它可能自动选择选项，请避开重要剧情分支。自动提交物品、领取奖励、派遣和弹窗翻页均关闭。
4. 距离限制为 1 至 80 米，最多刷新两次。无进展、任务不明或超时后需人工接管。返回主界面只代表对话结束，不保证任务已完成。没有自动避障、跨层导航、战斗、解谜和连续多段接续。

原生任务位于 [GameTask/AutoQuest](../BetterGenshinImpact/GameTask/AutoQuest)。QuestLayout 集中校验客户区与识别帧、计算比例/中心/留白和锚点坐标换算，QuestRegions 统一任务栏、F 提示、相邻选项、标记搜索区与距离框的 1080p 参考区域及锚定方式（越界裁剪或放弃），QuestDisplayGuard 检测窗口位置、尺寸与 DPI 变化，QuestPreview 生成预览与拒绝文案，QuestVision 读取模板和 OCR，QuestPolicy 处理连续帧和超时，AutoQuestTask 管理输入、资源与环境变化时的松键重校验。更新官方版本时检查任务页面及 ViewModel、Common/Element 识别表和 GameTask/I18n 文本表。


## 分支与版本升级

1. origin 指向个人 Fork，upstream 指向 babalae/better-genshin-impact。默认分支只同步官方代码。功能在 feature/* 开发，验收后合入 dev。
2. 升级时先核对官方稳定版本、分支和标签。通过 Sync fork 同步默认分支，遇到分叉先核查提交，禁止强推。同步默认分支不会自动更新 dev。
3. 从 dev 建立临时升级分支，合入选定的官方版本。检查 EngineExtend、Dispatcher、LimitedFile、AutoSkipConfig 和模板来源的变化。重点核对坐标、默认配置和取消行为。
4. 执行回归验证，记录官方提交、脚本版本、结果及未验证项。通过后再合入 dev。若失败保留原 dev。
5. JS 版仅打包脚本目录。C# 原生版需构建独立应用，按 AQ-1002 验收。保留 LICENSE 和来源说明。不要提交个人配置、日志或原始游戏截图。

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

截图回放将 `AUTOQUEST_DATA` 指向含 `Screenshots` 的样本目录后执行 `QuestReplayTests`。回放按样本类别分别统计：原生识别帧不缩放，缩放样本按原始宽高比等比适配并居中留边，合成帧只验证几何；输出 `Reports/replay.tsv`（尺寸、期望值、耗时、错误）、`replay-summary.txt`（分类汇总与未验证项）和 `replay-geometry.tsv`。未设置 `AUTOQUEST_DATA` 时明确报告未验证。
