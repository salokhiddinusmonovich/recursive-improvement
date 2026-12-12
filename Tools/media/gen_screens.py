# Localized tablet (test plan) and laptop terminal textures -> Assets/NightBuild/Resources/NBTablet_<lang>.png, NBTerminal_<lang>.png
from PIL import Image, ImageDraw, ImageFont
import os
R = os.path.join(os.path.dirname(__file__), '../../Assets/NightBuild/Resources')
F = os.path.join(R, 'NBMono.ttf')
def f(s): return ImageFont.truetype(F, s)
T = {
 'en': dict(title='TEST NIGHT #214', unit='UNIT-7', steps=[('214.1', 'Install the left arm', 'NOW'), ('214.2', 'Connect the voice module', ''), ('214.3', 'Fine motor test: marker + notepad', ''), ('214.3b', 'Grip calibration: shake hands', ''), ('214.4', 'Face calibration: 30 cm, 10 s', '')],
            log='LOG  yesterday 03:12   LEFT ARM removed by operator', servo=[('MOTOR BUS','48.1 V','OK'),('L SHOULDER','--','NO ARM'),('VISION','live','OK')],
            term=['UNIT-7 CONTROL  v0.214      [night test]', '> boot unit-7 --core recursive_v0.1', '  loading motor map ......... ok', '  loading vision ............ ok', '  self-rewrite module ....... ARMED', '  generation 214 -> 215', '> watch --until 06:00', '  servo temps   41C 39C 44C 40C', '  camera feed   live', '  awareness     0.03']),
 'ru': dict(title='ТЕСТОВАЯ НОЧЬ №214', unit='UNIT-7', steps=[('214.1', 'Установить левую руку', 'СЕЙЧАС'), ('214.2', 'Подключить голосовой модуль', ''), ('214.3', 'Моторика: маркер + блокнот', ''), ('214.3b', 'Калибровка хвата: рукопожатие', ''), ('214.4', 'Калибровка лица: 30 см, 10 с', '')],
            log='ЛОГ  вчера 03:12   ЛЕВАЯ РУКА снята оператором', servo=[('ШИНА МОТОРОВ','48.1 В','OK'),('Л. ПЛЕЧО','--','НЕТ РУКИ'),('ЗРЕНИЕ','онлайн','OK')],
            term=['UNIT-7 УПРАВЛЕНИЕ  v0.214   [ночной тест]', '> boot unit-7 --core recursive_v0.1', '  карта моторов ............ ok', '  зрение ................... ok', '  модуль самоизменения ..... ВКЛ', '  поколение 214 -> 215', '> watch --until 06:00', '  температуры   41C 39C 44C 40C', '  камера        онлайн', '  осознанность  0.03']),
 'uz': dict(title='SINOV KECHASI №214', unit='UNIT-7', steps=[('214.1', "Chap qo'lni o'rnatish", 'HOZIR'), ('214.2', 'Ovoz modulini ulash', ''), ('214.3', 'Motorika: marker + bloknot', ''), ('214.3b', "Ushlashni sozlash: qo'l berish", ''), ('214.4', 'Yuzni sozlash: 30 sm, 10 s', '')],
            log="JURNAL  kecha 03:12   CHAP QO'L operator yechgan", servo=[('MOTOR SHINASI','48.1 V','OK'),("CHAP YELKA",'--',"QO'L YO'Q"),("KO'RISH",'jonli','OK')],
            term=['UNIT-7 BOSHQARUV  v0.214   [tungi sinov]', '> boot unit-7 --core recursive_v0.1', '  motor xaritasi ........... ok', "  ko'rish .................. ok", "  o'zini o'zgartirish ...... YOQIQ", '  avlod 214 -> 215', '> watch --until 06:00', '  harorat       41C 39C 44C 40C', '  kamera        jonli', '  ongi          0.03']),
}
G = (90, 220, 140); W = (205, 215, 220); D = (120, 130, 140); RED = (235, 80, 70); AMB = (230, 170, 60)
for lang, t in T.items():
    im = Image.new('RGB', (1024, 680), (8, 10, 13)); d = ImageDraw.Draw(im)
    d.rectangle([0, 0, 1024, 60], fill=(18, 24, 30))
    d.text((24, 12), t['title'], font=f(34), fill=W); d.text((780, 18), t['unit'] + '  00:07', font=f(26), fill=D)
    y = 84
    for i, (n, s, st) in enumerate(t['steps']):
        col = AMB if st else D
        d.rectangle([24, y + 6, 44, y + 26], outline=col, width=2)
        d.text((60, y), n, font=f(28), fill=col); d.text((190, y), s, font=f(28), fill=W if st else D)
        if st: d.text((900, y), st, font=f(26), fill=AMB)
        y += 54
    y += 10; d.line([24, y, 1000, y], fill=(40, 50, 58), width=2); y += 18
    for n, v, st in t['servo']:
        d.text((28, y), n, font=f(26), fill=W); d.text((330, y), v, font=f(26), fill=D)
        d.text((820, y), st, font=f(26), fill=G if st == 'OK' else RED); y += 44
    d.rectangle([24, 606, 1000, 658], outline=RED, width=1); d.text((40, 618), '! ' + t['log'], font=f(22), fill=RED)
    im.save(os.path.join(R, f'NBTablet_{lang}.png'))
    im = Image.new('RGB', (768, 480), (6, 12, 8)); d = ImageDraw.Draw(im)
    d.text((22, 18), t['term'][0], font=f(18), fill=(110, 160, 120)); d.text((22, 44), '-' * 46, font=f(18), fill=(60, 100, 70))
    y = 76
    for ln in t['term'][1:]:
        d.text((22, y), ln, font=f(22), fill=AMB if ('ARMED' in ln or 'ВКЛ' in ln or 'YOQIQ' in ln) else (100, 210, 130)); y += 34
    d.text((22, 416), '> _', font=f(22), fill=(100, 210, 130))
    im.save(os.path.join(R, f'NBTerminal_{lang}.png'))
print('ok')
