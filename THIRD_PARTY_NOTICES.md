# Licenses and third-party notices / 许可与第三方声明

BatteryPet application source uses [MIT](LICENSE). Third-party notices and sample-image terms remain separate.

BatteryPet 程序源码采用 MIT；第三方声明和素材授权单独保留。

Copyright © 2026 sadwind227（清风）

## 致谢 / Acknowledgements

感谢参与实机测试、反馈设备兼容性问题、提供电量对照记录和完善文档的用户与贡献者。感谢以下开源项目的维护者和社区公开协议研究与实现细节。

- [OpenRazer](https://github.com/openrazer/openrazer) · 雷蛇电量与充电查询 / Razer battery and charging reports
- [Solaar](https://github.com/pwr-Solaar/Solaar) · 罗技接收器与 HID++ / Logitech receiver identification and HID++
- [libratbag](https://github.com/libratbag/libratbag) · 游戏鼠标电量协议 / Gaming mouse battery protocols
- [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) · 厂商 HID 接口识别 / Vendor HID interface selection
- [HIDAPI](https://github.com/libusb/hidapi) · Windows HID 报告传输 / Windows HID report handling
- [Voltide](https://github.com/sdparklab/Voltide) · ATK、迈从与 ROG 接收器 / ATK, MCHOSE and ROG receivers
- [FerrisPulse](https://github.com/Ferris-echo/FerrisPulse) · 设备 VID/PID 与公开接口资料参考。未复制、修改或分发其源代码 / Device VID/PID and public interface reference. No FerrisPulse source code was copied, modified, or distributed

以上项目仅作为公开资料、设备识别信息或协议研究参考。BatteryPet 未复制 FerrisPulse 的源代码，BatteryPet 的实现代码由本项目独立编写并采用 MIT 许可证。各参考项目保留各自的版权和许可。感谢 Microsoft 与 .NET 社区提供运行环境。随包组件和示例图片的授权范围见下文。

## Windows executable host

BatteryPet 0.9.1 bundles official Microsoft .NETCore and WindowsDesktop runtime 8.0.27 assets for self-contained Windows x64 deployment. It includes no Python interpreter or Python application scripts. Runtime package-byte hashes are pinned in the release file list.

微软运行库独立保留自身授权；coreclr.dll、部分 WPF 原生库与 D3DCompiler 的许可并非 BatteryPet 的 MIT。完整来源、许可证映射及第三方声明见 [运行库说明](licenses/dotnet/README.md)。程序源码仍采用根目录 MIT；系统 DLL 和字体通过系统 API 使用，不从 Windows 系统目录复制。

## Maintainer-created sample image

`Examples/CustomPet/batterypet-pet.png` was supplied and created by the BatteryPet maintainer. On 2026-11-02, the maintainer stated that the depicted character is in the public domain and confirmed public redistribution rights. The maintainer requested its inclusion in BatteryPet source and Windows packages.

该图由维护者制作并提供；维护者于 2026-11-02 声明角色属于公有领域，确认持有图片公开分发权，并授权随 BatteryPet 源码和程序包分发。此项依据是维护者的来源与权利声明，并非对角色公有领域状态的独立法律核验。

The image is authorized for inclusion and redistribution with BatteryPet. No broader standalone image license or MIT relicensing is asserted. [Provenance and scope](Examples/CustomPet/SOURCE.md).

## HID transport and references

The current `hid_win.py` was reimplemented for BatteryPet from the documented Windows SetupAPI, HID and overlapped I/O interfaces. The previous upstream transport with unconfirmed redistribution permission is excluded from v0.4.2 packages. Interface names and constants are used to call Windows APIs.

当前 HID 通信层依据微软公开接口重新编写；旧版来源授权不明的通信文件已从 v0.4.2 发布清单排除。旧本地归档不能代替本版包。

Bluetooth discovery, Windows properties and standard BLE reads in v0.5.0 are also implemented through system APIs without third-party Bluetooth code or packages. API references and compatibility-property limits are recorded in [Bluetooth notes](docs/BLUETOOTH.zh-CN.md).

- API references: [Finding and Opening a HID Collection](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/finding-and-opening-a-hid-collection), [HID API](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/hid-api).
- [EZ2.4G](https://github.com/Ap0LoG1zE/EZ2.4G) and [INCOTT Driver](https://github.com/oexi/incott-driver-desktop) were research references; their application code is not included.
- [DeepSeek Balance Whale Widget](https://github.com/MeteorNOX/DeepSeek-Balance-Whale-Widget) and [Coopanion](https://github.com/Pal-AI-Lab/Coopanion) informed interaction research; their artwork, audio and application source are not included.

The default whale, tray glyphs and soft click are produced by BatteryPet's renderer and tone generator. Product names and marks belong to their respective owners; no affiliation is implied.

默认鲸鱼、托盘数字和轻触音由本项目代码生成。产品名称与商标属于相应权利人，不表示官方关联。
