# 深空运输公司 · 工坊首发验收

当前候选版 **v0.21.0**，适配《深空当铺》正式版 1.0.1.5。以下为待验收项目。自动化结果见[验证记录](../docs/VERIFICATION.md)。

## 先试本机安装版

进入游戏前备份要测试的存档。只用指定测试槽，按文件槽号核对。不要为测试新手流程覆盖已有进度。若公司已有航道或飞船，指南会直接显示经营建议。

| 场景 | 操作和预期 |
| --- | --- |
| 已有公司 | 在店铺按 Home，确认线路、船数及预计收入。在「船队调度」选一条可升级线路，点「整线升级」，记下总价、工期和余额。取消应保持原状，重新报价并确认应只扣一次，施工中的航段不再重复计价。 |
| 新公司 | 在独立的空白测试环境进入「经营指南 → 试算首航」。返回应不扣款，余额不足 180 点时显示差额。确认后只扣 180 点，新希望至天狼星一条线、一艘小型接驳船。画面应能读清两项费用和剩余当铺资金。 |
| 入睡与重载 | 记下最终排班的今晚预计入账，入睡后看「数据中心 → 收支」。按日报核对，当铺其他收支另算。新公司可直接点「首份日报」。存档重进后核对公司余额变动、船数、日报期数和施工剩余时间。重载不应再扣款或重复入账。 |
| 停用与恢复 | 备份测试进度，停用模组并重启。读档后 Home 不再打开运输窗口，停用不会撤销已发生的交易。只在测试副本过夜并保存，重新启用并重启，确认旧公司仍可读取、停用日无补发。 |

整线升级页的竣工数字假设今天已经完工。施工当晚以主窗口顶部的预计入账核对日报，次日会重新计算客流。

若发现余额、日报或公司记录异常，先停止覆盖存档。记录游戏与模组版本、游戏日、具体按钮和预期/实际金额。保留升级前的文件和对应版本以便回退。v0.20.0 与本版同用 v13，v0.13.1 及更早版本无法读取 v13。

## 首次隐藏发布

1. 在仓库根目录构建并运行以下命令。它们只做本机检查和准备，不登录 Steam。

   ```powershell
   .\build.ps1
   .\tests\WorkshopChecks.ps1
   .\scripts\Prepare-Workshop.ps1
   ```

2. 检查本机生成的 `workshop/DeepSpaceTransit.local.vdf`。首次创建用 `publishedfileid = 0` 和 `visibility = 2`（隐藏），应用 ID 为 `4348910`。仅将 `dist/DeepSpaceTransit` 作为内容目录，直接包含清单和 DLL。[封面](preview.png)单独作为预览图。[介绍](description.txt)使用 Steam 格式。不要上传整个 dist、源码、ZIP 或本地 VDF。
3. 确认要在自己的 Steam 账号创建隐藏物品时，使用拥有正式版的账号和 [SteamCMD](https://developer.valvesoftware.com/wiki/SteamCMD)。在仓库根目录运行下方命令，按 Steam 提示交互登录。请勿在脚本或命令行写密码和验证码。

   ```powershell
   $account = Read-Host 'Steam account'
   $config = (Resolve-Path -LiteralPath '.\workshop\DeepSpaceTransit.local.vdf').Path
   & .\.tools\steamcmd\steamcmd.exe +login $account +workshop_build_item $config +quit
   ```

4. 首次成功后立即保存 SteamCMD 回填的物品 ID 和 VDF。若网络中断、状态不明，先核对账号下已有物品及日志，避免再次用 0 创建。之后更新使用同一 ID。预检脚本遇到已回填或手改过的文件会停止并保留原件。公开后更新时请从 VDF 移除 `visibility` 和不想覆盖的页面字段。首次发布依 Steam 提示由作者确认协议。
5. 仍保持隐藏，检查标题、封面和介绍的中文换行，在物品页面依次添加[星图](gallery/01-map.jpg)、[客流来路](gallery/02-origins.jpg)、[船队调度](gallery/03-fleet.jpg)、[整线升级](gallery/04-track.jpg)。

## 订阅来源确认

完全退出游戏，把同 ID 本地模组文件夹完整暂存到游戏 `Mods` 目录**之外**。只改文件夹名仍会被扫描。订阅隐藏物品，等下载完成后打开游戏，在模组菜单确认 Steam 图标、物品来源和版本，启用后重启。重复前面的关键步骤，确认本地版没有遮住订阅版。验证更新时沿用原 ID，核对下载后的版本及存档。确认无误后才由作者选择公开。

恢复本地开发时先退出游戏，再将暂存的本地版放回原位置。来源改变可能需要重新审核并启用。使用订阅版验收期间不要执行 `build.ps1 -Deploy`，以免再次装回本地版。

[游戏官方模组手册](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.zh-CN.md#steam-创意工坊)说明加载优先级和启用步骤。[Steamworks 发布说明](https://partner.steamgames.com/doc/features/workshop/implementation?l=english#SteamCmd)说明如何创建和更新物品。

## 素材来源

[本地排版文件](../art/Workshop.html)引用项目内的中央站和巨型客轮母图。用浏览器按原尺寸导出 `main` 区域可得到 900 × 900 的封面。已有宣传图取自 v0.20.0，保留实际游戏面板和版本标注。用 `?gallery` 打开同一文件，依次按 1280 × 720 导出各 `article` 区域。重做时需将同版本原始实机截图 `map20.jpg`、`origins20.jpg`、`fleet20.jpg` 和 `track20.jpg` 放在 `dist`。原图未随仓库发布。
