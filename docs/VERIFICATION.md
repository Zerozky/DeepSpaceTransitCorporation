# 构建与验证

[返回首页](../README.md) · [经营规则](DESIGN.md) · [票价实验](SCENARIOS.md) · [English](#building-on-windows)

## 在 Windows 上构建

需要 PowerShell、.NET 10 SDK 和本机的《深空当铺》游戏文件。首次还原 .NET 引用包可能需要访问 NuGet。仓库不分发游戏程序集。请在仓库根目录运行以下命令，把示例路径换成游戏安装目录。

```powershell
.\build.ps1 -GameDir 'C:\Games\Probably Stolen'
```

该目录下应能找到 `Probably Stolen_Data\Managed\Assembly-CSharp.dll`。构建脚本依次使用显式传入的 `-GameDir`、环境变量 `PROBABLY_STOLEN_DIR`、仓库根目录的 `GameDir.local.txt`。文本文件只需一行 UTF-8 路径，不加引号。直接使用 MSBuild 时可传 `-p:GameDir=...`。

脚本编译模组和测试程序，调用游戏扫描器，运行隔离测试，成功后生成 `dist/DeepSpaceTransit-<版本号>.zip`。压缩包应只包含以下两个文件，图集和语言表已嵌入 DLL。

```text
DeepSpaceTransit/
├── manifest.xml
└── DeepSpaceTransit.dll
```

默认构建不改游戏目录。要安装到本机，先退出游戏并备份存档，确认目标目录没有要保留的自定义文件，再执行下列命令。

```powershell
.\build.ps1 -GameDir 'C:\Games\Probably Stolen' -Deploy
```

[部署脚本](../scripts/Deploy.ps1)在写入前检查游戏进程、目录结构和模组 ID，并核对文件哈希。如果发现异常文件或上次部署的恢复目录，请先检查并保留现场。同 ID 的本地安装优先于工坊订阅。

## 独立检查

以下两项可以在未安装游戏的情况下分别运行。第一项用内存中的公司账户测试结算，第二项在临时目录模拟安装、中断、异常文件和回退。

```powershell
dotnet run --project .\tests\Core -c Release
.\tests\DeployChecks.ps1
```

## v0.23.0 的离线验证

| 检查 | 结果及范围 |
| --- | --- |
| 构建与扫描 | 游戏 1.0.1.5 的程序集，零编译警告和错误。扫描 1,200 个方法，零标记，无能力声明。清单匹配 `1.0.*` |
| [完整检查](../tests/Program.cs) | 588 项通过。含模拟读写、重复入睡、余额恢复、线路投资、排班、运力和城市发展 |
| [独立逻辑](../tests/Core/Program.cs) | 55 项通过。含连续 365 日预测、结算、重载和同日重复通知 |
| [语言表](../tests/LocaleChecks.cs) | 11 种语言，965 个文本键。核对站名、占位符、自定义名称、经营结果和存档一致性 |
| [车站专精](../tests/SpecialtyChecks.cs) | 22 个专精站和四类专属项目。覆盖跨区限制、设施槽位、维护费、租金和重载 |
| [票价](../tests/FareChecks.cs) | 同段不同线路、不同种别、区间继承、旧档分段费率、撤回、重复结算和历史明细 |
| [长期经营](../tests/ScenarioChecks.cs) | 7 组策略各 1,000 晚，逐日比较预估和结算。随机操作种子为 903、904、905，每组 240 步 |

完整检查包含实验和基准测试，耗时因设备而异。可按输出前缀 `PASS`、`Game scan`、`BENCH`、`Strategy` 和 `Fares` 查找对应结果。

### 修改翻译

[语言表](../mods/DeepSpaceTransit/Languages)用 UTF-8 编码，列之间用制表符。每行第一列是简体中文原文键，后十列依次为英语、日语、韩语、法语、德语、西班牙语、巴西葡萄牙语、意大利语、俄语、波兰语。顺序见 [Words.Codes](../mods/DeepSpaceTransit/Words.cs)。保留格式占位符，修改后运行完整检查。未匹配到游戏语言时回退到英语。

### 存档和实机检查

新版可读 v1 至 v14。未使用扩展字段的四组样本逐日结算并重载 28 晚，结果与 v0.22.0 相同。含调价、新设施、专属地产或混合票价历史的四类 v14 样本均无法由旧版读取。详见[存档规则](DESIGN.md#结算与回退)。

离线检查不能验证游戏字库、鼠标事件、实际画面或所有 `1.0.*` 版本。建议在独立存档确认以下操作。

1. 进入店铺，点小牌打开，拖动后用 Home 关闭、重开。切换语言，查看按钮和数值是否被截断。
2. 开通首航，核对余额。添加中间站后，分别调整急行停站、船数和票价，取消一次再确认，观察需求和入账。
3. 在星图查看赤岩、银河港、极光或镜湖，检查地标、专属地产和设施。过夜、重载后核对工期、日报和余额。
4. 需要退回旧版时恢复升级前备份。不要在旧版中覆盖含 v14 记录的存档。

## Building on Windows

Install the .NET 10 SDK and use a local copy of Probably Stolen. From the repository root, run `.\build.ps1 -GameDir 'C:\Games\Probably Stolen'` in PowerShell with your actual game directory. The first restore may need NuGet access. The script runs the scanner and isolated checks, then writes a ZIP to `dist`. Add `-Deploy` only when the game is closed and you want to install the local build. To run the standalone simulation without game files, use `dotnet run --project tests/Core -c Release`.
