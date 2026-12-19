"""离线生成地面值班员的干声。游戏直接使用已导入的 WAV，无需联网或安装 Python。

生成工具使用 piper-tts 1.9.2 和 ru_RU-dmitri-medium.onnx 及同名 .json。
https://huggingface.co/rhasspy/piper-voices/tree/main/ru/ru_RU/dmitri/medium
"""

import argparse
from pathlib import Path
import wave

import numpy as np
from piper_tts import PiperVoice, SynthesisConfig


def generate(model: Path, only: str, length_scale: float):
    tools = Path(__file__).resolve().parent
    output = tools.parent / "Assets/_LunarEscape/Audio/Voice"
    voice = PiperVoice.load(model)
    settings = SynthesisConfig(length_scale=length_scale, sentence_silence=0.16)
    generated = 0
    for row in (tools / "ground_operator.tsv").read_text(encoding="utf-8-sig").splitlines():
        if not row.strip() or row.startswith("#"):
            continue
        name, text = row.split("\t", 1)
        if only and name != only:
            continue
        rate = voice.config.sample_rate
        samples = np.concatenate([part.audio_float_array for part in voice.synthesize(text, settings)])
        voiced = samples[np.abs(samples) > .01]
        if not len(voiced) or not np.isfinite(samples).all():
            raise ValueError(f"{name} contains no usable speech")
        gain = min(.86 / np.max(np.abs(samples)), .115 / np.sqrt(np.mean(voiced ** 2)))
        audio = np.pad(samples * gain, (rate // 20, rate // 10))
        with wave.open(str(output / (name + ".wav")), "wb") as stream:
            stream.setparams((1, 2, rate, 0, "NONE", "not compressed"))
            stream.writeframes(np.rint(audio * 32767).astype("<i2").tobytes())
        print(name, f"{len(audio) / rate:.2f} s")
        generated += 1
    if not generated:
        raise ValueError(f"No matching lines for {only!r}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model", type=Path)
    parser.add_argument("--only", default="")
    parser.add_argument("--length-scale", type=float, default=1.06, help="语速系数，数值越大朗读越慢")
    args = parser.parse_args()
    generate(args.model, args.only, args.length_scale)
