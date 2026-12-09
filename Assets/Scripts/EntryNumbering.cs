/// <summary>
/// Extracts the leading catalogue number from a collectible asset name,
/// e.g. "01_Aliff" -> 1, "31.  kha" -> 31, "18.du" -> 18, "12_2syin" -> 12.
///
/// This number — not the transliterated suffix — is the pairing key between
/// prefabs and sounds ("tha" prefab pairs with "tsa" sound, "qaf" with "kof",
/// etc.). Used by the editor AutoBuild methods and the content validator.
/// </summary>
public static class EntryNumbering
{
    public static bool TryGetLeadingNumber(string assetName, out int number)
    {
        number = 0;
        if (string.IsNullOrEmpty(assetName))
            return false;

        int i = 0;
        while (i < assetName.Length && char.IsWhiteSpace(assetName[i]))
            i++;

        int start = i;
        while (i < assetName.Length && char.IsDigit(assetName[i]))
            i++;

        if (i == start)
            return false;

        return int.TryParse(assetName.Substring(start, i - start), out number);
    }
}
