namespace HandshakeStabilizer
{
    public static class Lang
    {
        public static bool IsSpanish = true;

        public static string T(string es, string en)
        {
            return IsSpanish ? es : en;
        }
    }
}
