# 深空运输公司 · Deep Space Transit

《深空当铺》（Probably Stolen）的星际铁路经营模组。白天打理当铺，拿出一部分信用点开通航线。晚上结算时，看看有多少人搭上了船，沿线的商店和住宅又带来了多少租金。

[第一条航线](#第一条航线) · [72 站路网图](docs/NETWORK.svg) · [经营规则](docs/DESIGN.md) · [构建与测试](docs/VERIFICATION.md) · [English](#english)

**v0.23.0** · 无前置模组。清单匹配 `1.0.*`，已用游戏 **1.0.1.5** 的程序集完成离线验证。其他版本的兼容性有待确认。

> [!IMPORTANT]
> 更新前备份存档，试用建议单独开档。调整线路票价、安装新增设施或开发专属地产后，公司记录可能升级至 v14。v0.22.0 无法读取 v14，回退时请恢复旧备份。

## 安装与启动

- **使用订阅版**时，先退出游戏，把同一模组的本地版移到 `Mods` 之外。两份同时存在时，游戏会优先加载本地版。
- **手动安装**时，从构建好的模组包解压 `DeepSpaceTransit` 文件夹到游戏的 `Mods` 下。文件夹内应有 `manifest.xml` 和 `DeepSpaceTransit.dll`。GitHub 的 **Download ZIP** 提供源码，需先[编译打包](docs/VERIFICATION.md)。

安装后，在主菜单「改装件」中审核并启用，退出游戏后重新启动。进入店铺，点屏幕上方的 **深空运输** 小牌或按 **Home**。小牌可以拖动，按 **Home** 或 **Esc** 可以关窗。

界面跟随游戏语言，支持简体中文、英语、日语、韩语、法语、德语、西班牙语、巴西葡萄牙语、意大利语、俄语和波兰语。切换语言会保留自定义线路名。

## 第一条航线

打开 **经营指南 → 查看首航方案**，预览「新希望 → 天狼星」。建航道及两端简易站花 100 点，配一艘小型接驳船花 80 点。合计 **180 点**，与当铺共用余额，请留足进货款。确认前可以直接返回。

开通后船队自动运营。入睡结算，第二天打开 **经营指南 → 首份日报** 查看票款、维护费和净收入。自己铺线时，记得在「调整配船」里安排飞船。

| 想做什么 | 从哪里进入 |
| --- | --- |
| 看客流方向 | 航线星图 → 点站 → 来往。金色表示到站，粉色表示出发，再点一站可只看两地之间的行程 |
| 修改线路走向 | 船队调度 → 选线路 → 调整停站。共线区间的轨道等级与星图同步 |
| 安排快车和调价 | 船队调度 → 更多设置 → 安排快慢车 · 停站与票价。分别修改普通、急行、特急的船数和票价，急行与特急可选停靠站 |
| 给最挤的一段加车 | 船队调度 → 更多设置 → 区间往返。点两个端点，预览全网送达和入账的变化 |
| 开发沿线地产 | 经营指南 → 沿线地产，或在星图点站 → 地产。点「查看全部地产」进入数据中心 |
| 查账和排查拥堵 | 数据中心 → 收支、客流、航线或船队。日报可切换最近 7 期和 28 期 |

### 去哪些站投资

72 座车站中，22 座有专属建筑、设施和星图地标。在这些站的「地产」中购买空地，再到「扩站与设施」查看对应升级。

| 示例站 | 地标 | 专属地产 | 配套设施与影响 |
| --- | --- | --- | --- |
| 赤岩 · 矿业 | 赤晶矿带 | 精炼厂 | 矿区通勤专线提高 30% 到站通勤需求 |
| 银河港 · 商贸 | 金环行星 | 商贸双塔 | 商圈连廊提高 35% 到站购物需求 |
| 极光 · 观光 | 流光星云 | 星景酒店 | 星云观光港提高 45% 到站旅游需求 |
| 镜湖 · 科研 | 引力双星 | 实验室 | 科学园专线提高 25% 到站通勤需求 |

降价或开通接驳能吸引更多乘客。若航道或车站已满，新增需求可能变成没能登船的人。建议先比较[票价和运力实验](docs/SCENARIOS.md)，再决定是降价、加船还是扩建。

## 代码与素材授权

- **代码**按 [Mozilla Public License 2.0](LICENSE) 开源。可以学习、修改、分发和商用。分发编译版时，需向接收者提供获取相应 MPL 源码的方式，并保留适用的许可声明。
- **图集、路网图和翻译表**适用[单独的素材授权](ASSETS.md)。欢迎本地编译、贡献改进、发布独立补丁和制作攻略。请分享原作链接。未经许可，不得将含这些素材的整包或换皮版重新上传工坊，也不得用这些素材制作收费版本。

## 反馈问题

请提供游戏版本、模组版本、界面语言、复现步骤，以及预期和实际结果。遇到界面遮挡时，请附上分辨率和裁剪后的截图。公开反馈前请隐去账户、个人路径和存档信息。

## English

**Deep Space Transit** adds a passenger network and property management to **Probably Stolen**. Run services across 72 stations and 77 links. Develop mining, trade, tourism and research districts. The interface follows the game's language.

- **Install** a built package under `Mods/DeepSpaceTransit`, enable the mod in the main menu and restart the game. A local copy takes priority over a Workshop subscription. The GitHub archive contains [source code and build instructions](docs/VERIFICATION.md#building-on-windows).
- **Start** by clicking **Transit** in the shop or pressing **Home**. Open **Business guide → First trip plan**. The New Hope–Sirius link and one shuttle cost **180 credits** from the shop's balance. Sleep to settle the day.
- **Set fares** in **Dispatch → More settings → Classes · stops & fares**. Compare demand, passengers served and income before confirming.
- **Back up your save** before trying v0.23.0. The manifest targets `1.0.*`. Offline checks used game assemblies from 1.0.1.5. Version 0.22.0 cannot read v14 company records. Restore a pre-upgrade save to roll back.

### Licensing

The [MPL-2.0](LICENSE) covers the project's source code, including C# files, tests, build scripts, project files and `manifest.xml`. The [asset terms](ASSETS.md) apply separately to sprite atlases, the network illustration and localization tables, including copies embedded in the DLL. You can build locally and contribute changes. Please link to the original item when sharing the mod.

**Source code notice (MPL 2.0, Exhibit A)**

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
