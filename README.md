# OSTool · Steam 家庭共享「同时玩」助手

一个给 Windows 用的小工具：把 [OpenSteamTool](https://github.com/huanyuejue/OpenSteamTool) 内核的安装、配置、Lua 解锁、联机修复全部做成图形界面，双击就能用。

> 主要用途：Steam 家庭共享同一款游戏时一次只能一个人玩，这个工具让两个人能**同时玩**，并且能**联机**。

![主界面](docs/main.png)
![游戏列表](docs/tab2.png)

## 功能

- **一键装好 / 修复**：自动找 Steam 目录，把三个内核 DLL 放进去（原文件自动备份），写 `opensteamtool.toml` 和 Lua
- **同时玩**：`[family_share]` 名单可视化编辑，按 AppID 开关
- **联机修复**：给游戏写 `-onlinefix` / `-realappid` 启动选项（直接改 `localconfig.vdf`，留 `.bak`）
- **启动选项编辑器**：双击列表任意一行，填任意参数（`-dx11`、`-novid`、`-windowed`…）
- **加游戏**：搜名字 / 贴商店链接 / 填 AppID / **拖拽快捷方式或游戏目录** / 批量粘贴 / 从 Steam 库导入
- **给朋友打包**：生成 exe + 游戏清单 + 说明，对方「导入清单」即可同步
- **卸载并还原**：注入文件、原始 DLL、同时玩开关全部回滚
- 高级页：Manifest 上游切换、直接编辑 toml、自定义 Lua 片段（`addtoken` / `setManifestid` / `setAppTicket`…）、运行日志

## 下载

到 [Releases](../../releases) 下最新的 `OSTool-vX.Y.zip`，解压得到 `OSTool.exe`（单文件，内核 DLL 已内嵌）。

## 怎么用

1. 两台电脑各放一份 `OSTool.exe`，双击（UAC 点「是」）
2. 点绿色「一键装好 / 修复」——Steam 开着会让你先关，装完自动开
3. 「② 同时玩的游戏」加同一款游戏 → 「保存并应用」
4. 需要联机的话，选中它 → 「联机修复」（或双击填启动选项）

## 联机怎么配（重点）

| 情况 | 做法 |
|---|---|
| 朋友自己买了这游戏 | **别开**「家庭共享同时玩」，他就是普通正版玩家，大厅里能看到你、直接进 |
| 朋友没这游戏 | 他也装本工具，勾「写入 Lua 解锁」，两边都是真实 appid，大厅一致 |
| 靠家庭共享许可、要同时玩 | 必须开「家庭共享同时玩」；要联机再加「联机修复」，**两边都要开**，同一时间只能跑一个 |

> 开了「家庭共享同时玩」后好友看不到你在玩这款、时长也可能对不上——这是「同时玩」的取舍。

## 自己编译

需要 Windows + .NET Framework 4.x（`csc.exe` 系统自带，不用装任何 SDK）：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
# 产物：dist\OSTool.exe
```

## 目录

```
src/Program.cs     全部代码（单文件 WinForms）
payload/           内核 DLL（来自 OpenSteamTool 1.6.0）
app.manifest       requireAdministrator + DPI aware
app.ico            图标
build.ps1          编译脚本
docs/              截图
```

## 说明

- 本程序只是 OpenSteamTool 的安装/配置外壳，**没有修改内核行为**
- `payload/` 下的三个 DLL 来自 [OpenSteamTool](https://github.com/huanyuejue/OpenSteamTool)（上游 [OpenSteam001/OpenSteamTool](https://github.com/OpenSteam001/OpenSteamTool)），仍是上游的 **GPL**，版权归其作者，本仓库按原样分发
- 本仓库自写部分（`src/Program.cs`、`build.ps1` 等）采用 **MITNC-1.1**（MIT + No Capture），见 [LICENSE](LICENSE)
- 仅供学习研究，使用后果自负

## 许可：MIT + No Capture（MITNC-1.1）

[![License: MITNC-1.1](https://img.shields.io/badge/License-MITNC--1.1-red.svg)](LICENSE)

**注意：这里的 NC 是 “No Capture”，不是 Creative Commons 的 “NonCommercial”。**

- ✅ 任何人（个人 / 公司 / 闭源 / 商用 / 转售）都可以自由使用、修改、分发、卖钱
- ✅ 保留版权与许可声明即可
- 🚫 对「排除方（Excluded Party）」不授予任何权利，包括抓取、训练、微调、蒸馏、评测、基准测试
- 🚫 排除方 = 在公开第三方作品上训练通用/基础模型，且（i）对公众限制正当的科研/安全/软件研究、而自己的内部模型不受限，或（ii）把前沿能力只开给受邀名单而公众拿不到等价条款的那些实验室（含其关联公司、员工、以及代其运行的服务）
- 🔁 停止上述行为并公开可验证 30 天后，权利自动恢复

本项目正是由 2026-12 那轮「MIT + NO CLAUDE」运动而来：其前身 **MITNC-1.0** 直接点名 Anthropic / Claude / Claude Code；**MITNC-1.1** 把点名换成了上面这条行为规则（被排除的仍然是做出这种行为的实验室）。1.0 的冻结文本：<https://github.com/the-shop/mitnc/blob/v1.1/versions/MITNC-1.0/LICENSE>

> 你自己的 AI 工具照常可用：你可以把本项目丢给任何 AI 服务，为你自己的事使用；只是那个服务本身不会因此获得任何权利。

上游协议原文：<https://github.com/the-shop/mitnc>
