import json
from pathlib import Path

path = Path('Assets/_LunarEscape/Localization/repair-texts.json')
table = json.loads(path.read_text(encoding='utf-8-sig'))
rows = '''cargo.pack.ready|松手收纳|RELEASE TO STOW|ОТПУСТИТЕ В СУМКУ
life.dock.complete|对接完成 · 接口已锁定|DOCKED · PORT LOCKED|СТЫКОВКА ЗАВЕРШЕНА
life.dock.capturing_progress|接口捕获中 · {0}%|PORT CAPTURE · {0}%|ЗАХВАТ ПОРТА · {0}%
life.dock.assist_disabled|手动 · 对齐红白框，缓慢接近|MANUAL · ALIGN FRAMES, CLOSE SLOWLY|ВРУЧНУЮ · СОВМЕСТИТЕ РАМКИ
life.dock.front|移到接口正前方 · 不要贴近舱体|MOVE IN FRONT OF THE PORT|ПЕРЕЙДИТЕ ПЕРЕД СТЫКОВОЧНЫМ ПОРТОМ
life.dock.range|沿蓝色引导框接近 · 12 米内辅助|FOLLOW BLUE GATES · ASSIST AT 12 m|ПО СИНИМ РАМКАМ · ПОМОЩЬ С 12 м
life.dock.offset|平移飞船 · 让红白框同心|TRANSLATE · CENTER THE RED FRAME|СМЕСТИТЕСЬ К ЦЕНТРУ РАМКИ
life.dock.angle|修正姿态 · 对齐红白刻线|ROTATE · MATCH THE INDEX MARKS|ПОВЕРНИТЕСЬ · СОВМЕСТИТЕ МЕТКИ
life.dock.brake|按住制动 · 降低速度与旋转|HOLD BRAKE · SLOW TRANSLATION / SPIN|ТОРМОЗИТЕ · СНИЗЬТЕ СКОРОСТЬ И ВРАЩЕНИЕ
life.dock.release|松开推力按钮 · 让辅助接管|RELEASE THRUST TO LET ASSIST TAKE OVER|ОТПУСТИТЕ ТЯГУ ДЛЯ АВТОСБЛИЖЕНИЯ
life.dock.aligning|辅助已接管 · 减速并对齐|ASSIST ACTIVE · BRAKING / ALIGNING|ПОМОЩЬ АКТИВНА · ТОРМОЖЕНИЕ / ВЫРАВНИВАНИЕ
life.dock.approaching|辅助已接管 · 正在缓慢靠近|ASSIST ACTIVE · SLOW APPROACH|ПОМОЩЬ АКТИВНА · МЕДЛЕННОЕ СБЛИЖЕНИЕ'''
for line in rows.splitlines():
    key, zh, en, ru = line.split('|')
    entry = next((e for e in table['entries'] if e['key'] == key), None)
    if entry is None:
        entry = {}; table['entries'].append(entry)
    entry.update(key=key, zh=zh, en=en, ru=ru)
path.write_text(json.dumps(table, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
