namespace CharacterCreation
{
    public static class RangeTranslator
    {
        public static string ToText(int range)
        {
            if (range < 0)
                return "особая";
            if (range == 0)
                return "—";
            if (range <= 2)
                return "непосредственная близость";
            if (range <= 6)
                return "короткая дистанция";
            if (range <= 12)
                return "ближняя дистанция";
            if (range <= 24)
                return "средняя дистанция";
            if (range <= 36)
                return "дальняя дистанция";
            return "сверхдальняя дистанция";
        }
    }
}
