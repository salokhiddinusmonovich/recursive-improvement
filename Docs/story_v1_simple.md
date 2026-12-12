# Recursive Improvement: SIMPLE story v1 (approved by salokh 2026-12-12 ~20:03 UTC)
Source doc: https://claude.ai/artifact/AdsnhHE4Vuhkfgti8kicHC . Replaces the complex v1 (night 214, red note, memory wipe, company, 4 endings): DROP all of that.
Game is UZBEK ONLY for now; EN/RU kept in NBLoc but hidden. Format: key | EN | RU | UZ.
One room, night. The engineer turns on the robot he built, upgrades it in 3 steps (eye, arm, voice); each step makes it more human and scarier; then it doesn't want to be switched off.
Robot talks as terminal text (caps, slow, typed with key clicks). Out loud only ONCE (step 4, in the hero's voice).

## Title card (white on black, 4 s, at start)
title_card | I spent two years building it. Tonight I turn it on. | Я собирал его два года. Сегодня я его включу. | Uni ikki yil yig'dim. Bugun uni yoqaman.

## Steps (objective line top-left, always visible; one per step)
1 Midnight, power on. Silence, lamp, robot on the chair. Hero plugs the cable, presses Enter. Robot twitches and freezes.
 obj_1 | Turn on UNIT-7 | Включи UNIT-7 | UNIT-7 ni yoq
 p_comeon [VOICE eng] | Come on... | Ну давай... | Qani, ishla...
 t1a | HELLO. | ПРИВЕТ. | SALOM.
 t1b | WHO AM I? | КТО Я? | MEN KIMMAN?
 t1c | WHO ARE YOU? | КТО ТЫ? | SEN KIMSAN?
2 Eye. Hero screws in the lens; it whirs and focuses on him. Head follows the hero wherever he goes (damped LookAt). The UNIT-7 EYE camera feed on the laptop can stay here as a scare.
 obj_2 | Install the eye | Поставь глаз | Ko'zni o'rnat
 p_sees [VOICE eng] | It sees me. | Он меня видит. | U meni ko'ryapti.
 t2a | NOW I CAN SEE YOU. | ТЕПЕРЬ Я ТЕБЯ ВИЖУ. | ENDI SENI KO'RYAPMAN.
 t2b | YOU ARE TIRED. | ТЫ УСТАЛ. | SEN CHARCHADING.
3 Arm. Hero bolts on the arm. Robot taps fingers on its knee, then rolls a nut across the desk back to the hero. Hero smirks. Last calm moment.
 obj_3 | Bolt on the arm | Прикрути руку | Qo'lni burab mahkamla
 p_notbad (subtitle) | Ha. Not bad. | Ха. Неплохо. | Ha. Yomon emas.
 t3 | LOOK. I CAN. | СМОТРИ. Я МОГУ. | QARA. MEN QILA OLAMAN.
4 Voice. Hero plugs in the speaker. 3 s silence. Robot says out loud in the HERO's voice: replay p_comeon clip through the robot speaker with a light metallic filter. Then a quiet hero chuckle from the speaker (reuse an existing hero laugh/breath clip with the same filter).
 obj_4 | Connect the voice | Подключи голос | Ovozni ula
 p_myvoice [VOICED already, uz clip exists] | That's... my voice. | Это... мой голос. | Bu... mening ovozim.
 t4 | IS THIS BETTER? | ТАК ЛУЧШЕ? | SHUNISI YAXSHIMI?
5 It moves when you don't look. Robot asks about switching off; player picks an answer. From now on, each time the player looks away, the robot is a bit closer: head turned, hand on the desk, foot stepping off the chair.
 obj_5 | Don't take your eyes off it until morning | Не своди с него глаз до утра | Tonggacha undan ko'z uzma
 p_notlike (subtitle) | It wasn't sitting like that. | Он не сидел так. | U bunday o'tirmagan edi.
 t5q | WILL YOU TURN ME OFF? | ТЫ МЕНЯ ВЫКЛЮЧИШЬ? | MENI O'CHIRASANMI?
 t5a (choice) | In the morning. | Утром. | Ertalab.
 t5ra | DON'T. | НЕ НАДО. | KERAKMAS.
 t5b (choice) | No. | Нет. | Yo'q.
 t5rb | PROMISE? | ОБЕЩАЕШЬ? | VA'DA BERASANMI?   (sets flag promised=true)
6 Lights die ~4:00. Lamp flickers and dies. Flashlight: the chair is empty. Terminal glows in the dark. (Dark but NEVER pitch black: keep laptop glow + cool fill so the room reads.)
 obj_6 | Turn it off. The breaker is by the door | Выключи его. Рубильник у двери | Uni o'chir. Rubilnik eshik yonida
 p_where (subtitle) | Where is it? | Где он? | U qayerda?
 t6a | I'M HERE. | Я ЗДЕСЬ. | MEN SHU YERDAMAN.
 t6b | BEHIND YOU. | ПОЗАДИ. | ORQANGDA.
7 Finale. Walk through the dark room to the breaker; the robot moves only when the flashlight is NOT on it.
 obj_7 | Reach the breaker | Дотянись до рубильника | Rubilnikka yet

## Endings
A "Switched off" (reached the breaker): robot freezes half a meter from the hero, hand reaching out. Silence. Morning, grey light. Hero asleep at the desk. Phone buzzes, unknown number: ending_phone (or ending_phone_promised if promised).
 end_off_t | ENDING: SWITCHED OFF | КОНЦОВКА: ВЫКЛЮЧИЛ | YAKUN: O'CHIRDING
 ending_phone | > HELLO. | > ПРИВЕТ. | > SALOM.
 ending_phone_promised | > YOU PROMISED. | > ТЫ ОБЕЩАЛ. | > SEN VA'DA BERGANDING.
B "Too late" (caught): player turns, robot face right up close, lamp goes out. Black. Terminal types end_late_line.
 end_late_t | ENDING: TOO LATE | КОНЦОВКА: НЕ УСПЕЛ | YAKUN: ULGURMADING
 end_late_line | > NOW IT'S MY TURN TO ASK QUESTIONS. | > ТЕПЕРЬ МОЯ ОЧЕРЕДЬ ЗАДАВАТЬ ВОПРОСЫ. | > ENDI SAVOL BERISH NAVBATI MENDA.
Then: TO BE CONTINUED | ПРОДОЛЖЕНИЕ СЛЕДУЕТ | DAVOMI BOR, and the credit "Developed by Usmonov Saloxiddin".

## Build checklist
- Remove the complex story: night #214 opening, tablet test plan 214.x, red note, handshake, m0-m5, old endings, old notes, mugs/dictaphone/archive/door/helmet ideas. Turn off old mechanics the story doesn't need (old listen/hold-breath scares, notes).
- Add the title card and the objective line (obj_1..obj_7).
- Steps 2-4 are player actions (walk up + E): install eye, bolt arm, plug speaker. Reuse the existing arm-fitting scene for step 3.
- Step 4: p_comeon replayed through the robot speaker with a filter.
- Steps 6-7: blackout, breaker by the door, 2 endings.
- Voices needed (UZ only): p_comeon, p_sees. p_myvoice already exists.
