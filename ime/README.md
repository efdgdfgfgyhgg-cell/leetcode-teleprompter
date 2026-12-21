# Windows 练习程序

[返回项目首页](../README.md) · [操作说明](使用说明-v3.txt)

## 从源码构建

在仓库根目录使用 PowerShell 7。准备 .NET 9 SDK、Node.js、uv 和 Windows 自带的 .NET Framework 4.x 编译器。首次运行 `-Setup` 会通过 uv 创建独立的 Python 3.13 环境并安装 ziglang 0.14.1。

```powershell
pwsh -NoProfile -File .\ime\build.ps1 -Setup
.\ime\bin\Practice.exe
```

后续构建可省略 `-Setup`。完整构建完成后，以下命令会生成便携压缩包，并逐项核对文件摘要。

```powershell
pwsh -NoProfile -File .\ime\package.ps1
```

输出位于 `ime/release/CodePractice-qwen-v3-x64.zip`。保留整个解压目录，运行环境需要 .NET 9 Windows 桌面运行时。不要把密钥文件放进发布包。

## 练习入口

| 程序 | 用途 |
| --- | --- |
| Practice.exe | 题库、千问识题、灰字和思路。换行时可根据示例缩进。 |
| PracticePad.exe | 原生 RichEdit 练习窗口。单独启动默认显示两数之和，从主窗口启动可跟随当前答案。需要手动缩进。 |
| QwenKey.exe | 保存、替换或移除当前账户的加密密钥。 |
| ManagePractice.exe | 可选的系统输入法安装、升级和卸载。需要本人确认 Windows 权限提示。 |

未安装新版系统组件时，PracticePad 使用临时 TSF 配置，退出后撤销。F9 可临时切换窗口中的模式，F6 暂停或恢复提示。长答案按可见空间显示，可回到主窗口滚动查看。

记事本支持处于实验阶段。先保存并退出旧记事本，完成系统组件安装后，从主窗口点「记事本」，在专用文件中按 Win + 空格选「代码手敲练习」。普通文件不触发。改变系统输入法前请先保存工作。

## 离线测试

标准构建已检查原生匹配器。下面的 .NET 测试覆盖答案解析、选区边界、发送取消、显示模式和会话切换。默认使用固定样本，不发起云端请求。

```powershell
dotnet build .\ime\tests\Checks.csproj -c Release --configfile .\ime\offline.config -o .\ime\obj\checks
.\ime\obj\checks\Checks.exe
```

桌面集成测试需要前台焦点，会打开测试窗口并写入报告。每次使用新的输出目录，避免覆盖上次记录。运行前结束屏幕共享。测试会临时切换捕获保护以对照像素。

```powershell
$base = (Resolve-Path .\ime).Path
$run = New-Item -ItemType Directory -Path (Join-Path $base ('out/' + [guid]::NewGuid().ToString('N'))) -Force
Push-Location $run.FullName
try {
    & "$base\bin\Practice.exe" --check --manual | Out-Null
    if ($LASTEXITCODE) { throw 'Practice UI checks failed' }
    & "$base\bin\PracticePad.exe" --check --local | Out-Null
    if ($LASTEXITCODE) { throw 'PracticePad checks failed' }
    & "$base\obj\checks\Checks.exe" --pad-session "$base\bin\PracticePad.exe"
    if ($LASTEXITCODE) { throw 'Session checks failed' }
} finally {
    Pop-Location
}
```

运行 `Practice.exe --check --manual --capture-only` 可在本机验证受保护的框选、取消、单次发送和焦点保留。默认使用模拟服务。额外传入 `--cloud-card` 时，只有选区与生成的固定题卡逐字节一致才会调用千问，发送的是生成的题卡，可能计费。

单独运行 `Checks.exe --cloud-card` 会用本机密钥把程序生成的固定练习题卡发给千问，可能计费。请勿向公开仓库提交任何真实凭据或测试输出。

### 跨软件候选框测试

运行下列命令会启动独立的模拟编辑器，分别测试 WinForms 和 WPF。测试时请保持测试窗口在前台。测试只比较候选框所在区域内的像素，不保存截图，也不请求云端服务。

```powershell
dotnet build .\ime\follow-tests\FollowChecks.csproj -c Release --configfile .\ime\offline.config -o .\ime\obj\follow-checks
.\ime\obj\follow-checks\FollowChecks.exe
```

关闭主程序后执行快捷键测试。第一条检查默认设置，第二条使用已有的本机设置。测试期间会短暂注册快捷键，验证截图优先、单键冲突恢复、重新绑定和释放，不模拟按键或触发拍题。

```powershell
.\ime\obj\follow-checks\FollowChecks.exe --keys
.\ime\obj\follow-checks\FollowChecks.exe --keys .\ime\.private\hotkeys.local.json
```

## 代码入口

- `host/Hotkeys.cs` 和 `host/ShortcutSettings.cs` 管理按键注册与本机设置，`host/FollowMode.cs` 管理浮窗和轮询，`CaretReader.cs` 通过系统辅助功能接口取得光标和有限上下文，`AnswerFollow.cs` 匹配参考代码，`FollowWindow.cs` 管理独立受保护候选框。

- [Program.cs](host/Program.cs) 和 [PrivateHints.cs](host/PrivateHints.cs) 负责主窗口、光标对齐与提示层。
- [CaptureFlow.cs](host/CaptureFlow.cs)、[AnswerRegion.cs](host/AnswerRegion.cs) 和 [Answer.cs](host/Answer.cs) 处理截图、选区检查、请求和响应校验。
- [AnswerSession.cs](host/AnswerSession.cs) 与 [live.h](live.h) 通过会话共享内存传递题号或代码、思路、语言和显示设置。密钥与题图不进入输入法。
- [tip.cpp](tip.cpp)、[candidate.h](candidate.h) 和 [pad.cpp](pad.cpp) 实现只读 TSF 会话、透明绘制及原生练习窗口。
- [setup.cpp](setup.cpp) 管理可选的 Windows 系统组件。[QwenKey.cs](QwenKey.cs) 使用当前账户的数据保护接口。
