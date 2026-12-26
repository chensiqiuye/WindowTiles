# WindowTiles · 窗口排列助手

<img src="assets/mark.png" width="72" alt="WindowTiles 分窗图标" align="right">

用鼠标在屏幕上画出工作区，把窗口拖进网格，保存后用 **Ctrl + Alt + F8** 恢复布局。支持多显示器、自由吸附、按顺序启动程序，以及只排列已配置的窗口。

WindowTiles is a Windows desktop tiler and sequential app launcher built with C# and WPF. The interface is in Simplified Chinese.

## 从源码运行

在 64 位 Windows 10 或 11 上使用 .NET Framework 4.8。已在 Windows 11 上构建和启动。项目直接使用系统自带的 .NET Framework C# 编译器，无需下载第三方依赖。

1. 下载 [源码 ZIP](https://github.com/chensiqiuye/WindowTiles/archive/refs/heads/main.zip) 并完整解压。
2. 双击 `build.cmd`，或在项目目录的命令提示符中运行以下命令。

```bat
build.cmd
bin\WindowTiles.exe
```

编译得到的 EXE 已包含图标和 XAML，可单独移动。建议先确定放置位置，再启用登录后启动。项目不需要管理员权限。

## 安排一组窗口

1. 打开需要排列的程序，点「刷新」，选择显示器。如果只想使用部分屏幕，点「框选区域」并拖出矩形。
2. 选择自由模式，或 2×2 至 5×5 网格。将候选窗口拖入画布，拖动边角可以跨格缩放。自由模式下按住 Alt 暂停吸附。
3. 可以用「紧密铺满」填满当前区域。右键画布上的窗口可移除，Ctrl + Z 撤销。标题经常变化的窗口可在左栏右键编辑匹配关键词。
4. 「保存布局」只保存方案。「一键排列」保存并移动窗口。助手运行时可按 Ctrl + Alt + F8。也可在快捷方式目标末尾加空格和 `/apply`，直接应用已保存的布局。

## 一键启动

拖入可信的 EXE 或 LNK 文件，通过手柄调整顺序。每项的等待时间指发起启动后到下一项之前的间隔。点击「检测窗口」只检查识别结果。

勾选「启动后自动排列」后，队列等待窗口出现，最长等待时间可设为 0～600 秒。检测齐全后提前排列，0 秒只检测一次。已在布局中设置过的窗口按保存位置排列，其他窗口留在原处并进入候选栏。停止队列不会关闭已启动的程序。

## 本地数据与限制

- 首次启动时布局和队列均为空。设置保存在 `%LOCALAPPDATA%\WindowTiles\` 下的 `layout.xml` 和 `launch.xml`，其中可能含窗口标题和本机路径，请勿提交。
- 开机自动启动默认关闭。启用并保存后，程序在当前用户的启动文件夹中创建 `WindowTiles-Launch.lnk`。卸载前取消勾选并保存，再移除 EXE 和按需清理配置目录。
- MuMu 实例通过设备进程的实例编号或标题匹配。管理窗口不参与平铺，排列实例时会将管理窗口最小化。未附带任何游戏、第三方程序或快捷方式。
- 部分程序限制最小尺寸或宽高比。不同权限级别、全屏模式、相同标题和延迟出现的窗口可能影响匹配和定位。毛玻璃效果取决于 Windows 设置。
- 可运行 `test.cmd` 测试网格、队列默认值和窗口匹配。测试使用模拟窗口信息，不移动实际桌面窗口。

## 源码导航

| 文件 | 功能 |
| --- | --- |
| src/App.cs、src/Main.xaml | 主界面、窗口外观与快捷键 |
| src/Canvas.cs | 框选、拖放、缩放、吸附和布局存储 |
| src/Launcher.cs | 启动队列、延迟设置和窗口检测 |
| src/Windows.cs | 入口、窗口枚举、匹配和 Win32 排列 |
| src/Models.cs | 窗口和配置模型 |

采用 [MIT 许可证](LICENSE)。
