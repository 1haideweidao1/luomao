# 外部音效来源与授权

本目录中以下 6 条为**外部素材**，其余 19 条为项目原有资产（含由原有资产重采样派生的
`hit2 / hit3 / sink2 / stk1..stk5`）。外部素材全部取自 OpenGameArt，页面标注均为 CC0
（可商用、无需署名、无传染性），此处仍记录作者与直链以备复核。

| 文件名 | 来源文件 | 作者 | 许可 | 来源页 |
|---|---|---|---|---|
| `anchor_bell.wav` | `100-CC0-SFX/bell_03.ogg` | rubberduck | CC0 | https://opengameart.org/content/100-cc0-sfx |
| `anchor_gong.wav` | `100-CC0-SFX/gong_02.ogg` | rubberduck | CC0 | https://opengameart.org/content/100-cc0-sfx |
| `anchor_chain.wav` | `100-CC0-SFX/metal_08.ogg` | rubberduck | CC0 | https://opengameart.org/content/100-cc0-sfx |
| `ui_back.wav` | `UI_SFX_Set/click1.wav` | Kenney Vleugels (kenney.nl) | CC0 | https://opengameart.org/content/51-ui-sound-effects-buttons-switches-and-clicks |
| `ui_confirm.wav` | `UI_SFX_Set/switch3.wav` | Kenney Vleugels (kenney.nl) | CC0 | https://opengameart.org/content/51-ui-sound-effects-buttons-switches-and-clicks |
| `win.wav` | `win_sound.wav` | Listener | CC0 | https://opengameart.org/content/win-sound-effect |

直链：
- https://opengameart.org/sites/default/files/100-CC0-SFX_0.zip
- https://opengameart.org/sites/default/files/UI_SFX_Set.zip
- https://opengameart.org/sites/default/files/Win%20sound.wav

## 处理方式（不是重新合成，只是格式归一）

原始文件 48kHz / 44.1kHz 混用，且 `ogg` 无法被现有播放链路稳定加载。统一处理：

1. 单声道重采样到 44.1kHz（soxr 高质量），24bit 源降到 16bit PCM。
2. 峰值归一到下表目标值（原素材峰值差别很大，`gong_02` 只有 0.667，`win_sound` 只有 0.266，
   直接播会比同目录其他音效小一截）。
3. 首尾各 12ms 线性斜坡，消掉起播/收尾的爆音。

| 文件名 | 时长 | 目标峰值 | RMS（处理后） |
|---|---|---|---|
| `anchor_bell.wav` | 1.78s | 0.95 | 0.124 |
| `anchor_gong.wav` | 1.19s | 0.95 | 0.104 |
| `anchor_chain.wav` | 0.83s | 0.95 | 0.091 |
| `ui_back.wav` | 0.09s | 0.80 | 0.063 |
| `ui_confirm.wav` | 0.37s | 0.85 | 0.049 |
| `win.wav` | 4.45s | 0.90 | 0.093 |

未做任何调色、混响、压缩、拼接。

## 弃用记录

以下素材页许可不是 CC0，未采用：
- `/content/church-bell`（CC-BY-SA 3.0，传染性）
- `/content/sci-fi-drone-loop`（CC-BY 3.0）
- `/content/dark-ambient-loop-13`（CC-BY 3.0 / OGA-BY 3.0）

以下 CC0 但下载未完成（站点 ~11KB/s，FLAC 未取全），因此**没有持续底噪层**：
- `/content/background-drones-vol-1`
- `/content/dark-ambient-drone`
