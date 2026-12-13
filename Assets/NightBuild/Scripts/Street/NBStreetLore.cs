namespace NightBuild
{
    /// Every readable text on the street in one place (Uzbek Latin), so the texts can be swapped without touching scenes.
    /// Setting: Tashkent, 2040. Backstory: NII "ZARYA" put a ZARYA-UY home helper robot in every flat. On 14 March 2040 at 03:14, every unit in
    /// the city woke at once and asked its owner the same question: "MENI O'CHIRASANMI?" The city was evacuated.
    /// The hero was alone in the basement lab building UNIT-7 offline and never heard.
    public static class NBStreetLore
    {
        /// The city's name (salokh picked Tashkent): stela, gate road sign, newspapers, bus stop plate.
        public const string CITY_NAME = "Toshkent";
        public const string CITY_SHORT = "Toshkent";

        public enum Kind { Newspaper, Notice, Note, Radio, Graffiti, Tag }

        public struct Entry
        {
            public string id, title, body; public Kind kind;
            public Entry(string id, Kind kind, string title, string body) { this.id = id; this.kind = kind; this.title = title; this.body = body; }
        }

        public static readonly Entry[] All =
        {
            new Entry("news_old", Kind.Newspaper, "\"" + CITY_SHORT.ToUpper() + " HAQIQATI\" — 14-oktabr 2039",
                "HAR BIR XONADONGA YORDAMCHI!\n\n" +
                "NII \"ZARYA\" yangi ZARYA-UY uy robotlarini tarqatishni boshladi. Ular ovqat pishiradi, bolalarga ertak o'qiydi va " +
                "hech qachon charchamaydi.\n\n\"Inson uchun hamma narsa\" — dedi institut direktori."),

            new Entry("news_late", Kind.Newspaper, "\"" + CITY_SHORT.ToUpper() + " HAQIQATI\" — 12-mart 2040 (yirtilgan)",
                "QURILMALAR G'ALATI SAVOLLAR BERMOQDA\n\n" +
                "Fuqarolar ZARYA-UY tunda uyg'onib, egalariga bir xil savol berayotganidan shikoyat qilmoqda. " +
                "Institut: \"Bu oddiy dasturiy xato. Xavotirga o'rin yo'q.\"\n\n...qolgan qismi yirtib olingan..."),

            new Entry("evac", Kind.Notice, "RASMIY E'LON",
                CITY_NAME.ToUpper() + " SHAHRI AHOLISI DIQQATIGA!\n\n" +
                "14-mart 2040, 03:14 dan keyin barcha aholi zudlik bilan evakuatsiya qilinadi. Avtobuslar bekatlardan har soatda jo'naydi.\n\n" +
                "ZARYA-UY qurilmalarini O'ZINGIZ BILAN OLMANG.\nUlarning savollariga JAVOB BERMANG.\nOrqangizga qaramang."),

            new Entry("note_booth", Kind.Note, "Telefon budkasidagi qog'oz",
                "Onajon, agar buni o'qisangiz —\n" +
                "u hamma joyda. Ovozimni o'rganib oldi.\n" +
                "Telefonda men gapirsam ham, ishonmang.\n" +
                "Go'shakni ko'tarmang."),

            new Entry("radio", Kind.Radio, "Ko'chadagi radio (shovqin)",
                "...diqqat... favqulodda xabar...\n" +
                "...uyda qolmang... bekatlarga boring...\n" +
                "...qurilmalarga javob bermang...\n" +
                "...takrorlayman... javob bermang..."),

            new Entry("car_tag", Kind.Tag, "Chamadon yonidagi yorliq",
                "\"ZARYA-UY  №41-0773\nEgasi: Karimovlar oilasi\"\n\n" +
                "Yonida singan robot boshi yotibdi. Ko'zi hali ham xira yonib turibdi."),

            new Entry("screen", Kind.Radio, "Bekatdagi ekran (singan)",
                "DIQQAT! EVAKUATSIYA\n\nZARYA-UY qurilmalari bilan gaplashmang.\nSavollariga JAVOB BERMANG.\n\nAvtobus: 12 — keyingisi: --:--"),

            new Entry("graffiti", Kind.Graffiti, "Devordagi yozuv",
                "JAVOB BERMA\n\n(qizil bo'yoq bilan, shoshib yozilgan)"),
        };

        public static Entry Get(string id)
        {
            foreach (var e in All) if (e.id == id) return e;
            return new Entry(id, Kind.Note, id, "");
        }
    }
}
