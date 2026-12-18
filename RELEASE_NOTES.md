# BatteryPet v0.9.1 · 核心更新与后台占用优化

**Windows x64 预览版**。首次使用或升级推荐下载 **BatteryPet-v0.9.1-Setup.exe**。便携版请选择 **BatteryPet-v0.9.1-windows-x64-preview.zip** 并完整解压。两者均自带 .NET 运行环境。

## 本次更新

- 更新检查：新增已验证安装包快照缓存，后台定时检查跳过 ~68 MB 重复 SHA-256 哈希；关闭自动下载不再误触发检查；设置页同步更新开关状态并修复禁用态绘制。
- 桌宠与后台占用：移除高回报率鼠标悬停时的即时重绘并节流拖动重绘至 16ms；关闭动画且无交互时停止 50ms 定时器；静态电量气泡按需绘制；`AlphaWindow` 复用绘图表面；滑块防抖写盘。
- 托盘与刷新：结果合并改为 O(N+M) 字典；隐藏面板跳过控件重排；托盘图标缓存复用，右键菜单仅创建一次（不打断已打开的菜单）；修复退出时 `CancellationTokenSource` 释放竞态并缓存 GDI 字体句柄。
- 采集稳定性：蓝牙子进程超时后补齐 2 秒有界退出与管道排空；区分 HID 与适配组件超时提示；`NativeHid` 复用异步事件与重叠缓冲并忽略 `&col` 大小写；`RogOmni` 传入去重后的 HID 接口列表。

## 升级与限制

先从托盘退出旧版，再用同一 Windows 账户运行安装器。安装器备份个人设置、已启用适配和验证记录，旧程序目录保留。便携版请解压到新目录。旧版用户需手动升级一次才能使用更新检查。

已在 G502 X LIGHTSPEED 上读取电量。其他新增设备仍待实机验证，休眠、固件版本和厂商客户端占用可能影响读数。安装包未进行数字签名，请核对 SHA256SUMS.txt。

[设备清单与实测范围](https://github.com/sadwind227/BatteryPet/blob/v0.9.0-dev/docs/HID_ENGINE.zh-CN.md) · [升级说明](https://github.com/sadwind227/BatteryPet/blob/v0.9.0-dev/docs/UPGRADE.zh-CN.md)
