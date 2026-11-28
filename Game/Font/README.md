# 演出字体

`SourceHanSerifCN-Heavy.otf` —— 思源宋体 CN Heavy（Source Han Serif CN, Heavy）。
Adobe 与 Google 联合开发的开源字体，授权为 SIL Open Font License 1.1，允许随软件一起分发；
许可证全文见同目录 `SourceHanSerif-OFL.txt`（原始地址 https://github.com/adobe-fonts/source-han-serif/blob/master/LICENSE.txt）。
字体整体的版权与素材归属见仓库根目录 `NOTICE.md`。

只给全屏 BOSS 红字和封面标题用。字号 54、行高 70，衬线横细竖粗，远看是碑刻、近看有笔锋。
正文、按钮、日志仍是 Microsoft YaHei UI —— 宋体小字在屏上会发虚，长段说明读起来更累。

换字体只需把同名字族的新文件放进本目录并改 `DisplayFont.FamilyName`（`DisplayFont.cs`）。
字族名不是文件名，取法：`[Windows.Media.Fonts]::GetFontFamilies(<目录 Uri>)` 里 `./#` 后面那串。
文件缺失或读不进时 `DisplayFont.Family` 返回 null，界面回退原字体，不影响任何逻辑。
