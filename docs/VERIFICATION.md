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

要复核[开局投资和六站线模拟](SCENARIOS.md)，可运行以下三个命令。

```powershell
dotnet run --project .\tests\Core -c Release -- --economy
dotnet run --project .\tests\Core -c Release -- --growth
dotnet run --project .\tests\Core -c Release -- --six-stops
```

第一项输出六组开局的 30 晚与 90 晚收支。对照原市场时在 v0.26.0 运行同一命令。第二项用原市场和新站区比较六站线的入账、回本日、停班与住宅入住，每晚核对重载和重复结算。`payback=0` 或 `back=0` 表示观察期内未回本。第三项遍历 446 条六站线，分别计算 1、2、4 艘标准通勤船的连续运营数量和入账峰值。

## v0.27.0 的离线验证

| 检查 | 结果及范围 |
| --- | --- |
| 构建与扫描 | 游戏 1.0.2.2 的程序集，零编译警告和错误。模组扫描 1,314 个方法，零标记，无能力声明。清单匹配 `1.0.*` |
| [完整检查](../tests/Program.cs) | 642 项通过。含模拟读写、重复入睡、余额恢复、线路投资、排班、运力和城市发展 |
| [独立逻辑](../tests/Core/Program.cs) | 61 项通过。含连续 365 日预测、结算、重载和同日重复通知 |
| [语言表](../tests/LocaleChecks.cs) | 11 种语言，1,089 个文本键。核对教程、推荐标记、站名、占位符、自定义名称、经营结果和存档一致性 |
| [站区发展](../tests/GrowthChecks.cs) | 核对 72 站的市场分布、首次过夜前的地价与住房、稀疏通勤、越站、未通车、拆住宅和民间建设门槛 |
| [星图布局](../tests/RadialChecks.cs) | 检查 29 处地标覆盖 17 类景物，五座科研站各有不同天体。核对地图边界、成熟站景与站名、航段编号按钮和 77 段航道的选中光带 |
| [图集](../tests/ArtChecks.cs) | 检查底图和天体的嵌入资源、像素尺寸、RGBA 格式及地图宽高比 |
| [免费演练](../tests/TutorialChecks.cs) | 只剩 1 点当铺余额也能起步。检查全部 40 次回退的资金和公司记录、购船重做、重复点击、整周重算，以及新旧公司首次进入和跳过后保存重载 |
| [选址与报价](../tests/EstateChecks.cs) | 覆盖 72 站推荐、同类竞争、旧租约过渡和住房上限。将 1 至 3 晚的预测与空地和开发两组逐晚重载后的结果比较 |
| [拆除重建](../tests/CityChecks.cs) | 覆盖余额不足、地块易主、重复确认、迁出人数、保留地权、重建与同日重复入睡 |
| [车站升级](../tests/StationProjectChecks.cs) | 覆盖专精设施、车站扩建、满槽和拆除方案，检查建设推荐与实际报价一致 |
| [车站专精](../tests/SpecialtyChecks.cs) | 22 个专精站和四类专属项目。覆盖跨区限制、设施槽位、维护费、租金和重载 |
| [票价](../tests/FareChecks.cs) | 同段不同线路、不同种别、区间继承、旧档分段费率、撤回、重复结算和历史明细 |
| [维护与存档](../tests/HistoryChecks.cs) | 检查船型、班次、区间长度与维护上限，旧版负收益限制，历史费用和停班缺口，新旧记录重载与重复结算 |
| [长期经营](../tests/ScenarioChecks.cs) | 7 组策略各 1,000 晚，逐日比较预估和结算。随机操作种子为 903、904、905，每组 240 步 |

完整检查包含实验和基准测试，耗时因设备而异。可按输出前缀 `PASS`、`Game scan`、`New Hope`、`Tutorial week`、`BENCH`、`Strategy` 和 `Fares` 查找对应结果。

### 修改翻译

[语言表](../mods/DeepSpaceTransit/Languages)用 UTF-8 编码，列之间用制表符。每行第一列是简体中文原文键，后十列依次为英语、日语、韩语、法语、德语、西班牙语、巴西葡萄牙语、意大利语、俄语、波兰语。顺序见 [Words.Codes](../mods/DeepSpaceTransit/Words.cs)。保留格式占位符，修改后运行完整检查。未匹配到游戏语言时回退到英语。

### 存档和实机检查

用 v0.26.0 建立中央至铜川六站线的三份独立样本，分别使用普通地产、增加站前接驳巴士和精炼厂、增购 100 艘巨型星际客轮，结算 21 晚，得到 v13、v14、v15。两版各从样本副本继续 15 晚，逐日验证预估、重载与同日重复入睡。第 36 晚三组新旧版公司记录逐字相同，原样本 SHA-256 均未改变。v0.26.0 能读回这三组并继续经营 7 晚。

在 v0.27.0 新开公司的两个时间点取样，一份尚未结算，一份已结算 36 晚。两份均写为 v16，v0.26.0 均拒绝读取。v0.27.0 仍可读取旧公司的 v1 至 v15。未结算的 C0 也按版本选择站区规则。详见[存档规则](DESIGN.md#结算与回退)。

离线检查不能验证游戏字库、鼠标事件、实际画面或所有 `1.0.*` 版本。建议在独立存档确认以下操作。

1. 在没有教程记录的独立存档点小牌或按 Home，确认首次自动进入免费演练。已有公司也应触发。主动跳过或退出后，保存重载应直接进入公司，仍可在「指南与教程」重练。
2. 确认金框可点，青框只显示送达、入账、升级效果和报价等信息。购船后按「上一步」，应回到两艘船待付款的报价，练习金恢复到 900 点。中途关窗重开仍在同一步。
3. 延长到赤岩，安排一艘急行通过天狼星，查看整线、单段和车站升级。建住宅和精炼厂后模拟一周，按「上一步」再模拟。两次都应为新希望人口 10,770、赤岩岗位 15,705、累计入账 146 点。返回公司核对当铺余额、日期和资产。
4. 正式确认首航后核对扣款 180 点。查看「更多设置 → 运营分析」的三栏底板、热力图与分页。点站台进入「扩站与设施」，检查赤岩的专精升级，以及站前接驳巴士的出发需求 +15%。
5. 从星图和数据中心分别查看自有空地，核对新希望住宅顶部的青色「推荐」和赤岩精炼厂顶部的金色「推荐」。点住宅核对预计容量、人口与租金，取消报价并切换地块。施工后过夜重载，先取消拆除，再确认一次，核对费用、保留土地和重建入口。
6. 在「调整配船」多加一艘，再撤回。核对送达、运营支出、预计入账的颜色及正负号，恢复原配置后不应留有差额。预览区间折返、停运和复航，对照当晚日报中的船费。查看建造报价时分清住房容量、实际新增人口、本栋净租和全公司入账差额。
7. 打开路网，从新希望缩到全图，再放大熔谷和新矿的交界。拖动后矿带应始终对齐站点，天体上可以拖动、滚轮缩放。依次点击镜湖、望塔、苍穹、极点和灯塔核对站景。切换五个数据图层与铺线预览，确认大型天体隐藏、底图变暗，站台和航段仍可点选。
8. 用尚无运输公司的独立存档检查新版开局。新希望应有 9,000 名居民、西炉 900 名。按[六站线实验](SCENARIOS.md)配置线路和住宅，观察西炉七晚的人口变化、租金与送达。对照已有公司时，原城市、地价和历史账单应保持原样。
9. 若切换模组来源，按游戏提示重新审核、启用并重启。退回旧版时恢复升级前备份。

## Building on Windows

Install the .NET 10 SDK and use a local copy of Probably Stolen. From the repository root, run `.\build.ps1 -GameDir 'C:\Games\Probably Stolen'` in PowerShell with your actual game directory. The first restore may need NuGet access. The script runs the scanner and isolated checks, then writes a ZIP to `dist`. Add `-Deploy` only when the game is closed and you want to install the local build. To run the standalone simulation without game files, use `dotnet run --project tests/Core -c Release`.
