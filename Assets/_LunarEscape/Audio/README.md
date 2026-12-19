# 游戏声音

- `Voice/` 内是俄语配音。保留文件名与 Unity 的 .meta，即可用自己的 WAV 替换。篮球每命中一次播放 `cmd_basket.wav`，它不经过无线电滤镜。基地警报 `cup_exp_wake.wav`、地月转移旁白 `launch_transfer_home.wav` 等台词见 `Tools/voice_lines.tsv`。
- `Voice/earth_*.wav` 共 20 条俄语语音。`earth_welcome` 只在第一班修好天线并在实验室开机后播放。第二班通信中断，按重启并求救后先播 `earth_copy`，随后才按进度播放地面值班员的提示和鼓励。使用 [Piper 俄语 Dmitri 模型](https://huggingface.co/rhasspy/piper-voices/tree/main/ru/ru_RU/dmitri/medium)单独合成，未加老式对讲机滤波。台词见 `Tools/ground_operator.tsv`，使用 `python Tools/generate_ground_operator.py 路径/ru_RU-dmitri-medium.onnx` 可离线重做，在末尾追加 `--only earth_copy` 仅生成回执。语速参数默认为 1.06。部分较早的提示使用 `--length-scale 1.02`。游戏直接读取音频，玩家无需安装模型。
- `Evacuation Alarm.wav` 是撤离警报。
- 在这个目录的 `Resources/SoundOverrides/` 中放入与 `FeedbackSound` 枚举同名的音频（例如 `Click.wav`、`DrillLoop.wav`、`Hiss.wav`、`BasketballBounce.wav`）即可替换对应的合成音效。循环素材的首尾应衔接。没有替换素材时游戏使用原来的合成声音。
