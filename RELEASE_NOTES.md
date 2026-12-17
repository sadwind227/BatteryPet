# BatteryPet v0.9.0 · 多品牌适配与更新提醒

**Windows x64 预览版**。首次使用或升级推荐下载 **BatteryPet-v0.9.0-Setup.exe**。便携版请选择 **BatteryPet-v0.9.0-windows-x64-preview.zip** 并完整解压。两者均自带 .NET 运行环境。

## 本次更新

- 版权与致谢勘误：FerrisPulse 仅作为公开 VID/PID 和型号资料参考，未复制、修改或分发其源代码。BatteryPet 实现代码仍采用 MIT 许可证。

- 新增雷蛇 Viper Ultimate、ATK、迈从 K7 V2 Ultra+、ROG Omni 和更多罗技 LIGHTSPEED 接收器的实验支持。覆盖 17 组 VID/PID，另收录 17 个 ROG 配对子设备 PID。
- 改进 HID++ 请求匹配与电量功能反查，减少延迟回包及无效读数的影响。
- 设备适配改为五步向导。可直接导入候选、保存对照进度，继续验证或管理已启用的扩展。
- 启动时及每 6 小时检查 GitHub 更新，可在「启动与素材」关闭。自动下载默认关闭，下载完成校验 SHA-256，由用户手动安装。
- 关于页增加项目致谢、MIT 许可证和第三方声明。

## 升级与限制

先从托盘退出旧版，再用同一 Windows 账户运行安装器。安装器备份个人设置、已启用适配和验证记录，旧程序目录保留。便携版请解压到新目录。旧版用户需手动升级一次才能使用更新检查。

已在 G502 X LIGHTSPEED 上读取电量。其他新增设备仍待实机验证，休眠、固件版本和厂商客户端占用可能影响读数。安装包未进行数字签名，请核对 SHA256SUMS.txt。

[设备清单与实测范围](https://github.com/sadwind227/BatteryPet/blob/v0.9.0-dev/docs/HID_ENGINE.zh-CN.md) · [升级说明](https://github.com/sadwind227/BatteryPet/blob/v0.9.0-dev/docs/UPGRADE.zh-CN.md)
