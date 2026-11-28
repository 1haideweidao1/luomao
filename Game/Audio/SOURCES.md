# 音效素材清单与许可证登记

本目录只放 `.wav` 文件，文件名必须与下表一致（代码按文件名查找，改名即失效）。

## 规格（定死，改口径要同步改 Game/Sfx.cs 的注释）

| 项 | 要求 |
|---|---|
| 格式 | **WAV / PCM 16-bit**。SoundPlayer 不支持 MP3、24-bit、浮点 |
| 采样率 | 44100 Hz |
| 声道 | 单声道 |
| 响度 | 峰值约 −3 dBFS，不削波 |
| 静音头 | 裁到 50ms 以内（WPF 播放有几十毫秒延迟，留静音会显得"点了没反应"） |
| 尾静音 | 不要长段空白 |
| 体积 | 单个 ≤ 200 KB，整包 ≤ 1.5 MB |

## P0（缺一个就不要接战斗音效）

| 文件 | 用途 | 时长 | 代码触发点（当前行号） |
|---|---|---|---|
| `fire.wav` | 我方开炮 | 0.3–0.5s | `FireAt` 1113，真正开火后（1140 炮弹分支 / 1152 普通分支之后） |
| `hit.wav` | 命中 | 0.3–0.6s | `AfterShot` 1162，`result == 1` |
| `miss.wav` | 未中 | 0.4–0.8s | `AfterShot` 1162，`result == 0` |
| `sink.wav` | 击沉 | 1.0–2.0s | `AfterShot` 1162，`result == 2` |
| `click.wav` | 按钮点击 | 0.03–0.08s | `Btn` 187，`b.Click` 里包住 `act()` |
| `enemy_fire.wav` | 敌方开炮 | 0.3–0.5s | `EnemyTurn` 1207，`_player.Attack` 之前 |

## P1（有就更好）

| 文件 | 用途 | 时长 | 代码触发点（当前行号） |
|---|---|---|---|
| `damage.wav` | 我舰被打中 | 0.3–0.6s | `EnemyTurn` 1207，`r >= 1` 时 |
| `skill.wav` | 技能发动 | 0.5–1.0s | `UseSkill` 1092 开头（已用过被拦下时不响） |
| `buy.wav` | 金币、交易 | 0.2–0.4s | `Buy` 1599 / `BuyAmmoRefill` 1643 成交后 |
| `relic.wav` | 获得藏品 | 0.6–1.2s | 掉落（`FinishBattle` 1368 附近）/ `OfferMiniBossRelic` 1482 |
| `warning.wav` | BOSS 相位警告 | 0.8–1.5s | `BossSpecial` 1260 开头 |

## P2（先别管）

`page.wav`（图鉴翻页）、`retreat.wav`、`defeat.wav`、`bgm.wav`（60–180s，首尾可无缝循环）。

## 许可证登记（每加一个文件就填一行）

优先 **CC0**。若必须用 CC-BY，必须在本表填全并在 `README.md` 致谢区写入。

| 文件 | 来源包 | 原始文件名 | 作者 | 许可证 |
|---|---|---|---|---|
| `fire.wav` | Kenney · Sci-Fi Sounds | `explosionCrunch_000`（裁 0.45s，>60Hz） | Kenney | CC0 |
| `enemy_fire.wav` | Kenney · Sci-Fi Sounds | `lowFrequency_explosion_001`（低通 320Hz，−4.5dB） | Kenney | CC0 |
| `hit.wav` | Kenney · Impact Sounds | `impactMetal_medium_000` + `impactSoft_medium_000` | Kenney | CC0 |
| `sink.wav` | Kenney · Sci-Fi + Impact | `explosionCrunch_001` + `impactMetal_light_000`（叠 0.55） | Kenney | CC0 |
| `damage.wav` | Kenney · Impact Sounds | `impactPunch_heavy_000`（低通 900Hz） | Kenney | CC0 |
| `skill.wav` | Kenney · Sci-Fi Sounds | `forceField_000` | Kenney | CC0 |
| `click.wav` | Kenney · UI Audio | `click2`（裁 0.05s） | Kenney | CC0 |
| `buy.wav` | Kenney · RPG Audio | `handleCoins2`（48kHz 重采样到 44.1k） | Kenney | CC0 |
| `relic.wav` | Kenney · Impact Sounds | `impactBell_heavy_000`（裁 1.1s） | Kenney | CC0 |
| `miss.wav` | 本机合成（numpy/scipy） | 带限噪声衰减 + 三颗气泡音 | 自制 | 无版权要求 |
| `warning.wav` | 本机合成（numpy/scipy） | 双声下行鸣响 + 110Hz 脉动 | 自制 | 无版权要求 |

包地址：`https://kenney.nl/assets/impact-sounds`、`/ui-audio`、`/sci-fi-sounds`、`/rpg-audio`。
Kenney 素材为 CC0，可商用、无需署名；此处登记仅为溯源。

生成脚本：`%TEMP%\kenney_audio\build_audio.py`（一次性工具，未放进仓库）。重新生成时的口径：44.1kHz、单声道、PCM16、峰值 −3 dBFS（`damage`/`enemy_fire` 有意压到 −4/−4.5 以示区分）。

CC0 来源优先级：Kenney.nl（风格统一、体积小）> freesound.org（必须筛 CC0）> Pixabay SFX > Sonniss GDC > OpenGameArt（注意区分 CC0 与 CC-BY）。

## 与代码的接口

- 播放层：`Game/Sfx.cs`，`Sfx.Play(Sfx.Fire)` 这类调用；结果码映射用 `Sfx.PlayResult(result)`。
- 缺失文件：静默跳过，不报错，不阻塞流程；可用 `Sfx.LoadedCount` / `Sfx.LastError` 自查。
- 关闭音效：环境变量 `DSH_NO_AUDIO=1`（自检与 `DSH_UI_SNAP` 截图建议开启，避免录音设备缺失时卡顿）。
- 构建：`.csproj` 已加 `Content Include="Game\Audio\*.wav" CopyToOutputDirectory="PreserveNewest"`，新增 wav 无需改工程。

## BGM 占位（2026-11-23）

- `bgm_menu.wav`：30 秒、22050Hz、单声道、PCM16，由 `_art_test\make_bgm_placeholder.py` 用 numpy 合成（55/110/165Hz 低频骨架 + 60–400 个 1/30Hz 整数倍正弦叠加成的周期噪声，10 秒一轮潮汐 LFO；末尾 1 秒交叉淡化，保证循环接缝不跳）。
- 用途：给 `Bgm.cs` 提供一条可循环的占位曲，验证"有文件就循环、没文件就静默"的整条链路；成品曲子到位后直接覆盖同名文件即可，不需要改代码。
- 音量：设置面板「音乐音量」默认 45%，写库 `hz_settings.bgm_volume`。
