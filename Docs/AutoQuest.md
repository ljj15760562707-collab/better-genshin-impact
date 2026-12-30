# AutoQuest 开发与升级计划

@author liujunjie

## 基线与安装

首次合入基于 BetterGI 的 `refactor/20260930` 分支提交 `21e8e3c1`，项目声明版本为 0.69.0。分支提交和正式版标签分别记录。

[AutoQuest 0.1.0](../Extensions/AutoQuest/README.md) 是独立 JS 脚本。只将 `Extensions/AutoQuest` 整个文件夹复制到 BetterGI 的 `User/JsScript` 下。主程序构建不会自动安装脚本。默认预览 30 秒，不发送操作。

## 里程碑与验收

| 阶段 | 工作 | 验收条件 |
| --- | --- | --- |
| 0.1 基线 | 保留脚本、四张模板、配置和测试，核对上游接口 | 模拟测试通过，预览无输入，异常时松键 |
| 0.2 识别验证 | 使用遮盖 UID 的简中 1080p 截图，覆盖远处目标、近处交互、对话及负例 | 逐帧核对名称、距离、横向偏移。错误 NPC、遮挡或多个目标时不得误操作 |
| 0.3 分层 | 封装截图、OCR、按键和剧情调度接口，提取可重放的状态判断逻辑 | 缺少接口时停止或仅预览，异常路径释放资源，原有测试通过 |
| 0.4 导航 | 先验证同层短程定位和进度判断，再评估预设路线 | 无进展、目标变化或界面未知时停止，记录原因并允许人工接管 |
| C# 接入评估 | 明确 JS 接口无法满足的需求后再评估独立类库及 WPF 入口 | 依赖单向，采用 MVVM，记录上游文件改动，通过解决方案构建和回归测试 |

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
```
