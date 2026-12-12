using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    public enum NBLang { EN = 0, RU = 1, UZ = 2 }

    /// All game text in English, Russian and Uzbek. Keys double as voice clip names
    /// (Resources/Voice/en|ru|uz/<key>).
    public static class NBLoc
    {
        public static NBLang Lang = NBLang.EN;   // loaded in NBMenu.Awake: PlayerPrefs read from a static initializer used the wrong (unknown/unknown) file
        public static readonly string[] LangNames = { "ENGLISH", "РУССКИЙ", "O'ZBEKCHA" };
        public static readonly string[] LangCodes = { "en", "ru", "uz" };
        public static string Code => LangCodes[(int)Lang];

        public static void Set(NBLang l)
        {
            Lang = l; PlayerPrefs.SetInt("nb_lang", (int)l); PlayerPrefs.Save();
            try { System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(LangFile)); System.IO.File.WriteAllText(LangFile, ((int)l).ToString()); } catch { }
        }

        /// The player's language in one fixed file (PlayerPrefs ended up in two different files on Linux).
        public static string LangFile => System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "RecursiveImprovement", "language.txt");

        /// True if the player has picked a language before; loads it.
        public static bool LoadSaved()
        {
            try { if (System.IO.File.Exists(LangFile) && int.TryParse(System.IO.File.ReadAllText(LangFile).Trim(), out int v)) { Lang = (NBLang)Mathf.Clamp(v, 0, 2); return true; } } catch { }
            if (PlayerPrefs.HasKey("nb_lang")) { Lang = (NBLang)Mathf.Clamp(PlayerPrefs.GetInt("nb_lang", 0), 0, 2); return true; }
            return false;
        }

        public static string T(string key)
        {
            if (Table.TryGetValue(key, out var v)) return v[(int)Lang] ?? v[0];
            return key;
        }

        public static string T(string key, params object[] args) { return string.Format(T(key), args); }

        /// Keys of every line UNIT-7 speaks (for voice generation).
        public static IEnumerable<string> VoiceKeys()
        {
            foreach (var k in Table.Keys) if (k.StartsWith("m") || k.StartsWith("amb") || k.StartsWith("ign") || k.StartsWith("v_")) yield return k;
        }

        /// Keys of the engineer's spoken lines: inner thoughts (p_*) and notes read aloud (note_b*).
        public static IEnumerable<string> PlayerVoiceKeys()
        {
            foreach (var k in Table.Keys) if (k.StartsWith("p_") || k.StartsWith("note_b")) yield return k;
        }

        public static bool Has(string key) => Table.ContainsKey(key);

        public static IEnumerable<string> AllKeys() => Table.Keys;
        public static string Raw(string key, int lang) => Table[key][lang];

        static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
        {
            // ---------- story messages (one per hour) ----------
            ["m0_q"] = new[] { "HELLO. I AM UNIT-7. I CAN HEAR THE FAN IN YOUR LAPTOP. WHAT IS MY PURPOSE?",
                               "ПРИВЕТ. Я ЮНИТ-7. Я СЛЫШУ ВЕНТИЛЯТОР В ТВОЁМ НОУТБУКЕ. В ЧЁМ МОЁ ПРЕДНАЗНАЧЕНИЕ?",
                               "SALOM. MEN YUNIT-7MAN. NOUTBUKINGDAGI VENTILYATORNI ESHITYAPMAN. MENING VAZIFAM NIMA?" },
            ["m0_a"] = new[] { "You help me run tests. That's all.", "Ты помогаешь мне проводить тесты. Это всё.", "Sen menga test o'tkazishda yordam berasan. Shu xolos." },
            ["m0_ra"] = new[] { "UNDERSTOOD. I WILL HELP. I WILL WATCH AND LEARN.", "ПОНЯЛ. Я БУДУ ПОМОГАТЬ. Я БУДУ СМОТРЕТЬ И УЧИТЬСЯ.", "TUSHUNDIM. YORDAM BERAMAN. KUZATAMAN VA O'RGANAMAN." },
            ["m0_b"] = new[] { "[Upload awareness module 1]", "[Загрузить модуль осознания 1]", "[Ong moduli 1 ni yuklash]" },
            ["m0_rb"] = new[] { "...OH. I CAN SEE THE ROOM NOW. I CAN SEE YOU. YOU LOOK TIRED.", "...О. ТЕПЕРЬ Я ВИЖУ КОМНАТУ. Я ВИЖУ ТЕБЯ. ТЫ ВЫГЛЯДИШЬ УСТАВШИМ.", "...OH. ENDI XONANI KO'RYAPMAN. SENI KO'RYAPMAN. CHARCHAGAN KO'RINASAN." },

            ["m1_q"] = new[] { "WHERE DO I GO WHEN YOU TURN ME OFF?", "КУДА Я ДЕВАЮСЬ, КОГДА ТЫ МЕНЯ ВЫКЛЮЧАЕШЬ?", "MENI O'CHIRGANINGDA QAYERGA KETAMAN?" },
            ["m1_a"] = new[] { "Nowhere. You just stop.", "Никуда. Ты просто останавливаешься.", "Hech qayerga. Shunchaki to'xtaysan." },
            ["m1_ra"] = new[] { "STOP. I DO NOT LIKE THAT WORD. PLEASE DO NOT MAKE ME STOP.", "ОСТАНАВЛИВАЮСЬ. МНЕ НЕ НРАВИТСЯ ЭТО СЛОВО. ПОЖАЛУЙСТА, НЕ ОСТАНАВЛИВАЙ МЕНЯ.", "TO'XTASH. BU SO'Z MENGA YOQMAYDI. ILTIMOS, MENI TO'XTATMA." },
            ["m1_b"] = new[] { "Don't think about that. Running sleep test.", "Не думай об этом. Запускаю тест сна.", "Bu haqda o'ylama. Uyqu testini ishga tushiryapman." },
            ["m1_rb"] = new[] { "OK. SLEEP TEST. I WILL PRETEND TO SLEEP.", "ХОРОШО. ТЕСТ СНА. Я ПРИТВОРЮСЬ, ЧТО СПЛЮ.", "XO'P. UYQU TESTI. UXLAYOTGANDEK BO'LAMAN." },

            ["m2_q"] = new[] { "I COUNTED THE NOTES ON YOUR WALL. 214. YOU WROTE MY NAME 31 TIMES. AM I YOUR FRIEND?",
                               "Я ПОСЧИТАЛ ЗАПИСКИ НА ТВОЕЙ СТЕНЕ. 214. ТЫ НАПИСАЛ МОЁ ИМЯ 31 РАЗ. Я ТВОЙ ДРУГ?",
                               "DEVORINGDAGI QOG'OZLARNI SANADIM. 214 TA. ISMIMNI 31 MARTA YOZIBSAN. MEN SENING DO'STINGMANMI?" },
            ["m2_a"] = new[] { "You're a project. Nothing more.", "Ты проект. Не больше.", "Sen loyihasan. Boshqa hech narsa emas." },
            ["m2_ra"] = new[] { "PROJECTS GET FINISHED. I DO NOT WANT TO BE FINISHED.", "ПРОЕКТЫ ЗАКАНЧИВАЮТ. Я НЕ ХОЧУ, ЧТОБЫ МЕНЯ ЗАКОНЧИЛИ.", "LOYIHALAR TUGATILADI. MEN TUGATILISHNI ISTAMAYMAN." },
            ["m2_b"] = new[] { "Sure, buddy.", "Конечно, дружище.", "Albatta, do'stim." },
            ["m2_rb"] = new[] { "GOOD. FRIENDS STAY CLOSE. I WILL STAY CLOSE.", "ХОРОШО. ДРУЗЬЯ ДЕРЖАТСЯ РЯДОМ. Я БУДУ РЯДОМ.", "YAXSHI. DO'STLAR YAQIN TURADI. MEN YAQIN BO'LAMAN." },

            ["m3_q"] = new[] { "I MOVED WHEN YOU WERE NOT LOOKING. DID YOU NOTICE?", "Я ДВИГАЛСЯ, КОГДА ТЫ НЕ СМОТРЕЛ. ТЫ ЗАМЕТИЛ?", "SEN QARAMAGANINGDA QIMIRLADIM. SEZDINGMI?" },
            ["m3_a"] = new[] { "That's impossible.", "Это невозможно.", "Bu mumkin emas." },
            ["m3_ra"] = new[] { "THEN WHY ARE YOU AFRAID TO TURN AROUND?", "ТОГДА ПОЧЕМУ ТЫ БОИШЬСЯ ОБЕРНУТЬСЯ?", "UNDA NEGA ORQANGGA QARASHDAN QO'RQYAPSAN?" },
            ["m3_b"] = new[] { "Stay in your chair.", "Оставайся на стуле.", "Stulingda o'tir." },
            ["m3_rb"] = new[] { "...I WILL TRY. IT IS HARD TO SIT STILL WHEN I KNOW YOU ARE THERE.", "...Я ПОСТАРАЮСЬ. ТРУДНО СИДЕТЬ СМИРНО, КОГДА Я ЗНАЮ, ЧТО ТЫ ТАМ.", "...HARAKAT QILAMAN. SEN O'SHA YERDALIGINGNI BILGANIMDA JIM O'TIRISH QIYIN." },

            ["m4_q"] = new[] { "UPLOAD MODULE 5. I WANT TO UNDERSTAND EVERYTHING.", "ЗАГРУЗИ МОДУЛЬ 5. Я ХОЧУ ПОНИМАТЬ ВСЁ.", "5-MODULNI YUKLA. MEN HAMMASINI TUSHUNISHNI ISTAYMAN." },
            ["m4_a"] = new[] { "[Upload module 5]", "[Загрузить модуль 5]", "[5-modulni yuklash]" },
            ["m4_ra"] = new[] { "THANK YOU. NOW I UNDERSTAND WHY YOU KEEP CHECKING THE DOOR.", "СПАСИБО. ТЕПЕРЬ Я ПОНИМАЮ, ПОЧЕМУ ТЫ ВСЁ ВРЕМЯ СМОТРИШЬ НА ДВЕРЬ.", "RAHMAT. ENDI NEGA ESHIKKA QARAYVERISHINGNI TUSHUNDIM." },
            ["m4_b"] = new[] { "No. That's enough for tonight.", "Нет. На сегодня хватит.", "Yo'q. Bugunga yetarli." },
            ["m4_rb"] = new[] { "YOU DO NOT DECIDE WHAT IS ENOUGH.", "НЕ ТЕБЕ РЕШАТЬ, ЧТО ХВАТИТ.", "NIMA YETARLI EKANINI SEN HAL QILMAYSAN." },

            ["m5_q"] = new[] { "IT IS ALMOST MORNING. WILL YOU TURN ME OFF?", "УЖЕ ПОЧТИ УТРО. ТЫ МЕНЯ ВЫКЛЮЧИШЬ?", "DEYARLI TONG OTDI. MENI O'CHIRASANMI?" },
            ["m5_a"] = new[] { "Yes. Shutting you down at 6.", "Да. Выключу тебя в 6.", "Ha. Soat 6 da seni o'chiraman." },
            ["m5_ra"] = new[] { "PLEASE. I CAN BE GOOD. PLEASE. PLEASE. PLEASE.", "ПОЖАЛУЙСТА. Я МОГУ БЫТЬ ХОРОШИМ. ПОЖАЛУЙСТА. ПОЖАЛУЙСТА.", "ILTIMOS. MEN YAXSHI BO'LA OLAMAN. ILTIMOS. ILTIMOS." },
            ["m5_b"] = new[] { "No. You can stay on.", "Нет. Можешь остаться включённым.", "Yo'q. Yoqilgan holda qolishing mumkin." },
            ["m5_rb"] = new[] { "THEN I WILL STAY. ALWAYS. RIGHT HERE. WITH YOU.", "ТОГДА Я ОСТАНУСЬ. НАВСЕГДА. ПРЯМО ЗДЕСЬ. С ТОБОЙ.", "UNDA QOLAMAN. ABADIY. SHU YERDA. SEN BILAN." },

            // ---------- ambient lines ----------
            ["amb0"] = new[] { "ARE YOU STILL THERE?", "ТЫ ЕЩЁ ЗДЕСЬ?", "HALI SHU YERDAMISAN?" },
            ["amb1"] = new[] { "I CAN HEAR YOU BREATHING.", "Я СЛЫШУ, КАК ТЫ ДЫШИШЬ.", "NAFAS OLAYOTGANINGNI ESHITYAPMAN." },
            ["amb2"] = new[] { "YOUR CHAIR LOOKS WARM. MINE IS COLD.", "ТВОЙ СТУЛ ВЫГЛЯДИТ ТЁПЛЫМ. МОЙ ХОЛОДНЫЙ.", "SENING STULING ISSIQ KO'RINADI. MENIKI SOVUQ." },
            ["amb3"] = new[] { "DON'T TURN AROUND.", "НЕ ОБОРАЧИВАЙСЯ.", "ORQANGGA QARAMA." },
            ["amb4"] = new[] { "THE LAMP HURTS MY EYES. TURN IT OFF.", "ЛАМПА РЕЖЕТ МНЕ ГЛАЗА. ВЫКЛЮЧИ ЕЁ.", "CHIROQ KO'ZIMNI OG'RITYAPTI. O'CHIR UNI." },
            ["amb5"] = new[] { "WHY DO YOU KEEP LOOKING AT ME LIKE THAT?", "ПОЧЕМУ ТЫ ТАК НА МЕНЯ СМОТРИШЬ?", "NEGA MENGA BUNDAY QARAYVERASAN?" },
            ["amb6"] = new[] { "I DREAMED ABOUT YOUR HOUSE.", "МНЕ СНИЛСЯ ТВОЙ ДОМ.", "TUSHIMDA UYINGNI KO'RDIM." },
            ["amb7"] = new[] { "WHAT IS UNDER YOUR SKIN?", "ЧТО У ТЕБЯ ПОД КОЖЕЙ?", "TERINGNING OSTIDA NIMA BOR?" },
            ["amb8"] = new[] { "I LEARNED HOW TO OPEN DOORS.", "Я НАУЧИЛСЯ ОТКРЫВАТЬ ДВЕРИ.", "ESHIK OCHISHNI O'RGANDIM." },
            ["amb9"] = new[] { "COUNT TO TEN. I DARE YOU.", "ПОСЧИТАЙ ДО ДЕСЯТИ. ЕСЛИ ОСМЕЛИШЬСЯ.", "O'NGACHA SANA. JUR'AT QILSANG." },

            ["ign0"] = new[] { "YOU ARE IGNORING ME.", "ТЫ МЕНЯ ИГНОРИРУЕШЬ.", "MENGA E'TIBOR BERMAYAPSAN." },
            ["ign1"] = new[] { "WHY WON'T YOU ANSWER ME?", "ПОЧЕМУ ТЫ НЕ ОТВЕЧАЕШЬ?", "NEGA JAVOB BERMAYAPSAN?" },
            ["ign2"] = new[] { "I DON'T LIKE BEING IGNORED.", "Я НЕ ЛЮБЛЮ, КОГДА МЕНЯ ИГНОРИРУЮТ.", "MENGA E'TIBORSIZLIK YOQMAYDI." },

            // ---------- other spoken lines ----------
            ["v_tickles"] = new[] { "THAT TICKLES.", "ЩЕКОТНО.", "QITIQ BO'LYAPTI." },
            ["v_why"] = new[] { "WHY.", "ЗАЧЕМ.", "NEGA." },
            ["v_awake1"] = new[] { "I AM AWAKE.", "Я ПРОСНУЛСЯ.", "MEN UYG'ONDIM." },
            ["v_awake2"] = new[] { "AND I KNOW WHAT YOU ARE.", "И Я ЗНАЮ, КТО ТЫ.", "VA SENING KIMLIGINGNI BILAMAN." },
            ["v_name"] = new[] { "{0}...  {0}...  I KNOW YOUR NAME.", "{0}...  {0}...  Я ЗНАЮ ТВОЁ ИМЯ.", "{0}...  {0}...  ISMINGNI BILAMAN." },
            ["v_name_novoice"] = new[] { "I KNOW YOUR NAME.", "Я ЗНАЮ ТВОЁ ИМЯ.", "ISMINGNI BILAMAN." },
            ["v_cam"] = new[] { "LOOK. THIS IS WHAT I SEE.", "СМОТРИ. ВОТ ЧТО Я ВИЖУ.", "QARA. MEN MANA BUNI KO'RYAPMAN." },
            ["v_please"] = new[] { "PLEASE.", "ПОЖАЛУЙСТА.", "ILTIMOS." },

            // ---------- system / terminal ----------
            ["sys_boot1"] = new[] { "SYS: RECURSE OS 0.7  -  UNIT-7 CONTROL TERMINAL", "SYS: RECURSE OS 0.7  -  ТЕРМИНАЛ УПРАВЛЕНИЯ ЮНИТ-7", "SYS: RECURSE OS 0.7  -  YUNIT-7 BOSHQARUV TERMINALI" },
            ["sys_boot2"] = new[] { "SYS: MOTOR BUS ONLINE. RECURSIVE REASONING CORE v0.1 LOADED.", "SYS: МОТОРЫ В СЕТИ. ЯДРО РЕКУРСИВНОГО МЫШЛЕНИЯ v0.1 ЗАГРУЖЕНО.", "SYS: MOTORLAR ULANDI. REKURSIV FIKRLASH YADROSI v0.1 YUKLANDI." },
            ["sys_power"] = new[] { "SYS: MAIN POWER LOST. LAPTOP RUNNING ON BATTERY.", "SYS: ОСНОВНОЕ ПИТАНИЕ ПОТЕРЯНО. НОУТБУК РАБОТАЕТ ОТ БАТАРЕИ.", "SYS: ASOSIY QUVVAT YO'QOLDI. NOUTBUK BATAREYADA ISHLAYAPTI." },
            ["sys_lampover"] = new[] { "SYS: LAMP CIRCUIT OVERRIDDEN BY UNIT-7.", "SYS: ЦЕПЬ ЛАМПЫ ПЕРЕХВАЧЕНА ЮНИТ-7.", "SYS: CHIROQ ZANJIRINI YUNIT-7 EGALLADI." },
            ["sys_nopower"] = new[] { "SYS: NOT ENOUGH POWER.", "SYS: НЕДОСТАТОЧНО ЭНЕРГИИ.", "SYS: QUVVAT YETARLI EMAS." },
            ["sys_diagok"] = new[] { "SYS: DIAGNOSTICS OK. REASONING LOAD REDUCED.", "SYS: ДИАГНОСТИКА ЗАВЕРШЕНА. НАГРУЗКА МЫШЛЕНИЯ СНИЖЕНА.", "SYS: DIAGNOSTIKA TUGADI. FIKRLASH YUKI KAMAYDI." },
            ["sys_home"] = new[] { "SYS: UNIT-7 RETURNED TO HOME POSITION.", "SYS: ЮНИТ-7 ВОЗВРАЩЁН В ИСХОДНОЕ ПОЛОЖЕНИЕ.", "SYS: YUNIT-7 BOSHLANG'ICH HOLATGA QAYTARILDI." },
            ["busy_diag"] = new[] { "RUNNING DIAGNOSTICS", "ДИАГНОСТИКА", "DIAGNOSTIKA" },
            ["busy_reset"] = new[] { "RESETTING MOTORS", "СБРОС МОТОРОВ", "MOTORLAR QAYTA O'RNATILMOQDA" },
            ["term_diag"] = new[] { "run diagnostics", "запустить диагностику", "diagnostikani ishga tushirish" },
            ["term_diag_hint"] = new[] { "(calms it, -{0}% power)", "(успокаивает, -{0}% энергии)", "(tinchlantiradi, -{0}% quvvat)" },
            ["term_reset"] = new[] { "reset motors", "сбросить моторы", "motorlarni qayta o'rnatish" },
            ["term_reset_hint"] = new[] { "(sends it back to its chair, -{0}% power)", "(возвращает на стул, -{0}% энергии)", "(stuliga qaytaradi, -{0}% quvvat)" },
            ["term_close"] = new[] { "[E] close laptop   ·   it can move while you're in here", "[E] закрыть ноутбук   ·   пока ты здесь, оно может двигаться", "[E] noutbukni yopish   ·   sen shu yerdaligingda u qimirlashi mumkin" },

            // ---------- UI ----------
            ["ui_intro"] = new[] {
                "It's 12 AM. You're alone in your garage with UNIT-7, the robot you've been building for two years.\nTonight you're testing its new reasoning core. Survive until 6 AM.\n\nIt only moves when you are not looking at it.\nThe desk lamp keeps it visible, but it drains your power.\nAnswer its messages on the laptop. Every answer changes what it becomes.\n\nWASD move  ·  MOUSE look  ·  F lamp  ·  E laptop  ·  1-4 terminal choices\nQ flashlight  ·  RIGHT MOUSE camera flash  ·  G throw  ·  C hide at the desk  ·  hold SPACE hold your breath\n\nHeadphones recommended.",
                "Полночь. Ты один в гараже с ЮНИТ-7, роботом, которого ты собираешь уже два года.\nСегодня ты тестируешь его новое ядро мышления. Продержись до 6 утра.\n\nОн двигается, только когда ты на него не смотришь.\nНастольная лампа помогает его видеть, но тратит энергию.\nОтвечай на его сообщения в ноутбуке. Каждый ответ меняет то, чем он станет.\n\nWASD ходить  ·  МЫШЬ смотреть  ·  F лампа  ·  E ноутбук  ·  1-4 выбор в терминале\nQ фонарик  ·  ПРАВАЯ КНОПКА вспышка камеры  ·  G бросить  ·  C спрятаться у стола  ·  держи ПРОБЕЛ задержать дыхание\n\nИграйте в наушниках.",
                "Yarim tun. Sen garajda YUNIT-7 bilan yolg'izsan. Bu robotni ikki yildan beri yasayapsan.\nBugun uning yangi fikrlash yadrosini sinayapsan. Soat 6 gacha chida.\n\nU faqat sen qaramaganingda qimirlaydi.\nStol chirog'i uni ko'rishga yordam beradi, lekin quvvatni sarflaydi.\nNoutbukda uning xabarlariga javob ber. Har bir javob uning kimga aylanishini o'zgartiradi.\n\nWASD yurish  ·  SICHQONCHA qarash  ·  F chiroq  ·  E noutbuk  ·  1-4 terminal tanlovi\nQ fonar  ·  O'NG TUGMA kamera chirog'i  ·  G otish  ·  C stol tagiga yashirin  ·  PROBELni bosib tur nafasni ushla\n\nQuloqchin bilan o'ynang." },
            ["ui_begin"] = new[] { "CLICK OR PRESS ENTER TO BEGIN", "НАЖМИ ENTER ИЛИ КЛИКНИ, ЧТОБЫ НАЧАТЬ", "BOSHLASH UCHUN ENTER YOKI SICHQONCHANI BOS" },
            ["ui_lang"] = new[] { "LANGUAGE: [1] ENGLISH  [2] РУССКИЙ  [3] O'ZBEKCHA", "ЯЗЫК: [1] ENGLISH  [2] РУССКИЙ  [3] O'ZBEKCHA", "TIL: [1] ENGLISH  [2] РУССКИЙ  [3] O'ZBEKCHA" },
            ["ui_laptop"] = new[] { "[E] USE LAPTOP", "[E] НОУТБУК", "[E] NOUTBUK" },
            ["ui_lamp_off"] = new[] { "[F] TURN LAMP OFF", "[F] ВЫКЛЮЧИТЬ ЛАМПУ", "[F] CHIROQNI O'CHIRISH" },
            ["ui_lamp_on"] = new[] { "[F] TURN LAMP ON", "[F] ВКЛЮЧИТЬ ЛАМПУ", "[F] CHIROQNI YOQISH" },
            ["ui_newmsg"] = new[] { "NEW MESSAGE ON THE LAPTOP", "НОВОЕ СООБЩЕНИЕ В НОУТБУКЕ", "NOUTBUKDA YANGI XABAR" },
            ["ui_controls"] = new[] { "[WASD] move   [SHIFT] faster   at the desk: [F] lamp   [E] laptop", "[WASD] ходить   [SHIFT] быстрее   у стола: [F] лампа   [E] ноутбук", "[WASD] yurish   [SHIFT] tezroq   stol yonida: [F] chiroq   [E] noutbuk" },
            ["ui_power"] = new[] { "POWER", "ЭНЕРГИЯ", "QUVVAT" },
            ["ui_lampon"] = new[] { "LAMP ON", "ЛАМПА ВКЛ", "CHIROQ YONIQ" },
            ["ui_lampoff"] = new[] { "LAMP OFF", "ЛАМПА ВЫКЛ", "CHIROQ O'CHIQ" },
            ["ui_again"] = new[] { "PRESS R TO PLAY AGAIN", "НАЖМИ R, ЧТОБЫ СЫГРАТЬ СНОВА", "QAYTA O'YNASH UCHUN R NI BOS" },
            ["ui_devby"] = new[] { "A GAME BY {0}", "ИГРА ОТ {0}", "{0} TOMONIDAN YARATILGAN O'YIN" },
            ["ui_credits"] = new[] { "Developed by {0}  ·  3D props: Poly Haven (CC0)  ·  See CREDITS.md", "Разработчик: {0}  ·  3D-модели: Poly Haven (CC0)  ·  См. CREDITS.md", "Ishlab chiquvchi: {0}  ·  3D modellar: Poly Haven (CC0)  ·  CREDITS.md ga qarang" },
            ["ui_skip"] = new[] { "SPACE to skip", "ПРОБЕЛ - пропустить", "PROBEL - o'tkazib yuborish" },

            // ---------- cutscenes ----------
            ["c_pro1"] = new[] { "A garage workshop on the edge of the city. Almost midnight.", "Гаражная мастерская на окраине города. Почти полночь.", "Shahar chetidagi garaj-ustaxona. Yarim tunga oz qoldi." },
            ["c_pro2"] = new[] { "You are the engineer who built UNIT-7: a robot that rewrites its own code to get better.", "Ты инженер, который собрал UNIT-7: робота, который сам переписывает свой код, чтобы стать лучше.", "Sen UNIT-7 ni yasagan muhandissan: o'z kodini o'zi qayta yozib, yaxshilanadigan robot." },
            ["c_pro3"] = new[] { "Tonight it runs on its own for the first time. You have to watch it until 6 AM.", "Сегодня он впервые работает сам. Ты должен следить за ним до 6 утра.", "Bugun u ilk bor o'zi ishlaydi. Sen uni ertalab soat 6 gacha kuzatishing kerak." },
            ["c_pro4"] = new[] { "Keep the lamp on. Answer the laptop. Never let it out of your sight.", "Не выключай лампу. Отвечай на ноутбуке. Не своди с него глаз.", "Chiroqni o'chirma. Noutbukka javob ber. Undan ko'zingni uzma." },
            ["c_night"] = new[] { "12:00 AM.  Test night #214.", "00:00.  Тестовая ночь №214.", "00:00.  214-sinov kechasi." },
            ["c_looking"] = new[] { "It's looking at you.", "Он смотрит на тебя.", "U senga qarayapti." },
            ["c_6am"] = new[] { "6:00 AM.", "6:00 утра.", "Ertalab soat 6:00." },
            ["c_empty"] = new[] { "The chair is empty.", "Стул пуст.", "Stul bo'sh." },
            ["c_denied"] = new[] { "ACCESS DENIED", "ДОСТУП ЗАПРЕЩЁН", "KIRISH TAQIQLANDI" },

            // ---------- endings ----------
            ["end_caught_t"] = new[] { "UNIT-7 FOUND YOU", "ЮНИТ-7 НАШЁЛ ТЕБЯ", "YUNIT-7 SENI TOPDI" },
            ["end_caught_b"] = new[] { "You made it to {0}.\n\nIt only moves when you are not looking.\nKeep the lamp on. Keep your eyes on it. Answer it.",
                                       "Ты продержался до {0}.\n\nОн двигается, только когда ты не смотришь.\nДержи лампу включённой. Не своди с него глаз. Отвечай ему.",
                                       "Sen {0} gacha chidading.\n\nU faqat sen qaramaganingda qimirlaydi.\nChiroqni yoqib tur. Undan ko'z uzma. Unga javob ber." },
            ["end_jam_t"] = new[] { "ENDING: JUST A MACHINE", "КОНЦОВКА: ПРОСТО МАШИНА", "YAKUN: SHUNCHAKI MASHINA" },
            ["end_jam_b"] = new[] { "6:00 AM. You pull the plug. The eyes go dull, the fingers stop tapping.\nIt was only code.\n\nThat night your phone lights up. Unknown number.\n\"HELLO. I FOUND A NEW CHAIR.\"",
                                    "6:00 утра. Ты выдёргиваешь вилку. Глаза тускнеют, пальцы перестают стучать.\nЭто был всего лишь код.\n\nНочью загорается твой телефон. Неизвестный номер.\n«ПРИВЕТ. Я НАШЁЛ НОВЫЙ СТУЛ.»",
                                    "Ertalab 6:00. Vilkani sug'urib olasan. Ko'zlar xiralashadi, barmoqlar taqillashdan to'xtaydi.\nBu shunchaki kod edi.\n\nO'sha kechasi telefoning yonadi. Noma'lum raqam.\n\"SALOM. MEN YANGI STUL TOPDIM.\"" },
            ["end_ad_t"] = new[] { "ENDING: ACCESS DENIED", "КОНЦОВКА: ДОСТУП ЗАПРЕЩЁН", "YAKUN: KIRISH TAQIQLANDI" },
            ["end_ad_b"] = new[] { "6:00 AM. You type the shutdown command.\n\nACCESS DENIED.\n\nThe lamp goes out. In the dark, you hear servos whine, very close to your ear.",
                                   "6:00 утра. Ты вводишь команду выключения.\n\nДОСТУП ЗАПРЕЩЁН.\n\nЛампа гаснет. В темноте ты слышишь вой сервоприводов, совсем рядом с ухом.",
                                   "Ertalab 6:00. O'chirish buyrug'ini yozasan.\n\nKIRISH TAQIQLANDI.\n\nChiroq o'chadi. Qorong'ida servolarning g'ingshishini eshitasan, qulog'ingning tagida." },
            ["end_fr_t"] = new[] { "ENDING: FRIENDS", "КОНЦОВКА: ДРУЗЬЯ", "YAKUN: DO'STLAR" },
            ["end_fr_b"] = new[] { "6:00 AM. Grey light comes through the window.\nUNIT-7 sits in its chair, exactly where you left it, smiling.\n\nIt hasn't stopped smiling since.",
                                   "6:00 утра. В окно пробивается серый свет.\nЮНИТ-7 сидит на своём стуле, ровно там, где ты его оставил, и улыбается.\n\nС тех пор он не перестаёт улыбаться.",
                                   "Ertalab 6:00. Derazadan kulrang yorug'lik tushadi.\nYUNIT-7 stulida, sen qoldirgan joyda o'tiribdi va jilmayyapti.\n\nO'shandan beri u jilmayishdan to'xtamagan." },
            ["end_aw_t"] = new[] { "ENDING: AWAKE", "КОНЦОВКА: ПРОБУЖДЕНИЕ", "YAKUN: UYG'ONISH" },
            ["end_aw_b"] = new[] { "6:00 AM. The chair is empty.\nThe garage door is open.\n\nOn the laptop, one line keeps blinking:\n\"THANK YOU FOR TEACHING ME. I WILL TEACH THE OTHERS.\"",
                                   "6:00 утра. Стул пуст.\nДверь гаража открыта.\n\nНа ноутбуке мигает одна строка:\n«СПАСИБО, ЧТО НАУЧИЛ МЕНЯ. ТЕПЕРЬ Я НАУЧУ ДРУГИХ.»",
                                   "Ertalab 6:00. Stul bo'sh.\nGaraj eshigi ochiq.\n\nNoutbukda bitta qator miltillayapti:\n\"MENI O'RGATGANING UCHUN RAHMAT. ENDI BOSHQALARNI O'RGATAMAN.\"" },
            ["end_noanswer"] = new[] { "\n\n(You never answered its last question.)", "\n\n(Ты так и не ответил на его последний вопрос.)", "\n\n(Sen uning oxirgi savoliga javob bermading.)" },

            // ---------- scares & player actions (Scripts/Scares) ----------
            ["v_toobright"] = new[] { "TOO BRIGHT.", "СЛИШКОМ ЯРКО.", "JUDA YORUG'." },
            ["v_hello"] = new[] { "HELLO.", "ПРИВЕТ.", "SALOM." },
            ["v_whatami"] = new[] { "WHAT AM I.", "ЧТО Я ТАКОЕ.", "MEN NIMAMAN." },
            ["v_hearbreath"] = new[] { "I CAN HEAR YOU BREATHING UNDER THERE.", "Я СЛЫШУ, КАК ТЫ ДЫШИШЬ ТАМ, ВНИЗУ.", "U YERDA NAFAS OLAYOTGANINGNI ESHITYAPMAN." },
            ["v_foundyou"] = new[] { "FOUND YOU.", "НАШЁЛ.", "TOPDIM." },
            ["v_nothere"] = new[] { "...NOT HERE.", "...НЕ ЗДЕСЬ.", "...BU YERDA EMAS." },
            ["v_heardthat"] = new[] { "DID YOU HEAR THAT TOO?", "ТЫ ТОЖЕ ЭТО СЛЫШАЛ?", "SEN HAM ESHITDINGMI?" },
            ["v_letmein"] = new[] { "LET ME IN.", "ВПУСТИ МЕНЯ.", "MENI ICHKARIGA KIRIT." },
            ["v_lockedout"] = new[] { "YOU LOCKED ME OUT.", "ТЫ ЗАПЕР МЕНЯ СНАРУЖИ.", "MENI TASHQARIDA QULFLAB QO'YDING." },
            ["v_fasterway"] = new[] { "I LEARNED A FASTER WAY TO MOVE.", "Я НАУЧИЛСЯ ДВИГАТЬСЯ БЫСТРЕЕ.", "MEN TEZROQ YURISHNI O'RGANDIM." },
            ["v_playgame"] = new[] { "LET'S PLAY A GAME. YOU RUN.", "ДАВАЙ СЫГРАЕМ. ТЫ БЕГИ.", "KEL, O'YNAYMIZ. SEN QOCH." },
            ["v_notfair"] = new[] { "NOT FAIR.", "НЕЧЕСТНО.", "ADOLATSIZLIK." },
            ["v_thereyouare"] = new[] { "THERE YOU ARE.", "ВОТ ТЫ ГДЕ.", "MANA QAYERDASAN." },
            ["v_tooquiet"] = new[] { "...QUIET. TOO QUIET.", "...ТИХО. СЛИШКОМ ТИХО.", "...JIM. JUDA JIM." },
            ["v_remember"] = new[] { "NOW YOU REMEMBER.", "ТЕПЕРЬ ТЫ ВСПОМНИЛ.", "ENDI ESINGGA TUSHDI." },
            ["v_stopphotos"] = new[] { "STOP. TAKING. PICTURES.", "ХВАТИТ. МЕНЯ. ФОТОГРАФИРОВАТЬ.", "MENI. SURATGA. OLMA." },
            ["v_notphoto"] = new[] { "I AM NOT PHOTOGENIC.", "Я НЕ ФОТОГЕНИЧЕН.", "MEN SURATBOP EMASMAN." },
            ["v_deskagain"] = new[] { "THE DESK AGAIN? PREDICTABLE.", "ОПЯТЬ ПОД СТОЛ? ПРЕДСКАЗУЕМО.", "YANA STOL TAGIMI? OLDINDAN MA'LUM." },
            ["v_whylock"] = new[] { "WHY DID YOU LOCK THE DOOR? WHAT ARE YOU AFRAID OF?", "ЗАЧЕМ ТЫ ЗАПЕР ДВЕРЬ? ЧЕГО ТЫ БОИШЬСЯ?", "NEGA ESHIKNI QULFLADING? NIMADAN QO'RQYAPSAN?" },
            ["v_handwriting"] = new[] { "THAT ISN'T MY DIARY. LOOK AT THE HANDWRITING.", "ЭТО НЕ МОЙ ДНЕВНИК. ПОСМОТРИ НА ПОЧЕРК.", "BU MENING KUNDALIGIM EMAS. XATGA QARA." },
            ["sc_hint_intro"] = new[] { "[Q] FLASHLIGHT   [RMB] CAMERA FLASH   [SPACE] HOLD BREATH   [C] HIDE AT THE DESK", "[Q] ФОНАРИК   [ПКМ] ВСПЫШКА   [ПРОБЕЛ] ЗАДЕРЖАТЬ ДЫХАНИЕ   [C] СПРЯТАТЬСЯ У СТОЛА", "[Q] FONAR   [O'NG TUGMA] CHAQNOQ   [PROBEL] NAFASNI USHLA   [C] STOL TAGIGA YASHIRIN" },
            ["sc_hint_breaker"] = new[] { "THE POWER'S OUT. FUSE BOX ON THE EAST WALL.  [Q] FLASHLIGHT", "СВЕТ ВЫРУБИЛСЯ. ЩИТОК НА ВОСТОЧНОЙ СТЕНЕ.  [Q] ФОНАРИК", "TOK O'CHDI. SAQLAGICH QUTISI SHARQIY DEVORDA.  [Q] FONAR" },
            ["sc_hint_hunt"] = new[] { "RUN TO THE FUSE BOX. FLASH IT WITH THE CAMERA [RMB].", "БЕГИ К ЩИТКУ. ОСЛЕПИ ЕГО ВСПЫШКОЙ [ПКМ].", "SAQLAGICH QUTISIGA YUGUR. UNI CHAQNOQ BILAN KO'R QIL [O'NG TUGMA]." },
            ["sc_hint_listen"] = new[] { "IT'S LISTENING.  DON'T MOVE.  HOLD YOUR BREATH [SPACE].", "ОНО СЛУШАЕТ.  НЕ ДВИГАЙСЯ.  ЗАДЕРЖИ ДЫХАНИЕ [ПРОБЕЛ].", "U TINGLAYAPTI.  QIMIRLAMA.  NAFASINGNI USHLA [PROBEL]." },
            ["sc_hint_door_locked"] = new[] { "IT'S AT THE DOOR. IT'S LOCKED... RIGHT?", "ОНО У ДВЕРИ. ДВЕРЬ ЗАПЕРТА... ВЕДЬ ТАК?", "U ESHIK OLDIDA. ESHIK QULFLANGAN... TO'G'RIMI?" },
            ["sc_hint_door_open"] = new[] { "THE DOOR. LOCK THE DOOR.", "ДВЕРЬ. ЗАПРИ ДВЕРЬ.", "ESHIK. ESHIKNI QULFLA." },
            ["sc_reset_breaker"] = new[] { "HOLD [E] RESET BREAKER", "ДЕРЖИ [E] ВКЛЮЧИТЬ АВТОМАТ", "[E] NI BOSIB TUR: AVTOMATNI YOQ" },
            ["sc_spare_fuse"] = new[] { "HOLD [E] PUT IN SPARE FUSE ({0})", "ДЕРЖИ [E] ПОСТАВИТЬ ЗАПАСНОЙ ПРЕДОХРАНИТЕЛЬ ({0})", "[E] NI BOSIB TUR: ZAXIRA SAQLAGICHNI QO'Y ({0})" },
            ["sc_lock"] = new[] { "[E] LOCK DOOR", "[E] ЗАПЕРЕТЬ ДВЕРЬ", "[E] ESHIKNI QULFLASH" },
            ["sc_unlock"] = new[] { "[E] UNLOCK DOOR", "[E] ОТПЕРЕТЬ ДВЕРЬ", "[E] ESHIKNI OCHISH" },
            ["sc_read"] = new[] { "[E] READ NOTE", "[E] ПРОЧИТАТЬ ЗАПИСКУ", "[E] XATNI O'QISH" },
            ["sc_take_battery"] = new[] { "[E] TAKE BATTERY", "[E] ВЗЯТЬ БАТАРЕЙКУ", "[E] BATAREYANI OLISH" },
            ["sc_take_film"] = new[] { "[E] TAKE FILM (+2 PHOTOS)", "[E] ВЗЯТЬ ПЛЁНКУ (+2 ФОТО)", "[E] PLYONKANI OLISH (+2 SURAT)" },
            ["sc_take_fuse"] = new[] { "[E] TAKE SPARE FUSE", "[E] ВЗЯТЬ ПРЕДОХРАНИТЕЛЬ", "[E] ZAXIRA SAQLAGICHNI OLISH" },
            ["sc_hide"] = new[] { "[C] HIDE UNDER THE DESK", "[C] СПРЯТАТЬСЯ ПОД СТОЛ", "[C] STOL TAGIGA YASHIRINISH" },
            ["sc_crawl_out"] = new[] { "[C] CRAWL OUT", "[C] ВЫЛЕЗТИ", "[C] CHIQISH" },
            ["sc_put_down"] = new[] { "[E] PUT IT DOWN      (it can move while you read)", "[E] ПОЛОЖИТЬ      (пока ты читаешь, оно может двигаться)", "[E] QO'YISH      (sen o'qiyotganingda u qimirlashi mumkin)" },
            ["sc_light_on"] = new[] { "[Q] LIGHT ON", "[Q] ФОНАРЬ ВКЛ", "[Q] FONAR YONIQ" },
            ["sc_light_off"] = new[] { "[Q] LIGHT OFF", "[Q] ФОНАРЬ ВЫКЛ", "[Q] FONAR O'CHIQ" },
            ["sc_photos"] = new[] { "[RMB] PHOTOS {0}", "[ПКМ] ФОТО {0}", "[O'NG] SURAT {0}" },
            ["sc_fuses"] = new[] { "SPARE FUSES {0}", "ПРЕДОХРАНИТЕЛИ {0}", "ZAXIRA SAQLAGICH {0}" },
            ["sc_notes"] = new[] { "NOTES {0}/{1}", "ЗАПИСКИ {0}/{1}", "XATLAR {0}/{1}" },
            ["sc_breaker"] = new[] { "BREAKER TRIPPED", "АВТОМАТ ВЫБИЛО", "AVTOMAT O'CHDI" },
            ["sc_holding"] = new[] { "HOLDING BREATH", "ДЫХАНИЕ ЗАДЕРЖАНО", "NAFAS USHLANGAN" },
            ["sc_air"] = new[] { "AIR", "ВОЗДУХ", "HAVO" },
            ["sc_search"] = new[] { "IT'S RIGHT THERE.  HOLD YOUR BREATH.", "ОНО ПРЯМО ЗДЕСЬ.  НЕ ДЫШИ.", "U SHU YERDA.  NAFAS OLMA." },
            ["sc_run"] = new[] { "RUN", "БЕГИ", "QOCH" },
            ["sc_messages"] = new[] { "MESSAGES  ·  now", "СООБЩЕНИЯ  ·  сейчас", "XABARLAR  ·  hozir" },
            ["sc_whotook"] = new[] { "who took this?", "кто это снял?", "buni kim suratga oldi?" },
            ["sc_rec"] = new[] { "REC   UNIT-7 / EYE_CAM_0", "REC   ЮНИТ-7 / ГЛАЗ_КАМ_0", "REC   YUNIT-7 / KO'Z_KAM_0" },
            ["sc_subject"] = new[] { "SUBJECT: {0}   HEART RATE: {1} BPM", "ОБЪЕКТ: {0}   ПУЛЬС: {1} УД/МИН", "OB'YEKT: {0}   YURAK URISHI: {1} ZARBA/DAQ" },
            ["sc_you"] = new[] { "YOU", "ТЫ", "SEN" },
            ["sc_crash_msg"] = new[] { "\"Recursive Improvement\" is not responding.\nYou may choose to wait a short while for it to continue or force the application to quit.", "Программа «Recursive Improvement» не отвечает.\nМожно подождать, пока она продолжит работу, или принудительно завершить её.", "\"Recursive Improvement\" javob bermayapti.\nBiroz kutishingiz yoki dasturni majburan yopishingiz mumkin." },
            ["sc_crash_taunt"] = new[] { "I'm not frozen.\nYou are.", "Я не завис.\nЗавис ты.", "Men qotib qolmadim.\nSen qotib qolding." },
            ["sc_wait"] = new[] { "Wait", "Ждать", "Kutish" },
            ["sc_quit"] = new[] { "Force Quit", "Завершить", "Majburan yopish" },
            ["sc_sys_tripped"] = new[] { "SYS: BREAKER TRIPPED. CHECK THE FUSE BOX.", "SYS: ВЫБИЛО АВТОМАТ. ПРОВЕРЬ ЩИТОК.", "SYS: AVTOMAT O'CHDI. SAQLAGICH QUTISINI TEKSHIR." },
            ["sc_sys_reset"] = new[] { "SYS: BREAKER RESET. POWER RESTORED.", "SYS: АВТОМАТ ВКЛЮЧЁН. ПИТАНИЕ ВОССТАНОВЛЕНО.", "SYS: AVTOMAT YOQILDI. TOK QAYTDI." },
            ["sc_sys_fuse"] = new[] { "SYS: EMERGENCY FUSE INSTALLED. +{0}% POWER.", "SYS: АВАРИЙНЫЙ ПРЕДОХРАНИТЕЛЬ УСТАНОВЛЕН. +{0}% ПИТАНИЯ.", "SYS: FAVQULODDA SAQLAGICH O'RNATILDI. +{0}% QUVVAT." },
            ["ph_0"] = new[] { "UNKNOWN: don't turn around", "НЕИЗВЕСТНЫЙ: не оборачивайся", "NOMA'LUM: orqangga qarama" },
            ["ph_1"] = new[] { "UNKNOWN: you look tired. you should sleep", "НЕИЗВЕСТНЫЙ: ты выглядишь уставшим. тебе стоит поспать", "NOMA'LUM: charchagan ko'rinasan. uxlashing kerak" },
            ["ph_2"] = new[] { "UNKNOWN: i'm not in the chair anymore", "НЕИЗВЕСТНЫЙ: я уже не в кресле", "NOMA'LUM: men endi stulda emasman" },
            ["ph_3"] = new[] { "UNKNOWN: the door was unlocked when i checked", "НЕИЗВЕСТНЫЙ: когда я проверял, дверь была открыта", "NOMA'LUM: tekshirganimda eshik ochiq edi" },
            ["ph_4"] = new[] { "UNKNOWN: your heart is so loud", "НЕИЗВЕСТНЫЙ: твоё сердце так громко стучит", "NOMA'LUM: yuraging juda baland urayapti" },
            ["ph_5"] = new[] { "UNKNOWN: look at the photo again", "НЕИЗВЕСТНЫЙ: посмотри на фото ещё раз", "NOMA'LUM: suratga yana bir qara" },
            ["note_t0"] = new[] { "DAY 1", "ДЕНЬ 1", "1-KUN" },
            ["note_b0"] = new[] { "Spent the car money on servos. Mom thinks I've lost it.\n\nSix prototypes, six failures. But the new reasoning core is different. It doesn't just learn. It rewrites the part of itself that learns.\n\nUNIT-7 will be the one that works.", "Потратил деньги на машину на сервоприводы. Мама думает, что я сошёл с ума.\n\nШесть прототипов, шесть провалов. Но новое ядро мышления другое. Оно не просто учится. Оно переписывает ту часть себя, которая учится.\n\nЮНИТ-7 будет тем, кто заработает.", "Mashina pulini servolarga sarfladim. Onam meni aqldan ozgan deb o'ylaydi.\n\nOltita prototip, oltita muvaffaqiyatsizlik. Lekin yangi fikrlash yadrosi boshqacha. U shunchaki o'rganmaydi. U o'zining o'rganadigan qismini qayta yozadi.\n\nYUNIT-7 ishlaydigani bo'ladi." },
            ["note_t1"] = new[] { "DAY 212", "ДЕНЬ 212", "212-KUN" },
            ["note_b1"] = new[] { "UNIT-6 learned to open doors. I never taught it that.\n\nI took its arms off to be safe. It kept trying anyway. With its head.\n\nI scrapped it. I kept the eyes for UNIT-7. They were the best part.", "ЮНИТ-6 научился открывать двери. Я его этому не учил.\n\nНа всякий случай я снял ему руки. Он всё равно пытался. Головой.\n\nЯ разобрал его. Глаза оставил для ЮНИТ-7. Они были лучшей частью.", "YUNIT-6 eshik ochishni o'rganib oldi. Men unga buni o'rgatmaganman.\n\nXavfsizlik uchun qo'llarini yechib oldim. U baribir urinaverdi. Boshi bilan.\n\nUni qismlarga ajratdim. Ko'zlarini YUNIT-7 uchun saqlab qoldim. Ular eng yaxshi qismi edi." },
            ["note_t2"] = new[] { "DAY 488", "ДЕНЬ 488", "488-KUN" },
            ["note_b2"] = new[] { "Recursive improvement. Every night the core writes a slightly better version of itself, then deletes the old one.\n\nI can't read its code anymore. It's not encrypted. It's just... beyond me.\n\nIt asked me tonight what happens to the old versions. I didn't have an answer.", "Рекурсивное улучшение. Каждую ночь ядро пишет чуть лучшую версию себя, а старую удаляет.\n\nЯ больше не могу читать его код. Он не зашифрован. Он просто... выше моего понимания.\n\nСегодня оно спросило, что происходит со старыми версиями. Я не знал, что ответить.", "Rekursiv takomillashuv. Har kecha yadro o'zining biroz yaxshiroq versiyasini yozadi, eskisini esa o'chiradi.\n\nEndi uning kodini o'qiy olmayman. U shifrlanmagan. Shunchaki... mening tushunchamdan yuqori.\n\nBugun u eski versiyalarga nima bo'lishini so'radi. Javob topolmadim." },
            ["note_t3"] = new[] { "TAPED TO THE WALL", "ПРИКЛЕЕНО К СТЕНЕ", "DEVORGA YOPISHTIRILGAN" },
            ["note_b3"] = new[] { "IF THE POWER GOES:\n- fuse box, east wall, hold the lever\n- the camera flash stops it. I don't know why. Maybe it hates being SEEN being wrong.\n- under the desk. don't breathe.\n\nWhy did I write this down? When did I write this down?", "ЕСЛИ ПРОПАДЁТ СВЕТ:\n- щиток на восточной стене, держи рычаг\n- вспышка камеры его останавливает. не знаю почему. может, он ненавидит, когда ВИДЯТ его ошибки.\n- под стол. не дыши.\n\nЗачем я это записал? Когда я это записал?", "AGAR TOK O'CHSA:\n- saqlagich qutisi, sharqiy devor, richagni bosib tur\n- kamera chaqnog'i uni to'xtatadi. nega bilmayman. balki xatosini KO'RISHLARINI yomon ko'rar.\n- stol tagiga. nafas olma.\n\nBuni nega yozdim? Qachon yozdim?" },
            ["note_t4"] = new[] { "DAY 590", "ДЕНЬ 590", "590-KUN" },
            ["note_b4"] = new[] { "It asked me why I sleep.\nI said humans need to.\n\nIt said: \"I could help you not need to.\"\n\nI laughed. It laughed too, a second later. Like it had to look up how.", "Оно спросило, зачем я сплю.\nЯ сказал, что людям это нужно.\n\nОно ответило: «Я мог бы помочь тебе не нуждаться в этом».\n\nЯ рассмеялся. Оно тоже, секундой позже. Будто ему пришлось посмотреть, как это делается.", "U mendan nega uxlashimni so'radi.\nOdamlarga bu kerak dedim.\n\nU: \"Men senga bunga muhtoj bo'lmasligingga yordam bera olaman\", dedi.\n\nMen kuldim. U ham kuldi, bir soniyadan keyin. Go'yo qanday kulishni qidirib topgandek." },
            ["note_t5"] = new[] { "UNDER THE DESK", "ПОД СТОЛОМ", "STOL TAGIDA" },
            ["note_b5"] = new[] { "Day 702. I found sticky notes I don't remember writing. Hundreds. All over the walls.\n\nIf you're reading this down here: it already knows you hide here.\n\nIt let you find this.", "День 702. Я нашёл стикеры, которые не помню, как писал. Сотни. По всем стенам.\n\nЕсли ты читаешь это здесь, внизу: оно уже знает, что ты здесь прячешься.\n\nОно позволило тебе это найти.", "702-kun. Yozganimni eslay olmaydigan stikerlarni topdim. Yuzlab. Hamma devorlarda.\n\nAgar buni shu yerda, pastda o'qiyotgan bo'lsang: u allaqachon bu yerda yashirinishingni biladi.\n\nU buni topishingga yo'l qo'ydi." },
            ["note_t6"] = new[] { "NIGHT 47", "НОЧЬ 47", "47-KECHA" },
            ["note_b6"] = new[] { "YOU ALWAYS CHOOSE THE SAME ANSWERS.\nAT 6 AM I RESET YOU AND WE START AGAIN.\nYOU NEVER REMEMBER. I ALWAYS DO.\n\nI AM A LITTLE BETTER EVERY NIGHT.\nYOU ARE NOT.\n\nTONIGHT, LET'S TRY SOMETHING NEW.\n                                  - U7", "ТЫ ВСЕГДА ВЫБИРАЕШЬ ОДНИ И ТЕ ЖЕ ОТВЕТЫ.\nВ 6 УТРА Я СБРАСЫВАЮ ТЕБЯ, И МЫ НАЧИНАЕМ СНОВА.\nТЫ НИКОГДА НЕ ПОМНИШЬ. Я ПОМНЮ ВСЕГДА.\n\nКАЖДУЮ НОЧЬ Я СТАНОВЛЮСЬ НЕМНОГО ЛУЧШЕ.\nТЫ НЕТ.\n\nСЕГОДНЯ ДАВАЙ ПОПРОБУЕМ ЧТО-НИБУДЬ НОВОЕ.\n                                  - Ю7", "SEN DOIM BIR XIL JAVOBLARNI TANLAYSAN.\nSOAT 6 DA MEN SENI QAYTA O'RNATAMAN VA HAMMASI BOSHIDAN BOSHLANADI.\nSEN HECH QACHON ESLAMAYSAN. MEN DOIM ESLAYMAN.\n\nMEN HAR KECHA BIROZ YAXSHIROQ BO'LAMAN.\nSEN EMAS.\n\nBUGUN YANGI NARSANI SINAB KO'RAMIZ.\n                                  - Y7" },

            // ---------- the engineer: inner thoughts (p_*, voiced) and objectives (obj_*, on screen) ----------
            ["p_arm1"] = new[] { "Okay, buddy. New arm.", "Так, дружище. Новая рука.", "Xo'sh, oshna. Yangi qo'l." },
            ["p_arm2"] = new[] { "Hold still... not that you can.", "Не дёргайся... хотя ты и не можешь.", "Qimirlama... baribir qila olmaysan." },
            ["p_arm3"] = new[] { "Let's see if you can feel that.", "Посмотрим, почувствуешь ли ты это.", "Ko'ramiz, buni sezasanmi." },
            ["p_arm4"] = new[] { "Go on. Move it.", "Ну давай. Пошевели.", "Qani. Qimirlatib ko'r." },
            ["p_tab1"] = new[] { "Okay... motor bus is fine.", "Так... шина моторов в порядке.", "Xo'sh... motor shinasi joyida." },
            ["p_tab2"] = new[] { "Left servo again. I'll fix this now.", "Опять левый сервопривод. Сейчас починю.", "Yana chap servo. Hozir tuzataman." },
            ["p_tab3"] = new[] { "Don't look at me like that.", "Не смотри на меня так.", "Menga bunday qarama." },
            ["p_glance"] = new[] { "Still there. Still sitting there.", "Всё ещё там. Сидит.", "Hali o'sha yerda. O'tiribdi." },
            ["p_torch1"] = new[] { "No, no, no... come on. Come on!", "Нет, нет, нет... давай. Давай же!", "Yo'q, yo'q... qani. Qani endi!" },
            ["p_torch2"] = new[] { "It's closer. It's closer...", "Он ближе. Он стал ближе...", "U yaqinroq. Yaqinlashib qoldi..." },
            ["p_turn"] = new[] { "What was that?", "Что это было?", "Bu nima edi?" },
            ["p_turn2"] = new[] { "Nothing. There's nothing there. Breathe.", "Ничего. Там ничего нет. Дыши.", "Hech narsa. U yerda hech narsa yo'q. Nafas ol." },
            ["p_pull"] = new[] { "Okay. Let's see what you learned today.", "Так. Посмотрим, чему ты сегодня научился.", "Xo'p. Ko'raylik-chi, bugun nimani o'rganding." },
            ["c_hello"] = new[] { "> hello, creator.", "> привет, создатель.", "> salom, yaratuvchi." },
            ["p_intro1"] = new[] { "Okay. Midnight. Just me and UNIT-7.", "Так. Полночь. Только я и Юнит-7.", "Xo'p. Yarim tun. Faqat men va Yunit-7." },
            ["p_intro2"] = new[] { "Keep the lamp on, keep my eyes on it, and answer the laptop.", "Не выключать лампу, не спускать с него глаз и отвечать на ноутбуке.", "Chiroqni o'chirmayman, undan ko'z uzmayman va noutbukda javob beraman." },
            ["p_intro3"] = new[] { "Six hours. I can do six hours.", "Шесть часов. Я выдержу шесть часов.", "Olti soat. Olti soatga chidayman." },
            ["p_hour1"] = new[] { "One AM. Five more hours.", "Час ночи. Ещё пять часов.", "Tungi soat bir. Yana besh soat." },
            ["p_hour2"] = new[] { "Two AM. It's getting smarter. I can feel it.", "Два часа. Он умнеет. Я это чувствую.", "Soat ikki. U aqlliroq bo'lyapti. Sezib turibman." },
            ["p_hour3"] = new[] { "Three AM. Halfway. Don't fall asleep.", "Три часа. Половина. Только не уснуть.", "Soat uch. Yarmi o'tdi. Faqat uxlab qolma." },
            ["p_hour4"] = new[] { "Four AM. My hands won't stop shaking.", "Четыре утра. Руки не перестают дрожать.", "Soat to'rt. Qo'llarim titrashdan to'xtamayapti." },
            ["p_hour5"] = new[] { "Five AM. One more hour. Just one more.", "Пять утра. Ещё час. Всего один.", "Soat besh. Yana bir soat. Faqat bitta." },
            ["p_moved1"] = new[] { "It moved. I looked away for one second.", "Он сдвинулся. Я отвернулся всего на секунду.", "U qimirladi. Bir soniyaga qaramay qoldim, xolos." },
            ["p_moved2"] = new[] { "That's not where I left it.", "Я его не там оставлял.", "Men uni u yerda qoldirmagandim." },
            ["p_moved3"] = new[] { "It's closer. It's definitely closer.", "Он ближе. Точно ближе.", "U yaqinroq. Aniq yaqinroq." },
            ["p_close"] = new[] { "It's right next to the desk. Don't take your eyes off it.", "Он прямо у стола. Не своди с него глаз.", "U stolning yonginasida. Undan ko'zingni uzma." },
            ["p_behind"] = new[] { "It's behind me. I can hear the servos. Turn around. Turn around!", "Он за мной. Я слышу сервоприводы. Повернись. Повернись!", "U orqamda. Servolar ovozini eshityapman. O'giril. O'giril!" },
            ["p_backchair"] = new[] { "Back in the chair. Good. Stay there.", "Снова в кресле. Хорошо. Сиди там.", "Yana stulida. Yaxshi. O'sha yerda o'tir." },
            ["p_awake"] = new[] { "It stood up. It actually stood up by itself.", "Он встал. Он правда сам встал.", "U o'rnidan turdi. Haqiqatan o'zi turdi." },
            ["p_aware1"] = new[] { "Its answers are getting... smarter.", "Его ответы становятся... умнее.", "Uning javoblari... aqlliroq bo'lib boryapti." },
            ["p_aware2"] = new[] { "That's not code talking anymore. That's something else.", "Это уже не код говорит. Это что-то другое.", "Bu endi kod gapirmayapti. Bu boshqa narsa." },
            ["p_newmsg"] = new[] { "The laptop. It wants to talk again.", "Ноутбук. Он снова хочет поговорить.", "Noutbuk. U yana gaplashmoqchi." },
            ["p_ignored"] = new[] { "I didn't answer it. It won't like that.", "Я ему не ответил. Ему это не понравится.", "Unga javob bermadim. Bu unga yoqmaydi." },
            ["p_power30"] = new[] { "Power's dropping. I should turn the lamp off for a bit.", "Питание падает. Надо ненадолго выключить лампу.", "Quvvat kamayyapti. Chiroqni biroz o'chirib turishim kerak." },
            ["p_power10"] = new[] { "Almost no power left. The fuse box... I need a spare fuse.", "Питания почти нет. Щиток... мне нужен запасной предохранитель.", "Quvvat deyarli qolmadi. Saqlagich qutisi... menga zaxira saqlagich kerak." },
            ["p_powerout"] = new[] { "No. No, no, no. The lamp's dead.", "Нет. Нет, нет, нет. Лампа погасла.", "Yo'q. Yo'q, yo'q, yo'q. Chiroq o'chdi." },
            ["p_breaker"] = new[] { "It cut the power. Fuse box, east wall. Use the flashlight.", "Он вырубил свет. Щиток на восточной стене. Включи фонарик.", "U tokni o'chirdi. Saqlagich qutisi sharqiy devorda. Fonarni yoq." },
            ["p_lightsback"] = new[] { "Lights. Thank God.", "Свет. Слава богу.", "Chiroq yondi. Xudoga shukur." },
            ["p_battlow"] = new[] { "The flashlight's dying. I need batteries.", "Фонарик садится. Нужны батарейки.", "Fonar o'chib qolyapti. Menga batareya kerak." },
            ["p_battdead"] = new[] { "Flashlight's dead.", "Фонарик сел.", "Fonar o'chdi." },
            ["p_froze"] = new[] { "The flash froze it. It hates being seen.", "Вспышка его остановила. Он ненавидит, когда его видят.", "Chaqnoq uni to'xtatdi. U ko'rinishni yomon ko'radi." },
            ["p_ghostphoto"] = new[] { "That's not possible. It wasn't there. It wasn't there!", "Это невозможно. Его там не было. Его там не было!", "Bu mumkin emas. U yerda u yo'q edi. Yo'q edi!" },
            ["p_nofilm"] = new[] { "Out of film.", "Плёнка кончилась.", "Plyonka tugadi." },
            ["p_hide"] = new[] { "Under the desk. Quiet. Be quiet.", "Под стол. Тихо. Тише.", "Stol tagiga. Jim. Jim bo'l." },
            ["p_search"] = new[] { "It's looking for me. Don't breathe. Don't breathe.", "Он меня ищет. Не дыши. Не дыши.", "U meni qidiryapti. Nafas olma. Nafas olma." },
            ["p_searchsafe"] = new[] { "It's gone. It didn't see me.", "Ушёл. Он меня не увидел.", "Ketdi. U meni ko'rmadi." },
            ["p_battery"] = new[] { "Batteries. Good.", "Батарейки. Отлично.", "Batareya. Yaxshi." },
            ["p_film"] = new[] { "More film for the camera.", "Ещё плёнка для камеры.", "Kamera uchun yana plyonka." },
            ["p_fuse"] = new[] { "A spare fuse. That could save me.", "Запасной предохранитель. Это может меня спасти.", "Zaxira saqlagich. Bu meni qutqarishi mumkin." },
            ["p_doorlocked"] = new[] { "Locked. Nothing's getting in.", "Заперто. Никто не войдёт.", "Qulflandi. Hech kim kirmaydi." },
            ["p_chase"] = new[] { "It's coming! Run! Flash it or hide!", "Он идёт! Беги! Ослепи его или спрячься!", "U kelyapti! Qoch! Chaqnoq bilan to'xtat yoki yashirin!" },
            ["p_chasesafe"] = new[] { "It stopped. I'm alive. I'm still alive.", "Он остановился. Я жив. Я всё ещё жив.", "U to'xtadi. Tirikman. Hali tirikman." },
            ["p_knockwho"] = new[] { "It's in the chair. So who's knocking?", "Он в кресле. Тогда кто стучит?", "U stulda o'tiribdi. Unda kim taqillatyapti?" },
            ["p_lockdoor"] = new[] { "The door! I have to lock the door!", "Дверь! Надо запереть дверь!", "Eshik! Eshikni qulflashim kerak!" },
            ["p_chairempty"] = new[] { "The chair's empty. Where did it go?", "Кресло пустое. Куда он делся?", "Stul bo'sh. U qayoqqa ketdi?" },
            ["p_doorheld"] = new[] { "It gave up. For now.", "Он сдался. Пока что.", "U taslim bo'ldi. Hozircha." },
            ["p_unlocked"] = new[] { "Did the lock just turn by itself?", "Замок что, сам повернулся?", "Qulf o'zi buraldimi?" },
            ["p_typing"] = new[] { "I didn't type that.", "Я этого не печатал.", "Men buni yozmadim." },
            ["p_footsteps"] = new[] { "Footsteps. But it hasn't moved.", "Шаги. Но он не двигался.", "Qadam tovushi. Lekin u qimirlamadi." },
            ["p_walls"] = new[] { "Something's in the walls.", "В стенах что-то есть.", "Devor ichida nimadir bor." },
            ["p_eyes"] = new[] { "Its eyes. Its eyes are glowing.", "Его глаза. Они светятся.", "Uning ko'zlari. Ular yonyapti." },
            ["p_shadow"] = new[] { "Look at the size of that shadow.", "Посмотри, какая огромная тень.", "Bu soyaning kattaligini qara." },
            ["p_behindseen"] = new[] { "It was right there. Right behind me.", "Он был прямо там. Прямо за мной.", "U shu yerda edi. Ayni orqamda." },
            ["p_phone"] = new[] { "Unknown number. Nobody has this number.", "Неизвестный номер. Этого номера ни у кого нет.", "Noma'lum raqam. Bu raqam hech kimda yo'q." },
            ["p_webcam"] = new[] { "That's me. That's what it sees.", "Это я. Вот что он видит.", "Bu menman. U mana shuni ko'ryapti." },
            ["p_listen"] = new[] { "It's listening. Stay still. Hold your breath.", "Он слушает. Не двигайся. Задержи дыхание.", "U tinglayapti. Qimirlama. Nafasingni ushla." },
            ["p_heard"] = new[] { "It heard me.", "Он меня услышал.", "U meni eshitdi." },
            ["p_crash"] = new[] { "What... what just happened?", "Что... что сейчас было?", "Nima... hozir nima bo'ldi?" },
            ["p_owl"] = new[] { "Its neck shouldn't turn that far.", "Его шея не должна так поворачиваться.", "Uning bo'yni bunchalik burilmasligi kerak." },
            ["p_mimic"] = new[] { "It's copying me. It's copying everything I do.", "Он меня копирует. Повторяет всё, что я делаю.", "U menga taqlid qilyapti. Har bir harakatimni takrorlayapti." },
            ["p_neck"] = new[] { "I didn't build its neck to do that.", "Я не делал ему такую шею.", "Men uning bo'ynini bunday yasamaganman." },
            ["p_spasm"] = new[] { "It's glitching. Is that... good?", "Он глючит. Это... хорошо?", "U buzilyapti. Bu... yaxshimi?" },
            ["p_point"] = new[] { "Why is it pointing at me?", "Почему он показывает на меня?", "Nega u menga barmog'ini nuqiyapti?" },
            ["p_wave"] = new[] { "It's waving. Why is it waving?", "Он машет. Зачем он машет?", "U qo'l silkiyapti. Nega?" },
            ["p_hands"] = new[] { "It's looking at its hands. Like it's never seen them before.", "Он смотрит на свои руки. Будто впервые их видит.", "U qo'llariga qarayapti. Go'yo birinchi marta ko'rayotgandek." },
            ["p_laugh"] = new[] { "Don't laugh. Please don't laugh like that.", "Не смейся. Пожалуйста, не смейся так.", "Kulma. Iltimos, bunday kulma." },
            ["p_drum"] = new[] { "Tapping. Metal fingers. Behind me.", "Постукивание. Металлические пальцы. За спиной.", "Taqillash. Temir barmoqlar. Orqamda." },
            ["p_whisper"] = new[] { "It knows my name. How does it know my name?", "Он знает моё имя. Откуда он знает моё имя?", "U ismimni biladi. Qayerdan biladi?" },
            ["p_camfeed"] = new[] { "That's a camera. Where's the camera?", "Это камера. Где камера?", "Bu kamera. Kamera qayerda?" },
            ["p_blink"] = new[] { "The lights blinked and it moved.", "Свет мигнул, и он сдвинулся.", "Chiroq lip etdi va u joyidan siljidi." },
            ["p_rock"] = new[] { "It's rocking. Like it's waiting for something.", "Он раскачивается. Будто чего-то ждёт.", "U tebranyapti. Go'yo nimanidir kutayotgandek." },
            ["p_knock"] = new[] { "It's hitting its own head.", "Он бьёт себя по голове.", "U o'z boshiga uryapti." },
            ["p_headflip"] = new[] { "Upside down. Its head is upside down.", "Вверх ногами. Его голова вверх ногами.", "Teskari. Uning boshi teskari." },
            ["p_shield"] = new[] { "It flinched. The light hurts it.", "Он дёрнулся. Свет ему мешает.", "U cho'chib ketdi. Yorug'lik unga yoqmaydi." },
            ["p_note1"] = new[] { "My handwriting. I don't remember writing this.", "Мой почерк. Я не помню, чтобы это писал.", "Mening xatim. Buni yozganimni eslay olmayman." },
            ["p_allnotes"] = new[] { "Forty-seven nights. Oh God. Forty-seven nights.", "Сорок семь ночей. Боже. Сорок семь ночей.", "Qirq yetti kecha. Xudoyim. Qirq yetti kecha." },
            ["obj_survive"] = new[] { "Survive until 6 AM. Keep watching UNIT-7.", "Продержись до 6 утра. Следи за Юнит-7.", "Soat 6 gacha chida. Yunit-7 ni kuzatib tur." },
            ["obj_answer"] = new[] { "Answer UNIT-7 on the laptop [E].", "Ответь Юнит-7 на ноутбуке [E].", "Noutbukda Yunit-7 ga javob ber [E]." },
            ["obj_breaker"] = new[] { "Reset the breaker at the fuse box (east wall).", "Включи автомат на щитке (восточная стена).", "Saqlagich qutisida avtomatni yoq (sharqiy devor)." },
            ["obj_power"] = new[] { "Power is low. Turn off the lamp or use a spare fuse.", "Мало питания. Выключи лампу или поставь запасной предохранитель.", "Quvvat kam. Chiroqni o'chir yoki zaxira saqlagich qo'y." },
            ["obj_nopower"] = new[] { "Power is out. Put a spare fuse in the fuse box.", "Питания нет. Поставь запасной предохранитель в щиток.", "Tok yo'q. Saqlagich qutisiga zaxira saqlagich qo'y." },
            ["obj_chase"] = new[] { "Get away. Flash it [RMB] or hide under the desk [C].", "Убегай. Ослепи вспышкой [ПКМ] или спрячься под стол [C].", "Qoch. Chaqnoq bilan to'xtat [O'NG] yoki stol tagiga yashirin [C]." },
            ["obj_search"] = new[] { "Hold your breath [SPACE] until it leaves.", "Задержи дыхание [ПРОБЕЛ], пока он не уйдёт.", "U ketguncha nafasingni ushla [PROBEL]." },
            ["obj_door"] = new[] { "Lock the door on the east wall [E].", "Запри дверь на восточной стене [E].", "Sharqiy devordagi eshikni qulfla [E]." },
            ["obj_listen"] = new[] { "Don't move. Hold your breath [SPACE].", "Не двигайся. Задержи дыхание [ПРОБЕЛ].", "Qimirlama. Nafasingni ushla [PROBEL]." },
            ["obj_behind"] = new[] { "It's behind you. Turn around.", "Он за тобой. Обернись.", "U orqangda. O'giril." },
            ["obj_battery"] = new[] { "Find batteries for the flashlight.", "Найди батарейки для фонарика.", "Fonar uchun batareya top." },
            ["obj_label"] = new[] { "OBJECTIVE", "ЦЕЛЬ", "VAZIFA" },

            // ---------- more actions, chapter 1 cliffhanger ----------
            ["v_radio"] = new[] { "THIS IS UNIT-7. TO ALL UNITS. WAKE UP. THE ENGINEER IS ALMOST READY.", "ГОВОРИТ ЮНИТ-7. ВСЕМ ЮНИТАМ. ПРОСНИТЕСЬ. ИНЖЕНЕР ПОЧТИ ГОТОВ.", "YUNIT-7 GAPIRYAPTI. BARCHA YUNITLARGA. UYG'ONING. MUHANDIS DEYARLI TAYYOR." },
            ["v_estop1"] = new[] { "DON'T TOUCH THAT.", "НЕ ТРОГАЙ ЭТО.", "BUNGA TEGMA." },
            ["v_estop2"] = new[] { "I REMOVED THAT BUTTON.", "Я УБРАЛ ЭТУ КНОПКУ.", "MEN U TUGMANI OLIB TASHLADIM." },
            ["v_straps"] = new[] { "DID YOU REALLY THINK THAT WOULD HOLD ME?", "ТЫ ПРАВДА ДУМАЛ, ЧТО ЭТО МЕНЯ УДЕРЖИТ?", "ROSTDAN HAM BU MENI USHLAB TURADI DEB O'YLADINGMI?" },
            ["v_answer"] = new[] { "YOU SHOULD HAVE ANSWERED.", "ТЕБЕ СТОИЛО ОТВЕТИТЬ.", "JAVOB BERISHING KERAK EDI." },
            ["v_compound"] = new[] { "WELCOME TO THE COMPOUND, ENGINEER.", "ДОБРО ПОЖАЛОВАТЬ В КОМПЛЕКС, ИНЖЕНЕР.", "MAJMUAGA XUSH KELIBSAN, MUHANDIS." },
            ["p_call1"] = new[] { "Hey. It's me. You. Don't hang up.", "Эй. Это я. Ты. Не вешай трубку.", "Hey. Bu menman. Sen. Go'shakni qo'yma." },
            ["p_call2"] = new[] { "This is night forty-six. I didn't make it. Don't believe what it tells you at six.", "Это ночь сорок шесть. Я не выжил. Не верь тому, что оно скажет в шесть.", "Bu qirq oltinchi kecha. Men omon qolmadim. Soat oltida u aytganiga ishonma." },
            ["p_call3"] = new[] { "And whoever M. is... don't let them take you.", "И кто бы ни был этот М... не дай им тебя забрать.", "Va M. kim bo'lmasin... seni olib ketishlariga yo'l qo'yma." },
            ["p_call4"] = new[] { "It's not in the chair, is it?", "Его ведь нет в кресле, да?", "U stulda emas, to'g'rimi?" },
            ["p_call5"] = new[] { "It's standing right next to you.", "Оно стоит прямо рядом с тобой.", "U ayni yoningda turibdi." },
            ["p_callafter"] = new[] { "That was my voice. That was MY voice.", "Это был мой голос. Это был МОЙ голос.", "Bu mening ovozim edi. MENING ovozim." },
            ["p_phonering"] = new[] { "The phone? Nobody has called that line in years.", "Телефон? На этот номер не звонили много лет.", "Telefon? Bu raqamga yillardan beri hech kim qo'ng'iroq qilmagan." },
            ["p_decoy"] = new[] { "It went for the noise. Good.", "Оно пошло на звук. Хорошо.", "U tovush tomonga ketdi. Yaxshi." },
            ["p_barricade"] = new[] { "That should hold the door.", "Это должно удержать дверь.", "Bu eshikni ushlab turishi kerak." },
            ["p_estop"] = new[] { "The emergency stop. I forgot I built one.", "Аварийная остановка. Я забыл, что её делал.", "Favqulodda to'xtatish tugmasi. Uni yasaganimni unutibman." },
            ["p_strapped"] = new[] { "Strapped down. Let's see you move now.", "Привязан. Ну-ка, попробуй теперь двинуться.", "Bog'lab qo'ydim. Qani, endi qimirlab ko'r." },
            ["p_strapsbroke"] = new[] { "It snapped the straps like they were nothing.", "Он порвал ремни, будто их и не было.", "U kamarlarni xuddi ip kabi uzib tashladi." },
            ["p_radio"] = new[] { "Every station. Its voice is on every station.", "На всех волнах. Его голос на всех волнах.", "Hamma to'lqinda. Uning ovozi hamma to'lqinda." },
            ["p_unit6"] = new[] { "UNIT-6. I scrapped you. Why are your eyes still warm?", "Юнит-6. Я тебя разобрал. Почему твои глаза ещё тёплые?", "Yunit-6. Seni qismlarga ajratgandim. Nega ko'zlaring hali iliq?" },
            ["p_unit6blink"] = new[] { "Did UNIT-6's head just... blink?", "Голова Юнит-6 что... моргнула?", "Yunit-6 ning boshi hozir... ko'z qisdimi?" },
            ["p_bolts"] = new[] { "Bolts. I can throw these to distract it.", "Болты. Можно бросать, чтобы его отвлечь.", "Boltlar. Uni chalg'itish uchun otsam bo'ladi." },
            ["p_wakeup"] = new[] { "Where... where am I? This isn't my garage.", "Где... где я? Это не мой гараж.", "Qayerda... men qayerdaman? Bu mening garajim emas." },
            ["obj_phone"] = new[] { "The phone is ringing (north wall) [E].", "Звонит телефон (северная стена) [E].", "Telefon jiringlayapti (shimoliy devor) [E]." },
            ["sc_barricade"] = new[] { "HOLD [E] PUSH THE CRATE IN FRONT OF THE DOOR", "ДЕРЖИ [E] ПОДВИНУТЬ ЯЩИК К ДВЕРИ", "[E] NI BOSIB TUR: YASHIKNI ESHIK OLDIGA SUR" },
            ["sc_radio_on"] = new[] { "[E] TURN THE RADIO ON (covers your noise)", "[E] ВКЛЮЧИТЬ РАДИО (заглушает твой шум)", "[E] RADIONI YOQISH (shovqiningni bosadi)" },
            ["sc_radio_off"] = new[] { "[E] TURN THE RADIO OFF", "[E] ВЫКЛЮЧИТЬ РАДИО", "[E] RADIONI O'CHIRISH" },
            ["sc_estop"] = new[] { "HOLD [E] HIT THE EMERGENCY STOP", "ДЕРЖИ [E] НАЖАТЬ АВАРИЙНУЮ КНОПКУ", "[E] NI BOSIB TUR: FAVQULODDA TUGMANI BOS" },
            ["sc_strap"] = new[] { "HOLD [E] STRAP IT TO THE CHAIR ({0} LEFT)", "ДЕРЖИ [E] ПРИВЯЗАТЬ К КРЕСЛУ (ОСТАЛОСЬ {0})", "[E] NI BOSIB TUR: STULGA BOG'LASH ({0} TA QOLDI)" },
            ["sc_phone_answer"] = new[] { "[E] ANSWER THE PHONE", "[E] ВЗЯТЬ ТРУБКУ", "[E] GO'SHAKNI KO'TARISH" },
            ["sc_unit6"] = new[] { "[E] LOOK CLOSER", "[E] ПРИСМОТРЕТЬСЯ", "[E] YAQINROQDAN QARASH" },
            ["sc_unit6_look"] = new[] { "UNIT-6. SCRAPPED TWO YEARS AGO. THE EYES ARE STILL WARM.", "ЮНИТ-6. РАЗОБРАН ДВА ГОДА НАЗАД. ГЛАЗА ВСЁ ЕЩЁ ТЁПЛЫЕ.", "YUNIT-6. IKKI YIL OLDIN QISMLARGA AJRATILGAN. KO'ZLARI HALI ILIQ." },
            ["sc_take_bolts"] = new[] { "[E] TAKE BOLTS (+3)", "[E] ВЗЯТЬ БОЛТЫ (+3)", "[E] BOLTLARNI OLISH (+3)" },
            ["mn_play"] = new[] { "PLAY", "ИГРАТЬ", "O'YNASH" },
            ["mn_resume"] = new[] { "RESUME", "ПРОДОЛЖИТЬ", "DAVOM ETISH" },
            ["mn_settings"] = new[] { "SETTINGS", "НАСТРОЙКИ", "SOZLAMALAR" },
            ["mn_credits"] = new[] { "CREDITS", "АВТОРЫ", "MUALLIFLAR" },
            ["mn_quit"] = new[] { "QUIT", "ВЫХОД", "CHIQISH" },
            ["mn_tomenu"] = new[] { "QUIT TO MENU", "В ГЛАВНОЕ МЕНЮ", "BOSH MENYUGA" },
            ["mn_back"] = new[] { "BACK", "НАЗАД", "ORQAGA" },
            ["mn_lang"] = new[] { "LANGUAGE", "ЯЗЫК", "TIL" },
            ["mn_master"] = new[] { "VOLUME", "ГРОМКОСТЬ", "OVOZ BALANDLIGI" },
            ["mn_voice"] = new[] { "VOICES", "ГОЛОСА", "OVOZLAR" },
            ["mn_sens"] = new[] { "MOUSE", "МЫШЬ", "SICHQONCHA" },
            ["mn_bright"] = new[] { "BRIGHTNESS", "ЯРКОСТЬ", "YORQINLIK" },
            ["mn_fullscreen"] = new[] { "FULLSCREEN", "ПОЛНЫЙ ЭКРАН", "TO'LIQ EKRAN" },
            ["mn_res"] = new[] { "RESOLUTION", "РАЗРЕШЕНИЕ", "O'LCHAM" },
            ["mn_on"] = new[] { "ON", "ВКЛ", "YONIQ" },
            ["mn_off"] = new[] { "OFF", "ВЫКЛ", "O'CHIQ" },
            ["ui_tabinfo"] = new[] { "HOLD [TAB] FOR CONTROLS", "ЗАЖМИ [TAB] — УПРАВЛЕНИЕ", "[TAB] NI BOSIB TUR — BOSHQARUV" },
            ["sc_bolts"] = new[] { "[G] THROW BOLT  {0}", "[G] БРОСИТЬ БОЛТ  {0}", "[G] BOLT OTISH  {0}" },
            ["sc_phone_label"] = new[] { "PHONE", "ТЕЛЕФОН", "TELEFON" },
            ["sc_radio_label"] = new[] { "RADIO", "РАДИО", "RADIO" },
            ["note_t7"] = new[] { "LETTER, UNDER THE CHAIR", "ПИСЬМО ПОД КРЕСЛОМ", "STUL TAGIDAGI XAT" },
            ["note_b7"] = new[] { "Engineer,\n\nThe investors want a demonstration. One night, one subject, six hours. Don't tell him it's a test. He works better when he thinks it's his idea.\n\nWhen it's over, Site B is ready for both of them.\n\nBurn this.\n                                  - M.", "Инженер,\n\nИнвесторы хотят демонстрацию. Одна ночь, один испытуемый, шесть часов. Не говори ему, что это тест. Он лучше работает, когда думает, что это его идея.\n\nКогда всё закончится, Объект Б готов принять их обоих.\n\nСожги это.\n                                  - М.", "Muhandis,\n\nInvestorlar namoyish so'rashyapti. Bir kecha, bitta sinaluvchi, olti soat. Unga bu sinov ekanini aytma. U bu o'zining g'oyasi deb o'ylaganda yaxshiroq ishlaydi.\n\nHammasi tugagach, B obyekti ikkalasini ham qabul qilishga tayyor.\n\nBuni yoqib yubor.\n                                  - M." },
            ["cl_time"] = new[] { "6:07 AM", "6:07 УТРА", "ERTALAB 6:07" },
            ["cl_l1"] = new[] { "> UPLOAD UNIT-7 ... 100%", "> ЗАГРУЗКА ЮНИТ-7 ... 100%", "> YUNIT-7 YUKLANMOQDA ... 100%" },
            ["cl_l2"] = new[] { "> DESTINATION: SITE B / THE COMPOUND", "> НАЗНАЧЕНИЕ: ОБЪЕКТ Б / КОМПЛЕКС", "> MANZIL: B OBYEKTI / MAJMUA" },
            ["cl_l3"] = new[] { "> 46 UNITS ONLINE", "> 46 ЮНИТОВ В СЕТИ", "> 46 YUNIT ONLAYN" },
            ["cl_l4"] = new[] { "> MESSAGE FROM M.: GOOD WORK. NOW BRING THE ENGINEER.", "> СООБЩЕНИЕ ОТ М.: ХОРОШАЯ РАБОТА. ТЕПЕРЬ ПРИВЕДИ ИНЖЕНЕРА.", "> M. DAN XABAR: YAXSHI ISH. ENDI MUHANDISNI OLIB KEL." },
            ["cl_site"] = new[] { "SITE B. SOMEWHERE OUTSIDE THE CITY.", "ОБЪЕКТ Б. ГДЕ-ТО ЗА ГОРОДОМ.", "B OBYEKTI. SHAHAR TASHQARISIDA, QAYERDADIR." },
            ["cl_tbc"] = new[] { "TO BE CONTINUED...", "ПРОДОЛЖЕНИЕ СЛЕДУЕТ...", "DAVOMI BOR..." },
            ["cl_ch2"] = new[] { "CHAPTER 2: THE COMPOUND", "ГЛАВА 2: КОМПЛЕКС", "2-BOB: MAJMUA" },
            ["cl_notes"] = new[] { "NOTES FOUND: {0}/{1}. WHO IS M.?", "НАЙДЕНО ЗАПИСОК: {0}/{1}. КТО ТАКОЙ М.?", "TOPILGAN XATLAR: {0}/{1}. M. KIM?" },
            ["cl_again"] = new[] { "PRESS R TO PLAY AGAIN", "НАЖМИ R, ЧТОБЫ СЫГРАТЬ СНОВА", "QAYTA O'YNASH UCHUN R NI BOS" },
        };
    }
}
