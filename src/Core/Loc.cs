namespace TSTerrainGenerator.Core
{
    public enum UiLanguage
    {
        English = 0,
        Russian = 1
    }

    /// <summary>
    /// Lightweight zero-allocation bilingual (EN / RU) UI localization helper.
    /// Defaults to English out of the box.
    /// </summary>
    public static class Loc
    {
        public static UiLanguage Current { get; set; } = UiLanguage.English;

        public static bool IsEn => Current == UiLanguage.English;

        public static string Tr(string en, string ru)
        {
            return Current == UiLanguage.English ? en : ru;
        }
    }
}
