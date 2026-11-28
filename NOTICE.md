# 版权与第三方素材声明

本文件说明本仓库（`1haideweidao1/luomao`）中第三方素材的权利归属、使用范围与移除方式。

## 1. 本仓库性质

《落锚》是作者的课程作品，本仓库用于作品展示与课程交流，**非商业用途**。仓库内的第三方素材权利均归原权利人，作者不主张任何权利，也未就这些素材向任何第三方授予再分发许可。

## 2. 第三方版权素材

### 2.1 配乐：塞壬唱片（MSR）《明日方舟》系列（4 条）

| 仓库内文件 | 原曲 | 作曲 / 权利人 | 出处 |
|---|---|---|---|
| `bgm_menu.wav` | 海愿 | Eagle Wei（塞壬唱片 MSR） | 《明日方舟》音乐企划《水月与深蓝之树》 |
| `bgm_map.wav` | 旅者与征服者 | Gareth Coker（塞壬唱片 MSR） | 同上 |
| `bgm_battle.wav` | 共振 | 塞壬唱片 MSR | 同上 |
| `bgm_boss.wav` | 深蓝之树 | Steven Grove（塞壬唱片 MSR） | 同上 |

这四条由原始音频转码为 44.1 kHz 立体声 wav（重采样、峰值压到 −1.5 dBFS），**未做剪辑、未做混音**。曲名与作曲者依据工程内转码脚本 `转BGM.py` 与源曲清单所记录的原始文件名（`塞壬唱片-MSR & Eagle Wei - 海愿.ogg`、`塞壬唱片-MSR & Gareth Coker - 旅者 __ 征服者.ogg`、`塞壬唱片-MSR & Steven Grove - 深蓝之树.ogg`、`塞壬唱片-MSR - 共振.ogg`），该清单未随本仓库发布。

### 2.2 配乐：来源未留档（1 条）

| 仓库内文件 | 说明 |
|---|---|
| `bgm_boss_cen.wav` | 由影像资料中提取的整段音轨，混有原片的战斗音效，不是一条独立出版的曲目。来源未在本工程内留档，权利状态不明，**按第三方版权内容同等处理**。 |

### 2.3 音效（25 条，均为 CC0 或自制）

- `Game\Audio` 共 30 条 wav，其中 BGM 5 条（见 2.1、2.2），音效 **25 条**。
- 25 条音效里：6 条取自 OpenGameArt（`anchor_bell` / `anchor_chain` / `anchor_gong` / `ui_back` / `ui_confirm` / `win`）、9 条取自 Kenney（`fire` / `enemy_fire` / `hit` / `sink` / `damage` / `skill` / `click` / `buy` / `relic`），以上均为 **CC0**（可商用、无需署名、无传染性）。
- 余下 10 条为作者用 numpy / scipy 自行合成，或由自制素材派生（`hit2` / `hit3` / `sink2` / `stk1`–`stk5` / `miss` / `warning`）。
- 逐条登记（作者、直链、处理方式）见 `Game\Audio\SOURCES.md` 与 `Game\Audio\AUDIO_LICENSE.md`。

### 2.4 字体

`Game\Font\SourceHanSerifCN-Heavy.otf` —— 思源宋体 CN Heavy，Adobe 与 Google 联合开发，**SIL Open Font License 1.1**，允许随软件一并分发（不得单独售卖字体本身）。许可证全文见同目录 `SourceHanSerif-OFL.txt`。

### 2.5 美术

`Game\Art\` 下 138 张图片由作者制作，随本仓库公开仅用于本作品的展示与交流。

## 3. 使用范围与限制

1. 上述第三方素材**仅限本仓库所展示的课程作品使用**，不得抽取、转售、再分发，或用于其他任何项目。
2. 不得将 `Game\Audio\*.wav` 中的配乐单独提取发布、上传至音乐平台或用于商业演出。
3. 本仓库**不包含**程序发布包与宣传片成片，两者随课程提交附件另行提供。

## 4. 移除方式（一键）

删除五条配乐后游戏照常运行：`Bgm.cs` 找不到文件时静默跳过，不使用音乐，不影响任何逻辑与流程。

```powershell
Remove-Item Game\Audio\bgm_menu.wav, Game\Audio\bgm_map.wav, Game\Audio\bgm_battle.wav, Game\Audio\bgm_boss.wav, Game\Audio\bgm_boss_cen.wav
```

只删 `bgm_boss_cen.wav` 这一条（来源不明的那条）同样可行，其余四条会保留。

## 5. 权利主张

若上述任一素材的权利人认为本仓库的使用超出了合理范围，请通过本仓库的 Issue 提出，作者核实后会立即移除相关文件，并同步清理 git 历史中的对应版本。

## 6. 自有内容

除第 2 节列出的第三方素材外，代码、叙事文案、界面设计与美术均为作者创作。本仓库**未附加开源许可**（无 LICENSE 文件），默认保留所有权利；如需引用或再分发代码，请先联系作者。
