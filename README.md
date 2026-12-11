# Windows 自动关机

![应用图标](app-icon.png)

轻量 Windows 倒计时工具，支持全屏展示、自定义结束命令，以及 Alt+G 切换小窗继续计时。

## 下载

前往 [Releases](https://github.com/rossiiloveyou-crypto/AutoShutdown/releases/latest) 下载 AutoShutdown.exe，或下载 ZIP 解压后运行。适用于 Windows 10 / 11，需要 .NET Framework 4.8。程序免安装，图标已内嵌，不需要额外资源文件。

**v1.0.1：**倒计时页面优先突出提示文字，倒计时调整为较小的辅助显示。

![配置界面](configuration.png)

## 使用

双击 **AutoShutdown.exe** 即可启动。使用 Windows 自带的 .NET Framework 4.x，不需要安装 Python、Node.js 或 .NET SDK。

1. 设置倒计时的小时、分钟、秒（必须大于零，最长 999 小时 59 分 59 秒）。
2. 设置结束后执行的命令，默认是 shutdown -s -t 0。
3. 修改全屏提示，默认：请不要关闭电脑电源，倒计时结束后自动关机。
4. 点击「开始倒计时」，当前窗口所在的显示器进入无边框置顶全屏。
5. 按 **Alt+G** 转为小窗，倒计时继续，到时照常执行命令。再次按 Alt+G 或点击「恢复全屏」回到全屏。
6. 要停止任务，在小窗点击「取消任务」，返回配置且不会执行命令。

默认命令：

	shutdown -s -t 0

倒计时期间阻止系统自动睡眠和屏幕自动熄灭；退出后恢复正常电源策略。不会暂停、结束后台进程，也不会模拟键盘或鼠标。游戏失去前台焦点后是否暂停、降帧或断线取决于游戏自己的后台设置；请自行启用后台运行。手动睡眠、合盖和系统强制电源操作无法由此保证阻止。

全屏窗口置顶，阻止普通关闭和 Alt+F4；Alt+G 是全局快捷键，被其他软件占用时会拒绝开始并提示。支持系统的 Alt+Tab、Windows 键、Ctrl+Alt+Del 和任务管理器；本工具不是锁屏或安全隔离工具。多显示器仅覆盖启动时配置窗口所在的屏幕。程序退出或崩溃后倒计时不会继续，重新启动也不会自动执行上次任务。

配置保存在当前用户的 %LOCALAPPDATA%\AutoShutdown\settings.xml，开始计时会记住配置。倒计时结束后命令只启动一次，通过 cmd.exe 的批处理执行，支持多行命令，工作目录是程序所在目录。使用当前用户权限，不自动提权。命令文件使用系统 OEM 编码；该编码不能表示的字符不适合直接写进命令，可调用 UTF-8 PowerShell 脚本。普通命令执行结束会显示退出码。默认关机命令不加 -f，未保存文档或应用可能阻止 Windows 关机；关机前请保存工作。

安全试用：先设置 5 秒，将命令改为 **echo countdown complete**，确认结束后返回配置；也可设长一点后按 Alt+G 检查小窗继续计时，再点击「取消任务」检查取消。默认命令会真实关机。

## 重新构建

在此目录运行：

	powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

## 自检

	AutoShutdown.exe --self-test

自检只检查计时文本和全局快捷键注册，在程序旁写入 self-test.log，不会执行关机或其他配置命令。退出码 0 表示通过。
