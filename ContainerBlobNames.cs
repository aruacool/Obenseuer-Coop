internal static class ContainerBlobNames
{
    // Short on purpose: prefix, a 16-hex key tag, "-", a 4-hex lock tag and the trade progress "-p" must fit 32.
    public const string Prefix = "cont-s-";
    public const int MaxName = 32;

    public static string Of(string tag, string lockTag)
    {
        string name = Prefix + tag;
        return string.IsNullOrEmpty(lockTag) ? name : name + "-" + lockTag;
    }

    // The framework's rule for blob names: 1 to 32 characters of letters, digits, '.', '_' or '-'.
    public static bool Fits(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxName) return false;
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
            if (!ok) return false;
        }
        return true;
    }
}
