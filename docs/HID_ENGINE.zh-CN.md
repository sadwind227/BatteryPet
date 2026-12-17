# BatteryPet 内置 HID 适配

本页描述开发源码。2026-12-17 本机通过新入口读取 G502 X LIGHTSPEED，返回 94% 和充电标志。尚未与厂商软件同步核对。其他新增接口未在本机实测。17 个 VID/PID 组合包含原 C547、同一款鼠标的两种接入方式、多个接收器版本。ROG 的 17 个子 PID 来自配对表，不能当作独立 USB PID 统计。

## 调用和扩展

主程序 → ProviderRunner → 限时子进程 --hid-scan → BatteryEngine.Scan → 一次枚举 → [型号表](../BatteryEngine/Devices/catalog.json) → [协议分派](../BatteryEngine/Core/BatteryEngine.cs) → Reading。现有 RefreshPump 串行调度，DeviceState 保存最近一次成功读数。Windows BLE 分支并行执行，优先直读 180F / 2A19，未确认在线的系统值继续标灰。现有用户扩展仍只允许被动 Input 或 GetFeature。

同协议新增型号时，复制一条 JSON 记录，填入 VID、PID、接口限制和显示名，重新构建。VID、PID、page、child 为十六进制字符串，长度与 usage 为十进制。目录嵌入程序集，启动扫描时拒绝重复 VID/PID 和未知协议。新增协议应在 Protocols 中实现查询、校验、解析，并注册及添加离线用例。只有内置代码可以发送固定查询，JSON 不能指定任意报文。不要通过遍历未知设备发送命令猜协议。

## 字段依据

以下偏移从零开始，包含 Windows 报告 ID。表中接口长度单位为字节。

|协议与型号|接口条件|计算和状态|
|---|---|---|
|Logitech LIGHTSPEED|046D，C539/C53A/C53D/C53F/C541/C545/C547/C54D，FF00，输入至少 20，输出 20|槽 1、2 请求 1004，反查功能后取函数 1 的载荷第 0 字节。状态字节 2 的 1/2/4 表示充电，3 为充满。百分比为零且有粗略等级时放弃，错误 5/6 也放弃。仅支持 1000 或电压的设备暂不返回。|
|Viper Ultimate|1532，007A 有线、007B 接收器，Feature 91|事务 FF，类 07，80 取电量、84 取充电。核对成功码、事务、命令、长度、异或校验。第 10 字节按 round(raw × 100 / 255) 计算，低于 100 仍按同一比例。充电查询失败时保留未知。|
|ATK A9 Air、F1 Extreme、X1 Ultimate|373B，1278/1031/101B/11A7/103D，FF02，输入输出 17|Output 08 04，字节 1–16 求和低八位为 4D。6 为百分比，7 为充电，8–9 为电压。保守拒绝无电压及校验失败的帧。|
|迈从 K7 V2 Ultra+|3837:1014，MI_02，FF01/1，输入输出 64|4D 查询 0900，校验第 24 字节和子设备 3837:4026。18 为 2 表示连接、0 表示离线，19 充电，20 百分比。|
|ROG Omni|0B05:1ACE，MI_02，FF02/FF00/FF01 对应集合 01/02/03，输入输出 64|01 A0 00 查配对，按实例及通道关联。键盘 02 12 01 取 6/9，鼠标 03 12 07 取 5/10，分别为百分比及充电。电量、电压和充电全零时拒绝。|

不响应无法区分睡眠、断开和软件占用。无有效样本时不覆盖旧值、不触发低电提醒。新协议按接口路径哈希区分实例，Omni 再加通道和子 PID。换 USB 口后路径可能改变。罗技沿用原标识，发现重复标识时改用接口路径，接收器数量变化可能使旧设置需要重新选择。HID 分支共享 25 秒超时，多台设备同时无应答仍可能导致整次 HID 结果超时。

## 来源与取舍

- [OpenRazer 鼠标驱动](https://github.com/openrazer/openrazer/blob/d2ef6275b0a4b8accc30df10993dd0c2ed7f26dd/driver/razermouse_driver.c) 和 [换算](https://github.com/openrazer/openrazer/blob/d2ef6275b0a4b8accc30df10993dd0c2ed7f26dd/daemon/openrazer_daemon/dbus_services/dbus_methods/mamba.py) 用于核对雷蛇事务和比例。与 [FerrisPulse 雷蛇实现](https://github.com/Ferris-echo/FerrisPulse/blob/457be39fddfc0f5061bd52c46db587572b35e5e5/src/Hardware/RazerDeviceHelper.cs) 对照，暂不纳入 Naga Pro 的冲突编号。
- [Solaar 接收器清单](https://github.com/pwr-Solaar/Solaar/blob/e7304c4c451cc9bb4f206a914844525e67856a28/lib/logitech_receiver/base_usb.py) 和 [统一电量解码](https://github.com/pwr-Solaar/Solaar/blob/e7304c4c451cc9bb4f206a914844525e67856a28/lib/logitech_receiver/hidpp20.py) 支持型号筛选和等级判别。[libratbag](https://github.com/libratbag/libratbag/blob/f77322f9c8fa3d6ef27685628a5bed8080954ac9/src/hidpp20.c) 的 1000、1001 与 1004 语义不同，未共用偏移。
- Voltide 的 [ATK](https://github.com/sdparklab/Voltide/blob/e62007de0a635842724725d77ba3cda6fe01c1cf/src/Providers/ATKA9AiraddProvider.cs)、[迈从](https://github.com/sdparklab/Voltide/blob/e62007de0a635842724725d77ba3cda6fe01c1cf/src/Providers/MchoseK7MouseProvider.cs)、[Omni](https://github.com/sdparklab/Voltide/blob/e62007de0a635842724725d77ba3cda6fe01c1cf/src/Providers/AsusRogProvider.cs) 提供公开资料中的接口和字段线索。[FerrisPulse](https://github.com/Ferris-echo/FerrisPulse) 在本项目中仅用于核对公开的设备 VID/PID 和型号信息，未复制、修改或分发其源代码，也未将其 GPL 代码作为 BatteryPet 的实现来源。[OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB/-/blob/2ed333ce29dc0b0b99ee94efbf544925e4e49a12/Controllers/AsusAuraUSBController/AsusAuraMouseController/AsusAuraMouseControllerDetect.cpp) 用于对照厂商集合选择，灯效支持不能证明支持电量。[hidapi](https://github.com/libusb/hidapi/blob/2df47a9c5eb9e8d2ebd39aa2db9a64591eb2fff3/windows/hid.c) 用于核对 Windows 报告长度和传输方式。运行时仍使用项目自己的 Windows HID 封装。

## 验收

运行 dotnet build 后执行 dotnet bin/Debug/net8.0-windows/BatteryPet.dll --ui-check，检查同目录 ui-check/结果.txt。离线用例见 [EngineChecks](../BatteryEngine/EngineChecks.cs)。ATK 使用公开示例帧，其余新增设备使用合成应答。实机通过 --hid-scan 检查两个不同电量点、插拔充电线、休眠唤醒、双接收器单查、与厂商软件并行使用。记录固件与接口长度，避免公开序列号和完整路径。
