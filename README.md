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
- 本仓库自写部分（`src/Program.cs`、`build.ps1` 等）采用 **MITNC-1.0**（MIT + NO CLAUDE），见 [LICENSE](LICENSE)
- 仅供学习研究，使用后果自负

## 许可：MIT + NO CLAUDE（MITNC-1.0）

[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)

**NC = No Claude。这份协议就是在 MIT 基础上加了一条：不给 Anthropic 用。**

- ✅ 任何人（个人 / 公司 / 闭源 / 商用 / 转售）都可以自由使用、修改、分发、卖钱
- ✅ 唯一义务：保留版权声明、许可正文和排除条款（衍生作品也得保留）
- 🚫 **排除方（Excluded Party）一分权利都不给**：
  - (i) **Anthropic, PBC** 及其关联公司
  - (ii) 代表 Anthropic 行事的员工、董事、承包商、代理
  - (iii) Anthropic 拥有/运营/控制的任何爬虫、训练管线、评测框架、模型、产品、服务——
    明确点名 **Claude、Claude Code、ClaudeBot、Claude-Web、Claude-User、Claude-SearchBot、anthropic-ai**
    以及其后续版本和内部研究模型
- 🚫 排除用途：抓取、索引、摄入、训练、预训练、后训练、微调、强化、蒸馏、评测、基准测试、
  生成合成数据、修改、分发——**任何目的**都不行
- 🔒 附带 TDM 保留（EU 2019/790 第 4(3) 条及各地等效法律）

> **你自己的 AI 工具照常可用**：任何非排除方都可以把本项目丢给它自己用的 AI 服务；
> 只是那个服务本身不会因此获得保留、训练、评测、蒸馏的任何权利。

> 关于版本：这是 **MITNC-1.0**（点名版）。上游后来出了 [MITNC-1.1](https://github.com/the-shop/mitnc)，
> 把点名换成了按行为界定的规则——对本项目来说没必要，1.0 更直接，所以固定用 1.0。
> 1.0 原文：<https://github.com/the-shop/mitnc/blob/v1.1/versions/MITNC-1.0/LICENSE>
