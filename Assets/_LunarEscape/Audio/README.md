# 游戏声音

- `Voice/` 内是俄语配音。保留文件名与 Unity 的 .meta，即可用自己的 WAV 替换。篮球每命中一次播放 `cmd_basket.wav`，它不经过无线电滤镜。台词原稿在 `Tools/voice_lines.tsv`。
- `Evacuation Alarm.wav` 是撤离警报。
- 在这个目录的 `Resources/SoundOverrides/` 中放入与 `FeedbackSound` 枚举同名的音频（例如 `Click.wav`、`DrillLoop.wav`、`Hiss.wav`、`BasketballBounce.wav`）即可替换对应的合成音效。循环素材的首尾应衔接。没有替换素材时游戏使用原来的合成声音。
