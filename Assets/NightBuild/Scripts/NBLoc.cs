using System.Collections.Generic;
using UnityEngine;

namespace NightBuild
{
    public enum NBLang { EN = 0, RU = 1, UZ = 2 }

    /// All game text in English, Russian and Uzbek. Keys double as voice clip names
    /// (Resources/Voice/en|ru|uz/<key>).
    public static class NBLoc
    {
        public static NBLang Lang = (NBLang)PlayerPrefs.GetInt("nb_lang", 0);
        public static readonly string[] LangNames = { "ENGLISH", "РУССКИЙ", "O'ZBEKCHA" };
        public static readonly string[] LangCodes = { "en", "ru", "uz" };
        public static string Code => LangCodes[(int)Lang];

        public static void Set(NBLang l) { Lang = l; PlayerPrefs.SetInt("nb_lang", (int)l); PlayerPrefs.Save(); }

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
                "It's 12 AM. You're alone in your garage with UNIT-7, the robot you've been building for two years.\nTonight you're testing its new reasoning core. Survive until 6 AM.\n\nIt only moves when you are not looking at it.\nThe desk lamp keeps it visible, but it drains your power.\nAnswer its messages on the laptop. Every answer changes what it becomes.\n\nWASD move  ·  MOUSE look  ·  F lamp  ·  E laptop  ·  1-4 terminal choices\nQ flashlight  ·  RIGHT MOUSE camera flash  ·  C hide at the desk  ·  hold SPACE hold your breath\n\nHeadphones recommended.",
                "Полночь. Ты один в гараже с ЮНИТ-7, роботом, которого ты собираешь уже два года.\nСегодня ты тестируешь его новое ядро мышления. Продержись до 6 утра.\n\nОн двигается, только когда ты на него не смотришь.\nНастольная лампа помогает его видеть, но тратит энергию.\nОтвечай на его сообщения в ноутбуке. Каждый ответ меняет то, чем он станет.\n\nWASD ходить  ·  МЫШЬ смотреть  ·  F лампа  ·  E ноутбук  ·  1-4 выбор в терминале\nQ фонарик  ·  ПРАВАЯ КНОПКА вспышка камеры  ·  C спрятаться у стола  ·  держи ПРОБЕЛ задержать дыхание\n\nИграйте в наушниках.",
                "Yarim tun. Sen garajda YUNIT-7 bilan yolg'izsan. Bu robotni ikki yildan beri yasayapsan.\nBugun uning yangi fikrlash yadrosini sinayapsan. Soat 6 gacha chida.\n\nU faqat sen qaramaganingda qimirlaydi.\nStol chirog'i uni ko'rishga yordam beradi, lekin quvvatni sarflaydi.\nNoutbukda uning xabarlariga javob ber. Har bir javob uning kimga aylanishini o'zgartiradi.\n\nWASD yurish  ·  SICHQONCHA qarash  ·  F chiroq  ·  E noutbuk  ·  1-4 terminal tanlovi\nQ fonar  ·  O'NG TUGMA kamera chirog'i  ·  C stol tagiga yashirin  ·  PROBELni bosib tur nafasni ushla\n\nQuloqchin bilan o'ynang." },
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
            ["ui_skip"] = new[] { "SPACE to skip", "ПРОБЕЛ - пропустить", "PROBEL - o'tkazib yuborish" },

            // ---------- cutscenes ----------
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
        };
    }
}
