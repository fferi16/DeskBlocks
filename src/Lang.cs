using System.Globalization;

namespace DeskBlocks
{
    // A felulet nyelve: magyar vagy angol. A szovegek a hasznalat helyen, parban allnak: L.T("magyar", "English").
    static class L
    {
        public static bool English;

        public static string T(string hu, string en)
        {
            return English ? en : hu;
        }

        // "hu" vagy "en" = a felhasznalo valasztasa; barmi mas = a Windows megjelenitesi nyelve szerint.
        public static void Apply(string setting)
        {
            if (setting == "en") English = true;
            else if (setting == "hu") English = false;
            else English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "hu";
        }
    }
}
