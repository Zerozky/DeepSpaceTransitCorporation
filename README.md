# 深空运输公司 v0.1.0

《深空当铺》本地试验版。唯一的试验线连接新希望居住站和天狼星工业站。这个版本验证共享信用点、每日结算与存档，票款固定。星图、真实客流和地产留给后续版本。

## 开始试运营

1. 在游戏主菜单进入「改装件」，激活「深空运输公司」，完全退出后重新启动。已经部署到本机的版本无需再解压。
2. 建议使用独立测试档。进入店铺后按 **Home**，查看当铺余额与公司状态。模组默认不开通，不产生收支。
3. 点击「开通试验线」再确认，立即从当前存档扣 100 信用点。当日入睡时按票款 16、成本 6，净额入账 10。连续运营 10 天收回建设成本。窗口内累计运营净额不含建设费。
4. 同一天最多结算一次。暂停后不收费也不发钱，重新开通已购线路免费，不补发停运期收益。存档以游戏正常过夜保存为准，修改后未保存就退出会回到上一次存档。
5. 移除前在改装件菜单停用并退出。已发生的资金变动不会返还，原版会保留模组的按槽记录。

## 编译、验证和部署

在仓库根目录执行 PowerShell 命令。

```powershell
.\build.ps1
.\build.ps1 -Deploy
```

第一条构建、扫描、运行隔离测试并生成 `dist/DeepSpaceTransit-0.1.0.zip`。第二条在测试通过且游戏关闭后，再复制成品并核对哈希。可用 `-GameDir '路径'` 指定含有 Probably Stolen.exe 的目录。默认路径是 `S:\Games\steam\steamapps\common\Probably Stolen`。

本机已在 `.tools/dotnet` 安装经 SHA-512 校验的 .NET SDK 10.0.405。脚本优先使用项目 SDK，其他电脑可安装 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 到系统路径。首次还原需要 NuGet 联网。模组目标为 netstandard2.1，测试程序使用 net10.0。本机游戏版本 1.0.1.5。升级游戏后重新验证版本和接口。

- [设计与路线](docs/DESIGN.md)
- [验证记录](docs/VERIFICATION.md)
- [运行时代码](mods/DeepSpaceTransit)
- [离线集成测试](tests/Program.cs)
- [官方开发手册](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.zh-CN.md)

发布包只有清单与模组 DLL。没有上传创意工坊。
