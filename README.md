# 落锚 · ANCHORAGE

![封面](Game/Art/cover.png)

单机运行的 WPF 舰棋肉鸽。在自己的格网上布阵，在对手的格网上开火，用有限弹药打完一层层海图，一直沉到归墟海沟的尽头。

Windows · .NET 10 · WPF · 25 个 `.cs` 文件 / 13,025 行

## 功能

- **双格网对局**：己方布阵、敌方开火，行列标号 A–J / 1–10；局内情报逐步落盘（确认有船、扫过为空、整行仍有舰体）。
- **弹药预算制**：每层给固定弹药，打空只能撤退，撤退要付出代价；三种结算结果——全歼、撤退、全灭返航。
- **五种弹种**：十字炮、散射炮、鱼雷（直线贯穿）、深水炸弹（只吃深水格）、连锁弹（沿相邻格扩散）。
- **五种技能**：侦察、声呐、空袭、雷达、深水炸弹，同时最多携带三个。
- **二十六件藏品分四阶**，另有诅咒与纯净两类特殊藏品。
- **四位 BOSS，各有独立规则**：第 12 号·封锁、零号·初锚、记录员·倒写者、岑·起锚者；迎战页给出绝活与对策。
- **两档航程**：24 层全航程，12 层短航程在第 12 层落幕；24 层通关后可开启归墟海沟（三连战）。
- **元游戏**：三选一节点、改道（花费金币或交出一件藏品）、战后三选一（维修 / 招募 / 补给；招募按舰格数 20/40/60% 失败）、商店刷新；商店藏品价全局固定，不随层数上浮，战后金币同样固定。
- **存档**：进入下一层即写盘，主菜单可续玩；设置项持久化。

## 技术栈

| 项 | 说明 |
|---|---|
| 语言 / 框架 | C#，.NET 10（`net10.0-windows`），WPF |
| 界面 | 全项目一个 XAML（`MainWindow.xaml`），主流程在 `MainWindow.xaml.cs`，`Phase` 状态机推进 |
| 进程模型 | 单进程桌面程序，无服务端、无网络请求 |
| 数据 | 存档、设置、档案写 exe 同级的 JSON（`records.json`、`settings.json`、`run.json`、`profile.json`）；该目录不可写时回退到用户配置目录 |
| 资源 | `Game\` 下的美术、音频、字体由 csproj 的 `Content` 规则拷进输出目录，运行期按 `AppContext.BaseDirectory` 查找 |

程序没有 `App.xaml`：入口由 `StartupObject=HaiZhanRogue.Wpf.Launcher` 加 `EnableDefaultApplicationDefinition=false` 指定。

## 快速开始

**环境要求**：Windows（需支持 .NET 10），.NET 10 SDK。

```powershell
dotnet build 海战棋肉鸽Wpf.csproj
cd bin\Debug\net10.0-windows
.\海战棋肉鸽Wpf.exe
```

在 PowerShell 里直接 `.\海战棋肉鸽Wpf.exe` 会阻塞当前终端；需要后台启动时用 `Start-Process`，或在 cmd 里 `start /b`。

## 目录结构

```
.
├─ MainWindow.xaml / .xaml.cs   唯一界面与全部流程（约 7.8k 行）
├─ Program.cs                   Launcher 入口与全局静态
├─ Art.cs / ArtMap.cs           资源加载缓存、枚举到文件名的映射
├─ Bgm.cs / Sfx.cs / Mix.cs     四槽位 BGM、音效池、战斗时序混音
├─ Narrative.cs                 叙事文本层：环境句、BOSS 登场、结局、行商
├─ DisplayFont.cs               演出字体加载与回退
├─ Game\                        规则与数值（16 个 .cs：Board / MapGen / DensityAI /
│                               BossBook / RelicPool / ShellPool / SkillPool / SquadPool /
│                               Scoring / Store / Profile / Settings / GameConfig / Data / Enums / Sfx）
│  ├─ Art\                      138 张图：icons 111、bg 10、boss 4、char 5、ending 4、sea 3、cover
│  ├─ Audio\                    30 条 wav：音效 25 + BGM 5
│  └─ Font\                     思源宋体 Heavy（OFL 1.1）
├─ NOTICE.md                    第三方素材的权利归属与移除方式
└─ .gitignore
```

## 开发与调试

环境变量（全部可选）：

| 变量 | 作用 |
|---|---|
| `DSH_SEED=<n>` | 固定随机种子，复现同一局 |
| `DSH_UI_SMOKE=<file>` | 无头自检：跑完主流程与断言，结果写文件 |
| `DSH_UI_SNAP=<png>` + `DSH_UI_SNAP_STEP=<step>` | 不显示窗口，把指定界面渲染成 PNG |
| `DSH_NO_AUDIO=1` | 关闭音频（无音频设备或批量截图时建议开启） |
| `DSH_VOLUME=0..100` | 覆盖默认音量 |

```powershell
# 无头自检
$env:DSH_UI_SMOKE = "$PWD\_smoke.txt"; .\海战棋肉鸽Wpf.exe

# 渲染某个界面
$env:DSH_UI_SNAP = "$PWD\x.png"; $env:DSH_UI_SNAP_STEP = "bossintro"; .\海战棋肉鸽Wpf.exe
```

键盘：`1–9` 按序点当前按钮，`Enter` 开始 / 继续 / 接受，`Esc` 返回（战斗中为撤退，行商为离开），布阵阶段 `R` 旋转、`U` 撤销、`A` 自动摆。完整说明在游戏内「操作说明」页。

## 素材与授权

美术、音效、字体、配乐的来源与权利状态，逐条写在 **[NOTICE.md](NOTICE.md)**。要点：

- 音效 25 条：15 条来自 OpenGameArt / Kenney（CC0），10 条自制或由自制素材派生。
- 配乐 5 条：4 条转码自外部商业作品，1 条来源待确认，均不作商业用途、不单独分发。
- 字体：思源宋体，SIL OFL 1.1，许可证全文见 `Game\Font\SourceHanSerif-OFL.txt`。

## 已知限制

- 平衡未做长时间实战验证，数值来自内部推演与模拟。
- `MainWindow.xaml.cs` 仍是单文件 7.8k 行，未拆分。
- BGM 循环采用 `MediaEnded` 回零重播，接缝是硬切。
- 无单元测试；自检依赖 `DSH_UI_SMOKE` 的集成断言。

## 许可

课程作品，用于展示与交流，不用于商业用途。代码与叙事文案未附加开源许可，**保留所有权利**；第三方素材的权利归属见 NOTICE.md。仓库不接受外部 PR。
