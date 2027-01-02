# 深空运输公司 · Deep Space Transit

《深空当铺》（Probably Stolen）的星际铁路经营模组。白天打理当铺，拿出一部分信用点开通航线。晚上结算时，看看有多少人搭上了船，沿线的商店和住宅又带来了多少租金。

[第一条航线](#第一条航线) · [72 站路网图](docs/NETWORK.svg) · [经营规则](docs/DESIGN.md) · [构建与测试](docs/VERIFICATION.md) · [English](#english)

**v0.28.0** · 无前置模组。清单匹配 `1.0.*`，已用游戏 **1.0.2.2** 的程序集完成离线验证。其他版本的兼容性有待确认。

> [!IMPORTANT]
> 更新前请备份存档。**新公司和免费演练**采用新的站区人口、地价与客流规则。已有公司保留原有市场，照常经营。新公司写入 v16，v0.26.0 及更早版本无法读取，回退请用升级前备份。

## 安装与启动

- **使用订阅版**时，先退出游戏，把同一模组的本地版移到 `Mods` 之外。两份同时存在时，游戏会优先加载本地版。
- **手动安装**时，从构建好的模组包解压 `DeepSpaceTransit` 文件夹到游戏的 `Mods` 下。文件夹内应有 `manifest.xml` 和 `DeepSpaceTransit.dll`。GitHub 的 **Download ZIP** 提供源码，需先[编译打包](docs/VERIFICATION.md)。

安装后，在主菜单「改装件」中审核并启用，退出游戏后重新启动。进入店铺，点屏幕上方的 **深空运输** 小牌或按 **Home**。小牌可以拖动，按 **Home** 或 **Esc** 可以关窗。

界面跟随游戏语言，支持简体中文、英语、日语、韩语、法语、德语、西班牙语、巴西葡萄牙语、意大利语、俄语和波兰语。切换语言会保留自定义线路名。

## 在同一存档重新经营

先备份存档。在店内按 **Home → 指南与教程 → 重置运输公司**，核对航线、船只和地块数量，点击 **确认重置**。已有公司才会显示入口。点「取消」或关窗可保留原公司。

确认后，当前存档的运输资产、在建项目、城市发展和日报都会清空。各站按当前版本的人口和地价重新开始。**当铺余额、日期和本体进度不变**，投资不退还，已入账收益也不扣回。照常保存游戏即可保留重置结果。重置无法撤销，恢复原公司需要重置前的存档。

## 第一条航线

**第一次打开**时直接进入免费演练，已有公司但还没有教程记录的存档也会进入。**金框**提示下一步点哪里，**青框**标出值得看的数字和说明，无需点击。

用 1,000 点练习金铺设「新希望 → 天狼星」，买两艘船，延长到赤岩。让一艘跑急行，另一艘照顾中间站，再建一栋住宅和一座精炼厂，模拟一周查看人口、岗位、出租率和入账。

点 **上一步** 可撤回刚刚的操作，包括购船、购地和模拟结算。演练的资金和资产都留在演练里。跳过、退出或完成后，可从 **指南与教程 → 新手教程 · 免费演练** 重练。

**正式开通**时，打开 **指南与教程 → 查看首航方案**，预览「新希望 → 天狼星」。建航道及两端简易站花 100 点，配一艘小型接驳船花 80 点。合计 **180 点**，与当铺共用余额，请留足进货款。确认前可以直接返回。

开通后船队自动运营。入睡结算，第二天打开 **指南与教程 → 首份日报** 查看票款、维护费和净收入。自己铺线时，记得在「调整配船」里安排飞船。

新公司可以先用一艘小船。新希望开局有 9,000 名居民，天狼星有 22,600 个岗位。想增加客源，可以花 34 点买新希望的空地，再花 48 点建住宅。按周一开局的[首航实验](docs/SCENARIOS.md)，只开船第 31 晚回本，加一栋住宅第 23 晚回本。

**买船前先看三项**。青色是送达人数，珊瑚色是运营支出，薄荷绿是含租入账。大字显示方案生效后的数值，旁边的正负数表示与现在的差额。没有变化的项目淡化显示。送达增加、入账减少时，可以试试换用小船或缩短运营区间。

船队维护按船型、座位、班次和途经航段计算，空座也计费。住宅满租时基础日净租仍为 5 点。高租金地区的额外维护只对超过满租基础租金的部分计收。详见[费用规则](docs/DESIGN.md#航段线路与飞船)和[回本实验](docs/SCENARIOS.md)。

| 想做什么 | 从哪里进入 |
| --- | --- |
| 看客流方向 | 航线星图 → 点站 → 来往。金色表示到站，粉色表示出发，再点一站可只看两地之间的行程 |
| 修改线路走向 | 船队调度 → 选线路 → 调整停站。共线区间的轨道等级与星图同步 |
| 安排快车和调价 | 船队调度 → 更多设置 → 安排快慢车 · 停站与票价。分别修改普通、急行、特急的船数和票价，急行与特急可选停靠站 |
| 给最挤的一段加车 | 船队调度 → 更多设置 → 区间往返。点两个端点，预览全网送达和入账的变化 |
| 升级站台和航道 | 星图点站台 → 扩站与设施。点航段编号可升级单段，船队调度 → 整线升级可一次改善多段 |
| 开发沿线地产 | 在星图点站 → 地产，或在数据中心 → 地产选站。先购地，再选建筑 |
| 查账和排查拥堵 | 数据中心 → 收支、客流、航线或船队。日报可切换最近 7 期和 28 期 |

### 在星图上认路

在 **航线星图 → 路网** 用滚轮缩放，拖动查看各条走廊。新希望旁是亮着城市灯火的行星。从天狼星向西南，暖色矿带沿铸星、铜川、熔谷延伸到灰山，向西分出一条通往新矿的冰晶带。往北可沿中子星、黑洞和戴森环找到望塔、苍穹和极点。

点站台可对照站景和地标名称。切到客流、拥堵、来往、人口、地价，或进入铺线时，背景会变暗，大型天体会隐去。天体仅作地标，建造仍以站点专精和「推荐」标记为准。

### 去哪些站投资

选中自有空地，先看建筑卡片顶部的 **推荐** 标记。**青色**表示适合当地的通用建筑，**金色**表示该站的专精建筑。新希望适合住宅和社区商铺，核心商圈优先考虑办公楼与综合体。向郊区延伸线路，把住宅接到就业地，再看客流决定是否加船。

新公司的近郊小站每宗地 12 点，远郊小站 6 点。试试从天狼星向西炉、铸星、铜川延伸，让普通船沿途停靠。先核对线路能否出航，再看「星系发展」里的住房、岗位与实际到发客流。沿线有岗位时，住宅能让小站更快住进人。只让快车通过，本站就接不到通勤客。

一栋住宅最多增加 3,200 人的住房容量。开工前的报价会对照保留空地的情况，显示首个收租日预计能多住多少人、送达多少乘客、公司多收多少。建成后可查全站近七晚人口变化。想换用途，选自有的已竣工建筑点 **拆除**，支付建造费的 10%（向上取整）并保留土地。**转售**会把地和建筑一起卖掉。

72 座车站中，22 座有专属建筑、设施和星图地标。点「扩站与设施」可查看专精升级、车站升级和站内设施的效果。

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
- **Practice** by clicking **Transit** in the shop or pressing **Home**. The tutorial opens automatically on the first visit for each save, including existing companies. Click the gold frame and read the figures in teal. Use **Previous** to undo one step, even after simulating a week. Practice funds and assets stay separate. Replay from **Guide & tutorial → Tutorial · Free practice**.
- **Start your company** with **Guide & tutorial → First trip plan**. The New Hope–Sirius link and one shuttle cost **180 credits** from the shop's balance. Sleep to settle the day.
- **Explore the network** by dragging and using the scroll wheel. Follow the ore belt southwest or the line of observatories north. Select a station to identify a landmark. Large objects fade out of the map when you plan a line or inspect data.
- **Develop land** near stations. Compare projected occupancy, population and income with leaving the lot vacant. Demolishing a completed building costs 10% of its construction price, rounded up, and keeps the lot. Selling transfers both the lot and the building.
- **Set fares** in **Dispatch → More settings → Classes · stops & fares**. Compare demand, passengers served and income before confirming.
- Check passengers delivered (cyan), operating costs (coral) and total payout (mint) before buying. Signed changes compare the proposal with your current network. Ships pay for scheduled seats on every leg, even when empty.
- **Build along a working commuter line.** New companies and practice runs start with small suburban stops. Land costs 12 credits near the ring and 6 farther out, except at junctions. Homes fill faster where ships actually stop and residents can reach jobs.
- **Restart in the same save** with **Guide & tutorial → Reset company → Confirm reset**. Back up your save first. This clears the current company's assets, city development and reports. The shop balance, day and game progress stay intact. There are no refunds or deductions. Save normally to keep the change.
- **Back up your save** before trying v0.28.0. Existing companies keep their original markets. New companies use v16 records, which v0.26.0 and earlier cannot read. Restore a pre-upgrade save to roll back. The manifest targets `1.0.*`. Offline checks used game assemblies from 1.0.2.2.

### Licensing

The [MPL-2.0](LICENSE) covers the project's source code, including C# files, tests, build scripts, project files and `manifest.xml`. The [asset terms](ASSETS.md) apply separately to sprite atlases, the network illustration and localization tables, including copies embedded in the DLL. You can build locally and contribute changes. Please link to the original item when sharing the mod.

**Source code notice (MPL 2.0, Exhibit A)**

This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
